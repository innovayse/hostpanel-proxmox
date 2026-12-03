using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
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

    /// <summary>The moment every snapshot and backup of the fake is dated.</summary>
    private static readonly DateTimeOffset SnapshotTime = new(2026, 11, 12, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The rule for the name of a snapshot that the fake holds, as the platform does.</summary>
    private static readonly Regex SnapshotNamePattern = new("^[A-Za-z][A-Za-z0-9_]{1,39}$", RegexOptions.Compiled);

    /// <summary>
    /// The exit status of a task that failed; it carries a sentence that echoes what the caller sent, as the real log
    /// does.
    /// </summary>
    private const string FailedExit = "clone failed: hostname 'secret-looking-name' is not allowed";

    /// <summary>The machines and templates, in the order they were added.</summary>
    private readonly List<FakeMachine> _machines = [];

    /// <summary>The tasks by id.</summary>
    private readonly Dictionary<string, FakeTask> _tasks = new(StringComparer.Ordinal);

    /// <summary>The backups the cluster holds, on every storage.</summary>
    private readonly List<FakeBackup> _backups = [];

    /// <summary>The number of tasks started, which makes every task id different.</summary>
    private int _taskCounter;

    /// <summary>The number of backups made, which makes every volume id different.</summary>
    private int _backupCounter;

    /// <summary>Gets every request the plugin sent, in order.</summary>
    public List<RecordedRequest> Requests { get; } = [];

    /// <summary>Gets the backups the cluster holds, on every storage.</summary>
    public IReadOnlyList<FakeBackup> Backups => _backups;

    /// <summary>
    /// Gets or sets a value indicating whether deleting a backup answers a task; the platform answers none for a
    /// storage that deletes at once.
    /// </summary>
    public bool DeleteBackupAnswersTask { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the storage listing ignores the machine filter of the request and lists
    /// every backup of the storage, as a platform that does not apply the filter would.
    /// </summary>
    public bool IgnoresVmidFilter { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the storage listing holds no backup, as a listing that lags behind the
    /// task that made them would.
    /// </summary>
    public bool HidesBackups { get; set; }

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
    /// Adds a machine the way the plugin would have made it: its description names the installation and the service and
    /// it carries the installation's managed tag.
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
        string? tags = ProviderHarness.ManagedTag)
    {
        var machine = new FakeMachine
        {
            Vmid = vmid,
            Name = name,
            Running = running,
            Description = ProxmoxMarkers.Description(ProviderHarness.Installation, serviceId),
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

    /// <summary>Adds a backup of a machine to a storage.</summary>
    /// <param name="vmid">The id of the machine the backup is of.</param>
    /// <param name="storage">The id of the storage.</param>
    /// <param name="notes">The notes of the backup, or <see langword="null"/> for none.</param>
    /// <returns>The backup.</returns>
    public FakeBackup AddBackup(int vmid, string storage, string? notes)
    {
        _backupCounter++;
        var volid = $"{storage}:backup/vzdump-qemu-{vmid}-2026_11_12-09_00_{_backupCounter:D2}.vma.zst";
        var backup = new FakeBackup(storage, volid, vmid, notes);
        _backups.Add(backup);
        return backup;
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

        if (segments is ["nodes", var dumpNode, "vzdump"] && request.Method == HttpMethod.Post)
        {
            return StartBackup(dumpNode, request.Form);
        }

        if (segments is ["nodes", var restoreNode, "qemu"] && request.Method == HttpMethod.Post)
        {
            return RestoreBackup(restoreNode, request.Form);
        }

        if (segments is ["nodes", _, "storage", var storage, "content", .. var volume])
        {
            return StorageContent(request, storage, volume);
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
            ["rrddata"] when method == HttpMethod.Get => Data(TrafficHistory(machine)),
            ["clone"] when method == HttpMethod.Post => Clone(machine, request.Form),
            ["status", "start"] when method == HttpMethod.Post => PowerChange(machine, true, "qmstart"),
            ["status", "shutdown"] when method == HttpMethod.Post => PowerChange(machine, false, "qmshutdown"),
            ["status", "reboot"] when method == HttpMethod.Post => Reboot(machine),
            ["snapshot"] when method == HttpMethod.Get => Data(SnapshotList(machine)),
            ["snapshot"] when method == HttpMethod.Post => CreateSnapshot(machine, request.Form),
            ["snapshot", var name] when method == HttpMethod.Delete => DeleteSnapshot(machine, name),
            ["snapshot", var name, "rollback"] when method == HttpMethod.Post => Rollback(machine, name),
            ["firewall", "options"] when method == HttpMethod.Get => Data(FirewallOptions(machine)),
            ["firewall", "options"] when method == HttpMethod.Put => ChangeFirewallOptions(machine, request.Form),
            ["firewall", "rules"] when method == HttpMethod.Get => Data(FirewallRuleList(machine)),
            ["firewall", "rules"] when method == HttpMethod.Post => AddFirewallRule(machine, request.Form),
            ["firewall", "rules", var position] when method == HttpMethod.Delete =>
                DeleteFirewallRule(machine, position),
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

    /// <summary>Answers the history of a machine's traffic, leaving out the figures a sample does not have.</summary>
    /// <param name="machine">The machine.</param>
    /// <returns>The samples.</returns>
    private static List<Dictionary<string, object?>> TrafficHistory(FakeMachine machine)
    {
        return machine.Traffic.Select(sample =>
        {
            var item = new Dictionary<string, object?> { ["time"] = sample.Time };
            if (sample.In is { } received)
            {
                item["netin"] = received;
            }

            if (sample.Out is { } sent)
            {
                item["netout"] = sent;
            }

            return item;
        }).ToList();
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
            [machine.BootKey] = "local-lvm:vm-" + vmid + "-disk-0,size=" + gib + "G"
                + (string.IsNullOrEmpty(machine.DiskExtras) ? string.Empty : "," + machine.DiskExtras),
            ["ide2"] = "none,media=cdrom",
        };
        if (machine.Net0 is not null)
        {
            configuration["net0"] = machine.Net0;
        }

        if (machine.CpuLimit is { } cpuLimit)
        {
            configuration["cpulimit"] = cpuLimit;
        }

        if (machine.CpuUnits is { } cpuUnits)
        {
            configuration["cpuunits"] = cpuUnits;
        }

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
            Node = form.GetValueOrDefault("target") ?? template.Node,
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
                case "ciuser":
                    machine.CloudInitUser = value;
                    break;
                case "cipassword":
                    machine.CloudInitPassword = value;
                    break;
                case "sshkeys":
                    machine.SshKeys = value;
                    break;
                case "net0":
                    machine.Net0 = value;
                    break;
                case "cpulimit":
                    machine.CpuLimit = int.Parse(value, CultureInfo.InvariantCulture);
                    break;
                case "cpuunits":
                    machine.CpuUnits = int.Parse(value, CultureInfo.InvariantCulture);
                    break;
                case "ipconfig0":
                    machine.IpConfig = value;
                    break;
                case "nameserver":
                    machine.Nameserver = value;
                    break;
                case "searchdomain":
                    machine.SearchDomain = value;
                    break;
                default:
                    if (name == machine.BootKey)
                    {
                        machine.DiskExtras = string.Join(
                            ',',
                            value.Split(',').Skip(1).Where(part => !part.StartsWith("size=", StringComparison.Ordinal)));
                    }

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
    /// <param name="onDone">
    /// What the platform does once the task has ended with success, or <see langword="null"/>.
    /// </param>
    /// <returns>The answer with the task id.</returns>
    private HttpResponseMessage StartTask(string node, string kind, int vmid, Action? onDone = null)
    {
        _taskCounter++;
        var upid = $"UPID:{node}:{_taskCounter:X8}:0000ABCD:65F0A0B1:{kind}:{vmid}:hostpanel@pve!panel:";
        _tasks[upid] = new FakeTask(TaskPolls, onDone);
        return Data(upid);
    }

    /// <summary>Lists the snapshots of a machine, with the live state the platform lists beside them.</summary>
    /// <param name="machine">The machine.</param>
    /// <returns>The entries.</returns>
    private static List<Dictionary<string, object?>> SnapshotList(FakeMachine machine)
    {
        var entries = machine.Snapshots
            .Select(snapshot => new Dictionary<string, object?>
            {
                ["name"] = snapshot.Name,
                ["description"] = "Taken by a test",
                ["snaptime"] = snapshot.Time.ToUnixTimeSeconds(),
            })
            .ToList();
        entries.Add(new Dictionary<string, object?> { ["name"] = "current", ["description"] = "You are here!" });
        return entries;
    }

    /// <summary>
    /// Takes a snapshot; a name the platform refuses, a name that exists and a locked machine are errors.
    /// </summary>
    /// <param name="machine">The machine.</param>
    /// <param name="form">The parameters of the snapshot.</param>
    /// <returns>The answer with the task id.</returns>
    private HttpResponseMessage CreateSnapshot(FakeMachine machine, IReadOnlyDictionary<string, string> form)
    {
        var name = form.GetValueOrDefault("snapname") ?? string.Empty;
        if (machine.Lock is not null
            || !SnapshotNamePattern.IsMatch(name)
            || machine.Snapshots.Any(snapshot => snapshot.Name == name))
        {
            return Failure();
        }

        machine.Snapshots.Add(new FakeSnapshot(name, SnapshotTime));
        return StartTask(machine.Node, "qmsnapshot", machine.Vmid);
    }

    /// <summary>Deletes a snapshot; one that is not there and a locked machine are errors.</summary>
    /// <param name="machine">The machine.</param>
    /// <param name="name">The name of the snapshot.</param>
    /// <returns>The answer with the task id.</returns>
    private HttpResponseMessage DeleteSnapshot(FakeMachine machine, string name)
    {
        var snapshot = machine.Snapshots.FirstOrDefault(candidate => candidate.Name == name);
        if (machine.Lock is not null || snapshot is null)
        {
            return Failure();
        }

        machine.Snapshots.Remove(snapshot);
        return StartTask(machine.Node, "qmdelsnapshot", machine.Vmid);
    }

    /// <summary>
    /// Rolls a machine back; a snapshot that is not there, a locked machine and a running one are errors.
    /// </summary>
    /// <param name="machine">The machine.</param>
    /// <param name="name">The name of the snapshot.</param>
    /// <returns>The answer with the task id.</returns>
    private HttpResponseMessage Rollback(FakeMachine machine, string name)
    {
        if (machine.Lock is not null || machine.Running || machine.Snapshots.All(snapshot => snapshot.Name != name))
        {
            return Failure();
        }

        machine.RolledBackTo = name;
        return StartTask(machine.Node, "qmrollback", machine.Vmid);
    }

    /// <summary>Starts a backup; the backup is listed once the task has ended, as on the platform.</summary>
    /// <param name="node">The node.</param>
    /// <param name="form">The parameters of the backup.</param>
    /// <returns>The answer with the task id, or a failure for a machine that is not there or is locked.</returns>
    private HttpResponseMessage StartBackup(string node, IReadOnlyDictionary<string, string> form)
    {
        var storage = form.GetValueOrDefault("storage");
        if (!int.TryParse(form.GetValueOrDefault("vmid"), NumberStyles.None, CultureInfo.InvariantCulture, out var vmid)
            || Find(vmid) is not { Template: false, Lock: null } machine
            || machine.Node != node
            || string.IsNullOrEmpty(storage)
            || form.GetValueOrDefault("mode") != "snapshot")
        {
            return Failure();
        }

        var notes = form.GetValueOrDefault("notes-template");
        return StartTask(node, "vzdump", vmid, () => AddBackup(vmid, storage, notes));
    }

    /// <summary>
    /// Restores a machine from a backup; a missing backup, a running machine and a locked one are errors.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="form">The parameters of the restore.</param>
    /// <returns>The answer with the task id.</returns>
    private HttpResponseMessage RestoreBackup(string node, IReadOnlyDictionary<string, string> form)
    {
        var archive = form.GetValueOrDefault("archive");
        if (!int.TryParse(form.GetValueOrDefault("vmid"), NumberStyles.None, CultureInfo.InvariantCulture, out var vmid)
            || Find(vmid) is not { Running: false, Lock: null } machine
            || machine.Node != node
            || form.GetValueOrDefault("force") != "1"
            || _backups.All(backup => backup.Volid != archive))
        {
            return Failure();
        }

        machine.RestoredFrom = archive;
        return StartTask(node, "qmrestore", vmid);
    }

    /// <summary>Lists or deletes the content of a storage.</summary>
    /// <param name="request">The request.</param>
    /// <param name="storage">The id of the storage.</param>
    /// <param name="volume">The segments after <c>content</c>: none for a listing, the volume id for a delete.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage StorageContent(RecordedRequest request, string storage, string[] volume)
    {
        if (volume.Length == 0 && request.Method == HttpMethod.Get)
        {
            var vmid = request.Query.GetValueOrDefault("vmid");
            var listed = _backups
                .Where(backup => backup.Storage == storage
                    && request.Query.GetValueOrDefault("content") == "backup"
                    && !HidesBackups
                    && (IgnoresVmidFilter
                        || vmid is null
                        || backup.Vmid.ToString(CultureInfo.InvariantCulture) == vmid))
                .Select(BackupEntry)
                .ToList();
            return Data(listed);
        }

        var volid = string.Join('/', volume);
        var found = _backups.FirstOrDefault(backup => backup.Storage == storage && backup.Volid == volid);
        if (volume.Length == 0 || request.Method != HttpMethod.Delete || found is null)
        {
            return Failure();
        }

        _backups.Remove(found);
        return DeleteBackupAnswersTask ? StartTask(DefaultNode, "vzdelete", found.Vmid) : Data(null);
    }

    /// <summary>Builds the listing entry of a backup.</summary>
    /// <param name="backup">The backup.</param>
    /// <returns>The entry.</returns>
    private static Dictionary<string, object?> BackupEntry(FakeBackup backup)
    {
        var entry = new Dictionary<string, object?>
        {
            ["volid"] = backup.Volid,
            ["content"] = "backup",
            ["format"] = "vma.zst",
            ["vmid"] = backup.Vmid,
            ["ctime"] = SnapshotTime.ToUnixTimeSeconds(),
            ["size"] = 1073741824,
        };
        if (backup.Notes is not null)
        {
            entry["notes"] = backup.Notes;
        }

        return entry;
    }

    /// <summary>Builds the firewall options of a machine as the platform answers them.</summary>
    /// <param name="machine">The machine.</param>
    /// <returns>The options.</returns>
    private static Dictionary<string, object?> FirewallOptions(FakeMachine machine)
    {
        return new Dictionary<string, object?>
        {
            ["enable"] = machine.FirewallEnabled ? 1 : 0,
            ["policy_in"] = machine.PolicyIn,
            ["policy_out"] = machine.PolicyOut,
        };
    }

    /// <summary>Changes the firewall options of a machine.</summary>
    /// <param name="machine">The machine.</param>
    /// <param name="form">The parameters of the change.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage ChangeFirewallOptions(
        FakeMachine machine,
        IReadOnlyDictionary<string, string> form)
    {
        foreach (var (name, value) in form)
        {
            switch (name)
            {
                case "enable":
                    machine.FirewallEnabled = value == "1";
                    break;
                case "policy_in":
                    machine.PolicyIn = value;
                    break;
                case "policy_out":
                    machine.PolicyOut = value;
                    break;
            }
        }

        return Data(null);
    }

    /// <summary>Lists the firewall rules of a machine, each with its position.</summary>
    /// <param name="machine">The machine.</param>
    /// <returns>The entries.</returns>
    private static List<Dictionary<string, object?>> FirewallRuleList(FakeMachine machine)
    {
        return machine.FirewallRules
            .Select((rule, position) =>
            {
                var entry = rule.ToDictionary(pair => pair.Key, pair => (object?)pair.Value);
                entry["pos"] = position;
                return entry;
            })
            .ToList();
    }

    /// <summary>Adds a firewall rule at the end of the list; a rule with no type or action is an error.</summary>
    /// <param name="machine">The machine.</param>
    /// <param name="form">The parameters of the rule.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage AddFirewallRule(FakeMachine machine, IReadOnlyDictionary<string, string> form)
    {
        if (!form.ContainsKey("type") || !form.ContainsKey("action"))
        {
            return Failure();
        }

        var rule = form.ToDictionary(pair => pair.Key, pair => pair.Value);
        rule.TryAdd("enable", "1");
        machine.FirewallRules.Add(rule);
        return Data(null);
    }

    /// <summary>Deletes the firewall rule at a position; a position that holds none is an error.</summary>
    /// <param name="machine">The machine.</param>
    /// <param name="position">The position as text.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage DeleteFirewallRule(FakeMachine machine, string position)
    {
        if (!int.TryParse(position, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
            || index >= machine.FirewallRules.Count)
        {
            return Failure();
        }

        machine.FirewallRules.RemoveAt(index);
        return Data(null);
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

        if (!FailTasks)
        {
            task.Finish();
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
        /// <summary>What the platform does once the task has ended with success, or <see langword="null"/>.</summary>
        private Action? _onDone;

        /// <summary>Initializes the task.</summary>
        /// <param name="polls">How many times it answers running.</param>
        /// <param name="onDone">
        /// What the platform does once the task has ended with success, or <see langword="null"/>.
        /// </param>
        public FakeTask(int polls, Action? onDone)
        {
            PollsLeft = polls;
            _onDone = onDone;
        }

        /// <summary>Gets or sets how many times the task still answers running.</summary>
        public int PollsLeft { get; set; }

        /// <summary>Does what the platform does once the task has ended with success, once.</summary>
        public void Finish()
        {
            var onDone = _onDone;
            _onDone = null;
            onDone?.Invoke();
        }
    }
}
