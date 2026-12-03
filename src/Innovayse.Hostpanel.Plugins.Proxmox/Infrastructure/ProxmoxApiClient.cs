using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure;

/// <summary>
/// Calls one Proxmox VE cluster's JSON API over the client the host's transport provides. Reads use GET and deletes use
/// DELETE with their arguments in the address, which never holds a secret; changes use POST or PUT with a form body,
/// which is where a password goes. It never logs, and it never reads a sentence the platform wrote: a token the
/// platform does not accept (HTTP 401 or 403) is always a <see cref="ProxmoxAccessDeniedException"/>, whatever was sent
/// before, a cluster that gives no answer is a <see cref="ProxmoxUnreachableException"/>, and every other failure is a
/// <see cref="ProxmoxApiException"/> that names the call and the status.
/// </summary>
internal sealed class ProxmoxApiClient : IProxmoxApi
{
    /// <summary>The media type the plugin asks the platform to answer in.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>
    /// The latest moment in seconds since the Unix epoch that a date can hold, the end of the year 9999.
    /// </summary>
    private const long MaxEpochSeconds = 253402300799;

    /// <summary>
    /// The most bytes of an answer the plugin reads. The biggest answer is the resource list of a large cluster, which
    /// is a few hundred bytes per machine; anything above this is not a Proxmox VE answer the plugin can use.
    /// </summary>
    internal const int MaxReplyBytes = 4 * 1024 * 1024;

    /// <summary>How long the wait for the headers of an answer may take.</summary>
    internal static readonly TimeSpan HeadersTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// How long reading the body of an answer may take, counted from the moment the headers arrived. Nothing else
    /// bounds a body that stops arriving.
    /// </summary>
    internal static readonly TimeSpan BodyTimeout = TimeSpan.FromSeconds(60);

    /// <summary>The client from the host's transport; the host owns its connection pool.</summary>
    private readonly HttpClient _http;

    /// <summary>Where the cluster answers and the token the requests are signed with.</summary>
    private readonly ProxmoxEndpoint _endpoint;

    /// <summary>Sends the requests and reads the bodies, with the deadlines running on its clock.</summary>
    private readonly PluginHttp _pluginHttp;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">The client created by the host's transport for this operation.</param>
    /// <param name="endpoint">Where the cluster answers and the token to sign with.</param>
    /// <param name="pluginHttp">Sends the requests and reads the bodies.</param>
    public ProxmoxApiClient(HttpClient http, ProxmoxEndpoint endpoint, PluginHttp pluginHttp)
    {
        _http = http;
        _endpoint = endpoint;
        _pluginHttp = pluginHttp;
    }

    /// <inheritdoc/>
    public async Task<string> GetVersionAsync(CancellationToken ct)
    {
        var reply = await SendAsync(Get(ProxmoxOperations.GetVersion, ProxmoxPaths.Version), ct);
        return reply.Object?.Text(ProxmoxFields.Version)
            ?? throw Malformed(ProxmoxOperations.GetVersion, reply.Status, ProxmoxProblems.NoVersion);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ProxmoxVm>> ListMachinesAsync(CancellationToken ct)
    {
        var call = Get(
            ProxmoxOperations.ListMachines,
            ProxmoxPaths.ClusterResources,
            Pair(ProxmoxFields.Type, ProxmoxFields.TypeMachines));
        var reply = await SendAsync(call, ct);
        return reply.Items
            .Where(IsQemu)
            .Select(item => ToMachine(item, reply.Status))
            .ToList();
    }

    /// <inheritdoc/>
    public async Task<ProxmoxVmConfig> GetConfigAsync(string node, int vmid, CancellationToken ct)
    {
        var reply = await SendAsync(Get(ProxmoxOperations.GetConfig, ProxmoxPaths.Config(node, vmid)), ct);
        var wire = reply.Object
            ?? throw Malformed(ProxmoxOperations.GetConfig, reply.Status, ProxmoxProblems.NoConfiguration);
        var bootDisk = ProxmoxBootDisk.Find(wire.Fields);
        return new ProxmoxVmConfig(
            wire.Text(ProxmoxFields.Description),
            !string.IsNullOrEmpty(wire.Text(ProxmoxFields.Lock)),
            wire.Text(ProxmoxFields.Tags),
            wire.Integer(ProxmoxFields.Cores),
            wire.Integer(ProxmoxFields.Memory),
            bootDisk,
            wire.Text(ProxmoxFields.Net0),
            bootDisk is null ? null : wire.Text(bootDisk.Key),
            wire.Integer(ProxmoxFields.CpuLimit),
            wire.Integer(ProxmoxFields.CpuUnits));
    }

    /// <inheritdoc/>
    public async Task<ProxmoxVmStatus> GetStatusAsync(string node, int vmid, CancellationToken ct)
    {
        var reply = await SendAsync(Get(ProxmoxOperations.GetStatus, ProxmoxPaths.Status(node, vmid)), ct);
        var wire = reply.Object ?? throw Malformed(ProxmoxOperations.GetStatus, reply.Status, ProxmoxProblems.NoStatus);
        return new ProxmoxVmStatus(
            PowerOf(wire.Text(ProxmoxFields.Status)),
            wire.Number(ProxmoxFields.Cpu),
            wire.Long(ProxmoxFields.Mem),
            wire.Long(ProxmoxFields.MaxMem),
            wire.Long(ProxmoxFields.MaxDisk));
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ProxmoxTrafficSample>> GetTrafficAsync(
        string node,
        int vmid,
        CancellationToken ct)
    {
        var call = Get(
            ProxmoxOperations.GetTraffic,
            ProxmoxPaths.History(node, vmid),
            Pair(ProxmoxFields.Timeframe, ProxmoxFields.TimeframeMonth),
            Pair(ProxmoxFields.ConsolidationFunction, ProxmoxFields.Average));
        var reply = await SendAsync(call, ct);
        var samples = new List<ProxmoxTrafficSample>();
        foreach (var item in reply.Items)
        {
            if (item.Long(ProxmoxFields.SampleTime) is not { } time)
            {
                continue;
            }

            var received = item.Number(ProxmoxFields.NetIn);
            var sent = item.Number(ProxmoxFields.NetOut);
            samples.Add(new ProxmoxTrafficSample(
                time,
                received is null && sent is null ? null : (received ?? 0) + (sent ?? 0)));
        }

        return samples;
    }

    /// <inheritdoc/>
    public async Task<int> NextIdAsync(CancellationToken ct)
    {
        var reply = await SendAsync(Get(ProxmoxOperations.NextId, ProxmoxPaths.NextId), ct);
        return ProxmoxVmIds.TryParse(reply.Value, out var vmid)
            ? vmid
            : throw Malformed(ProxmoxOperations.NextId, reply.Status, ProxmoxProblems.NoMachineId);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> CloneAsync(
        string node,
        int templateVmid,
        ProxmoxCloneOrder order,
        CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>
        {
            Pair(ProxmoxFields.NewId, ProxmoxVmIds.Format(order.NewVmid)),
            Pair(ProxmoxFields.Full, ProxmoxFields.On),
            Pair(ProxmoxFields.Description, order.Description),
        };
        if (order.Name is not null)
        {
            arguments.Add(Pair(ProxmoxFields.Name, order.Name));
        }

        AddPlacement(arguments, node, order.Placement);

        var path = ProxmoxPaths.Clone(node, templateVmid);
        var reply = await SendAsync(new ProxmoxCall(HttpMethod.Post, ProxmoxOperations.Clone, path, arguments), ct);
        return TaskOf(node, reply, ProxmoxOperations.Clone);
    }

    /// <inheritdoc/>
    public async Task ChangeConfigAsync(string node, int vmid, ProxmoxConfigChange change, CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>();
        if (change.Cores is { } cores)
        {
            arguments.Add(Pair(ProxmoxFields.Cores, cores.ToString(CultureInfo.InvariantCulture)));
        }

        if (change.MemoryMiB is { } memory)
        {
            arguments.Add(Pair(ProxmoxFields.Memory, memory.ToString(CultureInfo.InvariantCulture)));
        }

        if (change.Tags is not null)
        {
            arguments.Add(Pair(ProxmoxFields.Tags, change.Tags));
        }

        if (change.CloudInitUser is not null)
        {
            arguments.Add(Pair(ProxmoxFields.CloudInitUser, change.CloudInitUser));
        }

        if (change.CloudInitPassword is not null)
        {
            arguments.Add(Pair(ProxmoxFields.CloudInitPassword, change.CloudInitPassword));
        }

        if (change.SshPublicKey is not null)
        {
            // The platform reads this parameter URL encoded, on top of the form encoding every parameter gets.
            arguments.Add(Pair(ProxmoxFields.SshKeys, Uri.EscapeDataString(change.SshPublicKey)));
        }

        if (change.Net0 is not null)
        {
            arguments.Add(Pair(ProxmoxFields.Net0, change.Net0));
        }

        if (change.CpuLimit is { } cpuLimit)
        {
            arguments.Add(Pair(ProxmoxFields.CpuLimit, cpuLimit.ToString(CultureInfo.InvariantCulture)));
        }

        if (change.CpuUnits is { } cpuUnits)
        {
            arguments.Add(Pair(ProxmoxFields.CpuUnits, cpuUnits.ToString(CultureInfo.InvariantCulture)));
        }

        if (change.DiskKey is not null && change.DiskSpec is not null)
        {
            arguments.Add(Pair(change.DiskKey, change.DiskSpec));
        }

        if (change.IpConfig is not null)
        {
            arguments.Add(Pair(ProxmoxFields.IpConfig0, change.IpConfig));
        }

        if (change.Nameserver is not null)
        {
            arguments.Add(Pair(ProxmoxFields.Nameserver, change.Nameserver));
        }

        if (change.SearchDomain is not null)
        {
            arguments.Add(Pair(ProxmoxFields.SearchDomain, change.SearchDomain));
        }

        await SendAsync(
            new ProxmoxCall(HttpMethod.Put, ProxmoxOperations.ChangeConfig, ProxmoxPaths.Config(node, vmid), arguments),
            ct);
    }

    /// <inheritdoc/>
    public async Task ResizeDiskAsync(string node, int vmid, string diskKey, long sizeGiB, CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>
        {
            Pair(ProxmoxFields.Disk, diskKey),
            Pair(ProxmoxFields.Size, sizeGiB.ToString(CultureInfo.InvariantCulture) + ProxmoxFields.GibUnit),
        };
        await SendAsync(
            new ProxmoxCall(HttpMethod.Put, ProxmoxOperations.ResizeDisk, ProxmoxPaths.Resize(node, vmid), arguments),
            ct);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> StartAsync(string node, int vmid, CancellationToken ct)
    {
        var reply = await SendAsync(
            new ProxmoxCall(HttpMethod.Post, ProxmoxOperations.Start, ProxmoxPaths.Start(node, vmid), []),
            ct);
        return TaskOf(node, reply, ProxmoxOperations.Start);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> ShutdownAsync(string node, int vmid, CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>
        {
            Pair(ProxmoxFields.Timeout, ProxmoxFields.GuestTimeoutSeconds),
            Pair(ProxmoxFields.ForceStop, ProxmoxFields.On),
        };
        var reply = await SendAsync(
            new ProxmoxCall(HttpMethod.Post, ProxmoxOperations.Shutdown, ProxmoxPaths.Shutdown(node, vmid), arguments),
            ct);
        return TaskOf(node, reply, ProxmoxOperations.Shutdown);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> RebootAsync(string node, int vmid, CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>
        {
            Pair(ProxmoxFields.Timeout, ProxmoxFields.GuestTimeoutSeconds),
        };
        var reply = await SendAsync(
            new ProxmoxCall(HttpMethod.Post, ProxmoxOperations.Reboot, ProxmoxPaths.Reboot(node, vmid), arguments),
            ct);
        return TaskOf(node, reply, ProxmoxOperations.Reboot);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> DeleteAsync(string node, int vmid, CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>
        {
            Pair(ProxmoxFields.Purge, ProxmoxFields.On),
            Pair(ProxmoxFields.DestroyUnreferencedDisks, ProxmoxFields.On),
        };
        var reply = await SendAsync(
            new ProxmoxCall(HttpMethod.Delete, ProxmoxOperations.Delete, ProxmoxPaths.Machine(node, vmid), arguments),
            ct);
        return TaskOf(node, reply, ProxmoxOperations.Delete);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ProxmoxSnapshot>> ListSnapshotsAsync(string node, int vmid, CancellationToken ct)
    {
        var reply = await SendAsync(Get(ProxmoxOperations.ListSnapshots, ProxmoxPaths.Snapshots(node, vmid)), ct);
        return reply.Items
            .Where(item => !string.Equals(
                item.Text(ProxmoxFields.Name),
                ProxmoxFields.CurrentSnapshot,
                StringComparison.Ordinal))
            .Select(item => ToSnapshot(item, reply.Status))
            .ToList();
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> CreateSnapshotAsync(string node, int vmid, string name, CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>> { Pair(ProxmoxFields.SnapName, name) };
        var call = new ProxmoxCall(
            HttpMethod.Post,
            ProxmoxOperations.CreateSnapshot,
            ProxmoxPaths.Snapshots(node, vmid),
            arguments);
        return TaskOf(node, await SendAsync(call, ct), ProxmoxOperations.CreateSnapshot);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> DeleteSnapshotAsync(string node, int vmid, string name, CancellationToken ct)
    {
        var call = new ProxmoxCall(
            HttpMethod.Delete,
            ProxmoxOperations.DeleteSnapshot,
            ProxmoxPaths.Snapshot(node, vmid, name),
            []);
        return TaskOf(node, await SendAsync(call, ct), ProxmoxOperations.DeleteSnapshot);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> RollbackSnapshotAsync(string node, int vmid, string name, CancellationToken ct)
    {
        var call = new ProxmoxCall(
            HttpMethod.Post,
            ProxmoxOperations.RollbackSnapshot,
            ProxmoxPaths.Rollback(node, vmid, name),
            []);
        return TaskOf(node, await SendAsync(call, ct), ProxmoxOperations.RollbackSnapshot);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ProxmoxBackup>> ListBackupsAsync(
        string node,
        string storage,
        int vmid,
        CancellationToken ct)
    {
        var call = Get(
            ProxmoxOperations.ListBackups,
            ProxmoxPaths.StorageContent(node, storage),
            Pair(ProxmoxFields.Content, ProxmoxFields.ContentBackup),
            Pair(ProxmoxFields.Vmid, ProxmoxVmIds.Format(vmid)));
        var reply = await SendAsync(call, ct);
        return reply.Items.Select(item => ToBackup(item, reply.Status)).ToList();
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> StartBackupAsync(
        string node,
        int vmid,
        string storage,
        string notes,
        CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>
        {
            Pair(ProxmoxFields.Vmid, ProxmoxVmIds.Format(vmid)),
            Pair(ProxmoxFields.Storage, storage),
            Pair(ProxmoxFields.Mode, ProxmoxFields.ModeSnapshot),
            Pair(ProxmoxFields.Compress, ProxmoxFields.CompressZstd),
            Pair(ProxmoxFields.NotesTemplate, notes),
        };
        var call = new ProxmoxCall(
            HttpMethod.Post,
            ProxmoxOperations.StartBackup,
            ProxmoxPaths.VzDump(node),
            arguments);
        return TaskOf(node, await SendAsync(call, ct), ProxmoxOperations.StartBackup);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask?> DeleteBackupAsync(string node, string storage, string volid, CancellationToken ct)
    {
        var call = new ProxmoxCall(
            HttpMethod.Delete,
            ProxmoxOperations.DeleteBackup,
            ProxmoxPaths.StorageVolume(node, storage, volid),
            []);
        var reply = await SendAsync(call, ct);

        // Some storages delete at once and answer no task; the caller has nothing to wait for then.
        return string.IsNullOrWhiteSpace(reply.Value) ? null : new ProxmoxTask(node, reply.Value);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> RestoreBackupAsync(string node, int vmid, string volid, CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>
        {
            Pair(ProxmoxFields.Vmid, ProxmoxVmIds.Format(vmid)),
            Pair(ProxmoxFields.Archive, volid),
            Pair(ProxmoxFields.Force, ProxmoxFields.On),
        };
        var call = new ProxmoxCall(
            HttpMethod.Post,
            ProxmoxOperations.RestoreBackup,
            ProxmoxPaths.NodeMachines(node),
            arguments);
        return TaskOf(node, await SendAsync(call, ct), ProxmoxOperations.RestoreBackup);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxFirewallOptions> GetFirewallOptionsAsync(string node, int vmid, CancellationToken ct)
    {
        var reply = await SendAsync(
            Get(ProxmoxOperations.GetFirewallOptions, ProxmoxPaths.FirewallOptions(node, vmid)),
            ct);
        var wire = reply.Object
            ?? throw Malformed(ProxmoxOperations.GetFirewallOptions, reply.Status, ProxmoxProblems.NoFirewallOptions);
        return ProxmoxFirewallMapping.OptionsOf(wire);
    }

    /// <inheritdoc/>
    public async Task OpenFirewallAsync(string node, int vmid, CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>
        {
            Pair(ProxmoxFields.Enable, ProxmoxFields.On),
            Pair(ProxmoxFields.PolicyIn, ProxmoxFields.PolicyAccept),
            Pair(ProxmoxFields.PolicyOut, ProxmoxFields.PolicyAccept),
        };
        await SendAsync(
            new ProxmoxCall(
                HttpMethod.Put,
                ProxmoxOperations.OpenFirewall,
                ProxmoxPaths.FirewallOptions(node, vmid),
                arguments),
            ct);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ProxmoxFirewallEntry>> ListFirewallRulesAsync(
        string node,
        int vmid,
        CancellationToken ct)
    {
        var reply = await SendAsync(
            Get(ProxmoxOperations.ListFirewallRules, ProxmoxPaths.FirewallRules(node, vmid)),
            ct);
        return reply.Items.Select(item => ToFirewallEntry(item, reply.Status)).ToList();
    }

    /// <inheritdoc/>
    public async Task AddFirewallRuleAsync(
        string node,
        int vmid,
        VirtualServerFirewallRule rule,
        CancellationToken ct)
    {
        await SendAsync(
            new ProxmoxCall(
                HttpMethod.Post,
                ProxmoxOperations.AddFirewallRule,
                ProxmoxPaths.FirewallRules(node, vmid),
                ProxmoxFirewallMapping.ArgumentsOf(rule)),
            ct);
    }

    /// <inheritdoc/>
    public async Task DeleteFirewallRuleAsync(string node, int vmid, int position, CancellationToken ct)
    {
        await SendAsync(
            new ProxmoxCall(
                HttpMethod.Delete,
                ProxmoxOperations.DeleteFirewallRule,
                ProxmoxPaths.FirewallRule(node, vmid, position),
                []),
            ct);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTaskState> GetTaskStateAsync(ProxmoxTask task, CancellationToken ct)
    {
        var reply = await SendAsync(Get(ProxmoxOperations.GetTask, ProxmoxPaths.TaskStatus(task)), ct);
        var wire = reply.Object
            ?? throw Malformed(ProxmoxOperations.GetTask, reply.Status, ProxmoxProblems.NoTaskStatus);
        var status = wire.Text(ProxmoxFields.Status);
        if (string.Equals(status, ProxmoxFields.StatusRunning, StringComparison.Ordinal))
        {
            return ProxmoxTaskState.Running;
        }

        if (!string.Equals(status, ProxmoxFields.StatusStopped, StringComparison.Ordinal))
        {
            throw Malformed(ProxmoxOperations.GetTask, reply.Status, ProxmoxProblems.UnknownTaskStatus);
        }

        return IsSuccess(wire.Text(ProxmoxFields.ExitStatus)) ? ProxmoxTaskState.Succeeded : ProxmoxTaskState.Failed;
    }

    /// <summary>Adds the arguments that say where a clone goes; a choice that is not made adds nothing.</summary>
    /// <param name="arguments">The arguments of the clone so far.</param>
    /// <param name="templateNode">The node the template, and so the request, is on.</param>
    /// <param name="placement">Where the clone goes, or <see langword="null"/> for the platform's choice.</param>
    private static void AddPlacement(
        List<KeyValuePair<string, string>> arguments,
        string templateNode,
        ProxmoxPlacement? placement)
    {
        if (placement is null)
        {
            return;
        }

        if (placement.Storage is not null)
        {
            arguments.Add(Pair(ProxmoxFields.Storage, placement.Storage));
        }

        if (placement.Pool is not null)
        {
            arguments.Add(Pair(ProxmoxFields.Pool, placement.Pool));
        }

        if (placement.Format is not null)
        {
            arguments.Add(Pair(ProxmoxFields.Format, placement.Format));
        }

        // The platform takes the target for another node only, so the template's own node is never named.
        if (placement.MovesFrom(templateNode) && placement.TargetNode is { } target)
        {
            arguments.Add(Pair(ProxmoxFields.Target, target));
        }
    }

    /// <summary>Builds one argument.</summary>
    /// <param name="name">The argument name.</param>
    /// <param name="value">The argument value in clear text.</param>
    /// <returns>The pair.</returns>
    private static KeyValuePair<string, string> Pair(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    /// <summary>Builds a read: a GET with its arguments, if any, in the address.</summary>
    /// <param name="operation">The name of the call.</param>
    /// <param name="path">The path below the API root.</param>
    /// <param name="arguments">The query arguments.</param>
    /// <returns>The call.</returns>
    private static ProxmoxCall Get(string operation, string path, params KeyValuePair<string, string>[] arguments)
    {
        return new ProxmoxCall(HttpMethod.Get, operation, path, arguments);
    }

    /// <summary>Builds the exception for an answer that is a success but not what the plugin needs.</summary>
    /// <param name="operation">The name of the call.</param>
    /// <param name="status">The HTTP status of the answer.</param>
    /// <param name="problem">What was missing, in words that carry no platform text.</param>
    /// <returns>The exception.</returns>
    private static ProxmoxApiException Malformed(string operation, int status, string problem)
    {
        return new ProxmoxApiException(operation, status, problem);
    }

    /// <summary>Reads the task a call started out of its answer.</summary>
    /// <param name="node">The node the call was sent to, which is where the task runs.</param>
    /// <param name="reply">The answer, whose data is the task id.</param>
    /// <param name="operation">The name of the call.</param>
    /// <returns>The task.</returns>
    /// <exception cref="ProxmoxApiException">The answer holds no task id.</exception>
    private static ProxmoxTask TaskOf(string node, ProxmoxReplyWire reply, string operation)
    {
        return string.IsNullOrWhiteSpace(reply.Value)
            ? throw Malformed(operation, reply.Status, ProxmoxProblems.NoTaskId)
            : new ProxmoxTask(node, reply.Value);
    }

    /// <summary>Tells whether a resource entry is a QEMU machine or template, and not a container or storage.</summary>
    /// <param name="item">The entry.</param>
    /// <returns><see langword="true"/> for a QEMU entry.</returns>
    private static bool IsQemu(ProxmoxObjectWire item)
    {
        return string.Equals(item.Text(ProxmoxFields.Type), ProxmoxFields.TypeQemu, StringComparison.Ordinal);
    }

    /// <summary>Reads the resource entry of one machine or template.</summary>
    /// <param name="item">The entry.</param>
    /// <param name="status">The HTTP status of the answer the entry came in, for the failure message.</param>
    /// <returns>The machine.</returns>
    /// <exception cref="ProxmoxApiException">The entry holds no id or no node.</exception>
    private static ProxmoxVm ToMachine(ProxmoxObjectWire item, int status)
    {
        var vmid = item.Integer(ProxmoxFields.Vmid)
            ?? throw Malformed(ProxmoxOperations.ListMachines, status, ProxmoxProblems.EntryWithoutId);
        var node = item.Text(ProxmoxFields.Node)
            ?? throw Malformed(ProxmoxOperations.ListMachines, status, ProxmoxProblems.EntryWithoutNode);
        return new ProxmoxVm(
            vmid,
            node,
            item.Text(ProxmoxFields.Name),
            PowerOf(item.Text(ProxmoxFields.Status)),
            item.Flag(ProxmoxFields.Template),
            item.Text(ProxmoxFields.Tags),
            item.Integer(ProxmoxFields.MaxCpu),
            item.Long(ProxmoxFields.MaxMem),
            item.Long(ProxmoxFields.MaxDisk));
    }

    /// <summary>Reads one entry of a snapshot listing.</summary>
    /// <param name="item">The entry.</param>
    /// <param name="status">The HTTP status of the answer the entry came in, for the failure message.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="ProxmoxApiException">The entry holds no name.</exception>
    private static ProxmoxSnapshot ToSnapshot(ProxmoxObjectWire item, int status)
    {
        var name = item.Text(ProxmoxFields.Name)
            ?? throw Malformed(ProxmoxOperations.ListSnapshots, status, ProxmoxProblems.EntryWithoutKey);
        return new ProxmoxSnapshot(name, EpochOf(item.Long(ProxmoxFields.SnapTime)));
    }

    /// <summary>Reads one entry of a firewall rule listing.</summary>
    /// <param name="item">The entry.</param>
    /// <param name="status">The HTTP status of the answer the entry came in, for the failure message.</param>
    /// <returns>The rule with its position.</returns>
    /// <exception cref="ProxmoxApiException">The entry holds no position.</exception>
    private static ProxmoxFirewallEntry ToFirewallEntry(ProxmoxObjectWire item, int status)
    {
        var position = item.Integer(ProxmoxFields.Position)
            ?? throw Malformed(ProxmoxOperations.ListFirewallRules, status, ProxmoxProblems.EntryWithoutKey);
        return new ProxmoxFirewallEntry(position, ProxmoxFirewallMapping.ManagedRule(item));
    }

    /// <summary>Reads one entry of a storage listing as a backup.</summary>
    /// <param name="item">The entry.</param>
    /// <param name="status">The HTTP status of the answer the entry came in, for the failure message.</param>
    /// <returns>The backup.</returns>
    /// <exception cref="ProxmoxApiException">The entry holds no volume id.</exception>
    private static ProxmoxBackup ToBackup(ProxmoxObjectWire item, int status)
    {
        var volid = item.Text(ProxmoxFields.Volid)
            ?? throw Malformed(ProxmoxOperations.ListBackups, status, ProxmoxProblems.EntryWithoutKey);
        return new ProxmoxBackup(
            volid,
            item.Integer(ProxmoxFields.Vmid) ?? ProxmoxBackup.VmidOfVolume(volid),
            item.Text(ProxmoxFields.Notes),
            EpochOf(item.Long(ProxmoxFields.CreationTime)),
            item.Long(ProxmoxFields.VolumeSize));
    }

    /// <summary>Reads a moment the platform gives in seconds since the Unix epoch.</summary>
    /// <param name="seconds">The seconds, or <see langword="null"/> when the platform did not say.</param>
    /// <returns>The moment, or <see langword="null"/> for none or a figure outside the range a date holds.</returns>
    private static DateTimeOffset? EpochOf(long? seconds)
    {
        return seconds is > 0 and <= MaxEpochSeconds ? DateTimeOffset.FromUnixTimeSeconds(seconds.Value) : null;
    }

    /// <summary>Reads a power state.</summary>
    /// <param name="status">The status word, or <see langword="null"/>.</param>
    /// <returns>Running or stopped for those words, otherwise <see cref="ProxmoxPower.Other"/>.</returns>
    private static ProxmoxPower PowerOf(string? status)
    {
        return status switch
        {
            ProxmoxFields.StatusRunning => ProxmoxPower.Running,
            ProxmoxFields.StatusStopped => ProxmoxPower.Stopped,
            _ => ProxmoxPower.Other,
        };
    }

    /// <summary>
    /// Tells whether a task's exit status is a success: <c>OK</c>, or a warning count after a success.
    /// </summary>
    /// <param name="exitStatus">The exit status text, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for <c>OK</c> and for a status that starts with <c>WARNINGS</c>.</returns>
    private static bool IsSuccess(string? exitStatus)
    {
        if (exitStatus is null)
        {
            return false;
        }

        return string.Equals(exitStatus, ProxmoxFields.ExitOk, StringComparison.Ordinal)
            || exitStatus.StartsWith(ProxmoxFields.ExitWarningsPrefix, StringComparison.Ordinal);
    }

    /// <summary>Sends one call and reads its answer.</summary>
    /// <param name="call">The call.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The data of the answer.</returns>
    /// <exception cref="ProxmoxAccessDeniedException">The platform answered 401 or 403.</exception>
    /// <exception cref="ProxmoxUnreachableException">
    /// The platform gave no answer: the connection failed or timed out, or the answer came from another address.
    /// </exception>
    /// <exception cref="ProxmoxApiException">
    /// The platform answered another status that is not a success, or something that is not its JSON API.
    /// </exception>
    /// <exception cref="ProxmoxReplyTooLargeException">
    /// The answer is larger than <see cref="MaxReplyBytes"/>.
    /// </exception>
    private async Task<ProxmoxReplyWire> SendAsync(ProxmoxCall call, CancellationToken ct)
    {
        IReadOnlyList<KeyValuePair<string, string>> query = call.HasBody ? [] : call.Arguments;
        using var message = new HttpRequestMessage(call.Method, _endpoint.BuildUri(call.Path, query));
        _endpoint.Authorize(message);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));
        if (call.HasBody)
        {
            message.Content = new FormUrlEncodedContent(call.Arguments);
        }

        try
        {
            using var response = await _pluginHttp.SendAsync(_http, message, HeadersTimeout, ct);

            // An answer from another address is not the cluster's, and its body is not read.
            PluginHttp.EnsureFinalHost(response, _endpoint.BaseAddress);
            var status = (int)response.StatusCode;
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new ProxmoxAccessDeniedException();
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new ProxmoxApiException(call.Operation, status, ProxmoxProblems.UnexpectedStatus);
            }

            var body = await _pluginHttp.ReadBoundedAsync(response, MaxReplyBytes, BodyTimeout, ct);
            return ProxmoxReplyReader.Read(call.Operation, status, Encoding.UTF8.GetString(body));
        }
        catch (PluginHttpException fault)
        {
            // The text of the fault can name the host and the port: it is dropped, with no inner exception.
            throw fault.Fault == PluginHttpFault.TooLarge
                ? new ProxmoxReplyTooLargeException(MaxReplyBytes)
                : new ProxmoxUnreachableException(call.Operation);
        }
    }
}
