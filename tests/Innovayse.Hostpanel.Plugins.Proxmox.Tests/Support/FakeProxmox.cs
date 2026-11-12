using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>
/// A Proxmox VE cluster of one node, written from the platform's documentation: it holds machines and templates,
/// answers the calls the plugin makes, runs clones, starts and deletes as tasks that report running for a while, and
/// records every request. It is as strict as the platform is about state: starting a running machine, stopping a
/// stopped one, deleting a running one and changing a locked one are all errors, so a plugin that does not look first
/// fails its test.
/// </summary>
internal sealed class FakeProxmox : HttpMessageHandler
{
    /// <summary>The node every machine is on unless a test says otherwise.</summary>
    public const string DefaultNode = "pve1";

    /// <summary>The path every call sits under.</summary>
    private const string ApiPrefix = "/api2/json/";

    /// <summary>The version the fake reports.</summary>
    private const string SampleVersion = "8.2.4";

    /// <summary>
    /// The exit status of a task that failed; it carries a sentence that echoes what the caller sent, as the real log
    /// does.
    /// </summary>
    private const string FailedExit = "clone failed: hostname 'secret-looking-name' is not allowed";

    /// <summary>The machines and templates, in the order they were added.</summary>
    private readonly List<FakeMachine> _machines = [];

    /// <summary>The tasks by id.</summary>
    private readonly Dictionary<string, FakeTask> _tasks = new(StringComparer.Ordinal);

    /// <summary>The number of tasks started, which makes every task id different.</summary>
    private int _taskCounter;

    /// <summary>Gets every request the plugin sent, in order.</summary>
    public List<RecordedRequest> Requests { get; } = [];

    /// <summary>Gets or sets how many times a task answers that it is running before it ends.</summary>
    public int TaskPolls { get; set; } = 1;

    /// <summary>
    /// Gets or sets how many reads of a new machine's configuration still show the clone lock, before the platform
    /// lifts it.
    /// </summary>
    public int LockReads { get; set; }

    /// <summary>Gets or sets a value indicating whether tasks end without success.</summary>
    public bool FailTasks { get; set; }

    /// <summary>Gets or sets a value indicating whether tasks never end, as when the platform is stuck.</summary>
    public bool TasksNeverEnd { get; set; }

    /// <summary>
    /// Gets or sets the kind of task that never ends, such as <c>qmclone</c> or <c>qmdestroy</c>, while every other
    /// kind ends as usual; <see langword="null"/> for none.
    /// </summary>
    public string? HangingTaskKind { get; set; }

    /// <summary>
    /// Gets or sets a status that every request is answered with, or <see langword="null"/> to answer normally.
    /// </summary>
    public int? ForcedStatus { get; set; }

    /// <summary>
    /// Gets or sets a test that picks a status for some requests: such a request is answered with that status and the
    /// platform does nothing, while every other request is answered normally.
    /// </summary>
    public Func<RecordedRequest, int?>? StatusWhen { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the cluster cannot be reached: every request fails before an answer.
    /// </summary>
    public bool Unreachable { get; set; }

    /// <summary>
    /// Gets or sets a body that every request is answered with in place of the real one, with status 200.
    /// </summary>
    public string? ForcedBody { get; set; }

    /// <summary>
    /// Gets or sets a test that picks the requests whose answer is lost: the platform does what it was asked and the
    /// answer never arrives.
    /// </summary>
    public Func<RecordedRequest, bool>? LoseAnswerWhen { get; set; }

    /// <summary>Gets the requests that change something, in order.</summary>
    public IEnumerable<RecordedRequest> Changes => Requests.Where(request => request.Method != HttpMethod.Get);

    /// <summary>
    /// Gets the requests that change something as text, in order: the method, a space and the path.
    /// </summary>
    public string[] ChangeLines => Changes.Select(change => $"{change.Method} {change.Path}").ToArray();

    /// <summary>Adds a template.</summary>
    /// <param name="vmid">The id.</param>
    /// <param name="name">The name.</param>
    /// <param name="diskGiB">The boot disk size in GiB.</param>
    /// <param name="node">The node.</param>
    /// <returns>The template.</returns>
    public FakeMachine AddTemplate(int vmid, string name, int diskGiB = 10, string node = DefaultNode)
    {
        var template = new FakeMachine
        {
            Vmid = vmid,
            Name = name,
            Template = true,
            DiskGiB = diskGiB,
            Node = node,
            Cores = 1,
            MemoryMiB = 512,
        };
        _machines.Add(template);
        return template;
    }

    /// <summary>
    /// Adds a machine the way the plugin would have made it: its description names the service and it carries the
    /// managed tag.
    /// </summary>
    /// <param name="vmid">The id.</param>
    /// <param name="name">The name.</param>
    /// <param name="serviceId">The host's id of the service the machine belongs to.</param>
    /// <param name="running">Whether it runs.</param>
    /// <param name="tags">The tag text.</param>
    /// <returns>The machine.</returns>
    public FakeMachine AddServer(
        int vmid,
        string name,
        int serviceId,
        bool running = true,
        string? tags = ProxmoxMarkers.ManagedTag)
    {
        var machine = new FakeMachine
        {
            Vmid = vmid,
            Name = name,
            Running = running,
            Description = ProxmoxMarkers.Description(serviceId),
            Tags = tags,
            Cores = 1,
            MemoryMiB = 1024,
            DiskGiB = 20,
        };
        _machines.Add(machine);
        return machine;
    }

    /// <summary>Adds a machine that is not the plugin's: no description of its own and no tag.</summary>
    /// <param name="vmid">The id.</param>
    /// <param name="name">The name.</param>
    /// <returns>The machine.</returns>
    public FakeMachine AddStranger(int vmid, string name)
    {
        var machine = new FakeMachine
        {
            Vmid = vmid,
            Name = name,
            Description = "someone else's machine",
            Running = true,
        };
        _machines.Add(machine);
        return machine;
    }

    /// <summary>Finds a machine by id.</summary>
    /// <param name="vmid">The id.</param>
    /// <returns>The machine, or <see langword="null"/> when there is none.</returns>
    public FakeMachine? Find(int vmid)
    {
        return _machines.FirstOrDefault(machine => machine.Vmid == vmid);
    }

    /// <summary>Counts the requests whose path ends with a suffix.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="suffix">The end of the path, such as <c>/clone</c>.</param>
    /// <returns>The number of such requests.</returns>
    public int Count(HttpMethod method, string suffix)
    {
        return Requests.Count(
            request => request.Method == method && request.Path.EndsWith(suffix, StringComparison.Ordinal));
    }

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var recorded = await RecordAsync(request, cancellationToken);
        Requests.Add(recorded);
        if (StatusWhen?.Invoke(recorded) is { } scripted)
        {
            return Reply((HttpStatusCode)scripted, "{\"errors\":\"a sentence the plugin must not repeat\"}");
        }

        if (Unreachable)
        {
            throw new HttpRequestException($"No connection could be made to {ProviderHarness.Host}:8006.");
        }

        if (ForcedStatus is { } forced)
        {
            return Reply((HttpStatusCode)forced, "{\"errors\":\"a sentence the plugin must not repeat\"}");
        }

        if (ForcedBody is not null)
        {
            return Reply(HttpStatusCode.OK, ForcedBody);
        }

        var response = Route(recorded);
        if (LoseAnswerWhen?.Invoke(recorded) == true)
        {
            throw new HttpRequestException($"The answer from {ProviderHarness.Host} was lost.");
        }

        return response;
    }

    /// <summary>Captures a request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The record of it.</returns>
    private static async Task<RecordedRequest> RecordAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var address = request.RequestUri ?? throw new InvalidOperationException("The request has no address.");
        var path = Uri.UnescapeDataString(address.AbsolutePath);
        if (path.StartsWith(ApiPrefix, StringComparison.Ordinal))
        {
            path = path[ApiPrefix.Length..];
        }

        var form = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(ct);
        var authorization = request.Headers.TryGetValues("Authorization", out var values)
            ? string.Join(",", values)
            : string.Empty;
        return new RecordedRequest(
            request.Method,
            path,
            address.AbsoluteUri,
            Decode(address.Query),
            Decode(form),
            authorization);
    }

    /// <summary>Decodes a query string or a form body.</summary>
    /// <param name="text">The text, which may start with a question mark.</param>
    /// <returns>The pairs, names and values decoded.</returns>
    private static Dictionary<string, string> Decode(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in text.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            var name = Uri.UnescapeDataString(parts[0].Replace('+', ' '));
            var value = parts.Length == 2 ? Uri.UnescapeDataString(parts[1].Replace('+', ' ')) : string.Empty;
            result[name] = value;
        }

        return result;
    }

    /// <summary>Builds a JSON answer.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="json">The body.</param>
    /// <returns>The response.</returns>
    private static HttpResponseMessage Reply(HttpStatusCode status, string json)
    {
        return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    /// <summary>Builds a success answer around some data.</summary>
    /// <param name="data">
    /// The data: a string, a number, a dictionary, a list of dictionaries or <see langword="null"/>.
    /// </param>
    /// <returns>The response.</returns>
    private static HttpResponseMessage Data(object? data)
    {
        return Reply(HttpStatusCode.OK, JsonSerializer.Serialize(new Dictionary<string, object?> { ["data"] = data }));
    }

    /// <summary>Builds the answer the platform gives for most failures: status 500 and a sentence.</summary>
    /// <returns>The response.</returns>
    private static HttpResponseMessage Failure()
    {
        return Reply(
            HttpStatusCode.InternalServerError,
            "{\"data\":null,\"message\":\"a sentence the plugin must not repeat\"}");
    }

    /// <summary>Sends a request to the handler of its path.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage Route(RecordedRequest request)
    {
        var segments = request.Path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var get = request.Method == HttpMethod.Get;
        if (get && segments is ["version"])
        {
            return Data(new Dictionary<string, object?> { ["version"] = SampleVersion, ["release"] = "8.2" });
        }

        if (get && segments is ["cluster", "resources"])
        {
            return Data(Resources());
        }

        if (get && segments is ["cluster", "nextid"])
        {
            return Data(NextId().ToString(CultureInfo.InvariantCulture));
        }

        if (segments is ["nodes", _, "tasks", var upid, "status"] && get)
        {
            return TaskStatus(upid);
        }

        if (segments is ["nodes", var machineNode, "qemu", var id, .. var rest]
            && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var vmid))
        {
            var machine = Find(vmid);
            if (machine is null || machine.Node != machineNode)
            {
                return Failure();
            }

            return Machine(request, machine, rest);
        }

        return Reply(HttpStatusCode.NotFound, "{}");
    }

    /// <summary>Answers a call on one machine.</summary>
    /// <param name="request">The request.</param>
    /// <param name="machine">The machine.</param>
    /// <param name="rest">The path segments after the machine id.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage Machine(RecordedRequest request, FakeMachine machine, string[] rest)
    {
        var method = request.Method;
        if (rest.Length == 0 && method == HttpMethod.Delete)
        {
            return Delete(machine);
        }

        return rest switch
        {
            ["config"] when method == HttpMethod.Get => Data(ReadConfiguration(machine)),
            ["config"] when method == HttpMethod.Put => ChangeConfig(machine, request.Form),
            ["resize"] when method == HttpMethod.Put => Resize(machine, request.Form),
            ["status", "current"] when method == HttpMethod.Get => Data(Status(machine)),
            ["clone"] when method == HttpMethod.Post => Clone(machine, request.Form),
            ["status", "start"] when method == HttpMethod.Post => PowerChange(machine, true, "qmstart"),
            ["status", "shutdown"] when method == HttpMethod.Post => PowerChange(machine, false, "qmshutdown"),
            ["status", "reboot"] when method == HttpMethod.Post => Reboot(machine),
            _ => Reply(HttpStatusCode.NotFound, "{}"),
        };
    }

    /// <summary>Lists every machine and template, and one container the plugin must ignore.</summary>
    /// <returns>The resource entries.</returns>
    private List<Dictionary<string, object?>> Resources()
    {
        var items = _machines.Select(machine => new Dictionary<string, object?>
        {
            ["id"] = "qemu/" + machine.Vmid.ToString(CultureInfo.InvariantCulture),
            ["type"] = "qemu",
            ["vmid"] = machine.Vmid,
            ["node"] = machine.Node,
            ["name"] = machine.Name,
            ["status"] = StatusWord(machine),
            ["template"] = machine.Template ? 1 : 0,
            ["tags"] = machine.Tags,
            ["maxcpu"] = machine.Cores,
            ["maxmem"] = machine.MemoryMiB * ProxmoxSizes.BytesPerMiB,
            ["maxdisk"] = machine.DiskGiB * ProxmoxSizes.BytesPerGiB,
        }).ToList();
        items.Add(new Dictionary<string, object?>
        {
            ["id"] = "lxc/900",
            ["type"] = "lxc",
            ["vmid"] = 900,
            ["node"] = DefaultNode,
            ["name"] = "a-container",
            ["status"] = "running",
        });
        return items;
    }

    /// <summary>
    /// Answers a read of a configuration, lifting the clone lock once it has been seen as often as the test wants.
    /// </summary>
    /// <param name="machine">The machine.</param>
    /// <returns>The configuration members.</returns>
    private static Dictionary<string, object?> ReadConfiguration(FakeMachine machine)
    {
        var configuration = Configuration(machine);
        if (machine.Lock is not null)
        {
            if (machine.LockReadsLeft <= 0)
            {
                machine.Lock = null;
            }
            else
            {
                machine.LockReadsLeft--;
            }
        }

        return configuration;
    }

    /// <summary>Builds a machine's configuration as the platform answers it.</summary>
    /// <param name="machine">The machine.</param>
    /// <returns>The configuration members.</returns>
    private static Dictionary<string, object?> Configuration(FakeMachine machine)
    {
        var vmid = machine.Vmid.ToString(CultureInfo.InvariantCulture);
        var gib = machine.DiskGiB.ToString(CultureInfo.InvariantCulture);
        var configuration = new Dictionary<string, object?>
        {
            ["cores"] = machine.Cores,
            ["memory"] = machine.MemoryMiB,
            ["boot"] = "order=" + machine.BootKey + ";net0",
            [machine.BootKey] = "local-lvm:vm-" + vmid + "-disk-0,size=" + gib + "G",
            ["ide2"] = "none,media=cdrom",
        };
        if (machine.Name is not null)
        {
            configuration["name"] = machine.Name;
        }

        if (machine.Description is not null)
        {
            configuration["description"] = machine.Description;
        }

        if (machine.Tags is not null)
        {
            configuration["tags"] = machine.Tags;
        }

        if (machine.Lock is not null)
        {
            configuration["lock"] = machine.Lock;
        }

        return configuration;
    }

    /// <summary>Gives the power state word of a machine as the platform writes it.</summary>
    /// <param name="machine">The machine.</param>
    /// <returns>The word.</returns>
    private static string StatusWord(FakeMachine machine)
    {
        if (machine.Paused)
        {
            return "paused";
        }

        return machine.Running ? "running" : "stopped";
    }

    /// <summary>Builds a machine's live figures.</summary>
    /// <param name="machine">The machine.</param>
    /// <returns>The figures.</returns>
    private static Dictionary<string, object?> Status(FakeMachine machine)
    {
        return new Dictionary<string, object?>
        {
            ["status"] = StatusWord(machine),
            ["cpu"] = 0.25,
            ["mem"] = machine.MemoryMiB * ProxmoxSizes.BytesPerMiB / 2,
            ["maxmem"] = machine.MemoryMiB * ProxmoxSizes.BytesPerMiB,
            ["maxdisk"] = machine.DiskGiB * ProxmoxSizes.BytesPerGiB,
        };
    }

    /// <summary>Gives the lowest machine id that is free, as the platform does.</summary>
    /// <returns>The id.</returns>
    private int NextId()
    {
        var candidate = ProxmoxVmIds.Min;
        while (_machines.Any(machine => machine.Vmid == candidate))
        {
            candidate++;
        }

        return candidate;
    }

    /// <summary>Makes a machine from a template.</summary>
    /// <param name="template">The template.</param>
    /// <param name="form">The parameters of the clone.</param>
    /// <returns>
    /// The answer with the task id, or a failure when the source is not a template or the id is taken.
    /// </returns>
    private HttpResponseMessage Clone(FakeMachine template, IReadOnlyDictionary<string, string> form)
    {
        var newIdText = form.GetValueOrDefault("newid");
        if (!template.Template
            || !int.TryParse(newIdText, NumberStyles.None, CultureInfo.InvariantCulture, out var newId)
            || Find(newId) is not null)
        {
            return Failure();
        }

        var machine = new FakeMachine
        {
            Vmid = newId,
            Node = template.Node,
            Name = form.GetValueOrDefault("name"),
            Description = form.GetValueOrDefault("description"),
            Cores = template.Cores,
            MemoryMiB = template.MemoryMiB,
            DiskGiB = template.DiskGiB,
            BootKey = template.BootKey,
            Lock = "clone",
            LockReadsLeft = LockReads,
        };
        _machines.Add(machine);
        return StartTask(template.Node, "qmclone", newId);
    }

    /// <summary>Applies a configuration change.</summary>
    /// <param name="machine">The machine.</param>
    /// <param name="form">The parameters of the change.</param>
    /// <returns>The answer, a failure for a locked machine.</returns>
    private static HttpResponseMessage ChangeConfig(FakeMachine machine, IReadOnlyDictionary<string, string> form)
    {
        if (machine.Lock is not null)
        {
            return Failure();
        }

        foreach (var (name, value) in form)
        {
            switch (name)
            {
                case "cores":
                    machine.Cores = int.Parse(value, CultureInfo.InvariantCulture);
                    break;
                case "memory":
                    machine.MemoryMiB = int.Parse(value, CultureInfo.InvariantCulture);
                    break;
                case "tags":
                    machine.Tags = value;
                    break;
                case "delete" when value == "tags":
                    machine.Tags = null;
                    break;
                case "ciuser":
                    machine.CloudInitUser = value;
                    break;
                case "cipassword":
                    machine.CloudInitPassword = value;
                    break;
                case "sshkeys":
                    machine.SshKeys = value;
                    break;
            }
        }

        return Data(null);
    }

    /// <summary>Grows a disk; a smaller size is an error, as on the platform.</summary>
    /// <param name="machine">The machine.</param>
    /// <param name="form">The parameters of the resize.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage Resize(FakeMachine machine, IReadOnlyDictionary<string, string> form)
    {
        var size = form.GetValueOrDefault("size") ?? string.Empty;
        if (form.GetValueOrDefault("disk") != machine.BootKey
            || !size.EndsWith('G')
            || !int.TryParse(size[..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var gib)
            || gib < machine.DiskGiB)
        {
            return Failure();
        }

        machine.DiskGiB = gib;
        return Data(null);
    }

    /// <summary>Starts or shuts down a machine; a machine already in the state, or a locked one, is an error.</summary>
    /// <param name="machine">The machine.</param>
    /// <param name="wantRunning">The state the call asks for.</param>
    /// <param name="kind">The kind of task.</param>
    /// <returns>The answer with the task id.</returns>
    private HttpResponseMessage PowerChange(FakeMachine machine, bool wantRunning, string kind)
    {
        if (machine.Lock is not null || machine.Running == wantRunning)
        {
            return Failure();
        }

        machine.Running = wantRunning;
        return StartTask(machine.Node, kind, machine.Vmid);
    }

    /// <summary>Restarts a machine; a stopped or locked one is an error.</summary>
    /// <param name="machine">The machine.</param>
    /// <returns>The answer with the task id.</returns>
    private HttpResponseMessage Reboot(FakeMachine machine)
    {
        return machine.Lock is not null
            || !machine.Running
            ? Failure()
            : StartTask(machine.Node, "qmreboot", machine.Vmid);
    }

    /// <summary>Deletes a machine; a running or locked one is an error.</summary>
    /// <param name="machine">The machine.</param>
    /// <returns>The answer with the task id.</returns>
    private HttpResponseMessage Delete(FakeMachine machine)
    {
        if (machine.Lock is not null || machine.Running)
        {
            return Failure();
        }

        _machines.Remove(machine);
        return StartTask(machine.Node, "qmdestroy", machine.Vmid);
    }

    /// <summary>Starts a task.</summary>
    /// <param name="node">The node it runs on.</param>
    /// <param name="kind">The kind of task.</param>
    /// <param name="vmid">The machine it concerns.</param>
    /// <returns>The answer with the task id.</returns>
    private HttpResponseMessage StartTask(string node, string kind, int vmid)
    {
        _taskCounter++;
        var upid = $"UPID:{node}:{_taskCounter:X8}:0000ABCD:65F0A0B1:{kind}:{vmid}:hostpanel@pve!panel:";
        _tasks[upid] = new FakeTask(TaskPolls);
        return Data(upid);
    }

    /// <summary>Answers a read of a task's status.</summary>
    /// <param name="upid">The task id.</param>
    /// <returns>The answer: running while the task has polls left, then stopped with its exit status.</returns>
    private HttpResponseMessage TaskStatus(string upid)
    {
        if (!_tasks.TryGetValue(upid, out var task))
        {
            return Failure();
        }

        if (TasksNeverEnd || IsHanging(upid) || task.PollsLeft > 0)
        {
            task.PollsLeft--;
            return Data(new Dictionary<string, object?> { ["status"] = "running" });
        }

        return Data(
            new Dictionary<string, object?> { ["status"] = "stopped", ["exitstatus"] = FailTasks ? FailedExit : "OK" });
    }

    /// <summary>Tells whether a task is of the kind that never ends.</summary>
    /// <param name="upid">The task id, which holds the kind between colons.</param>
    /// <returns><see langword="true"/> when the task is of <see cref="HangingTaskKind"/>.</returns>
    private bool IsHanging(string upid)
    {
        return HangingTaskKind is not null && upid.Contains(":" + HangingTaskKind + ":", StringComparison.Ordinal);
    }

    /// <summary>The state of one task.</summary>
    private sealed class FakeTask
    {
        /// <summary>Initializes the task.</summary>
        /// <param name="polls">How many times it answers running.</param>
        public FakeTask(int polls)
        {
            PollsLeft = polls;
        }

        /// <summary>Gets or sets how many times the task still answers running.</summary>
        public int PollsLeft { get; set; }
    }
}
