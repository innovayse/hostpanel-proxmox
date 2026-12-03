using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;

/// <summary>
/// The calls the plugin makes to one Proxmox VE cluster, in the plugin's own terms. A token the platform does not
/// accept (HTTP 401 or 403) is always a <see cref="Domain.Exceptions.ProxmoxAccessDeniedException"/>, whether or not an
/// earlier call changed something: the caller knows what it has written, and it decides whether the rejection is a
/// refusal or an unfinished operation. A cluster that gives no answer is a
/// <see cref="Domain.Exceptions.ProxmoxUnreachableException"/>. Any other failure, and any answer that is not the
/// platform's API, is an exception too, because the outcome is then unknown and the host retries. A call that starts an
/// asynchronous task returns it, and the caller waits for it.
/// </summary>
internal interface IProxmoxApi
{
    /// <summary>Reads the version of the platform.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The version text.</returns>
    Task<string> GetVersionAsync(CancellationToken ct);

    /// <summary>Lists every QEMU machine and template the token can see, on every node.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The machines and templates, in the order the platform gave them.</returns>
    Task<IReadOnlyList<ProxmoxVm>> ListMachinesAsync(CancellationToken ct);

    /// <summary>Reads the configuration of one machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The configuration.</returns>
    Task<ProxmoxVmConfig> GetConfigAsync(string node, int vmid, CancellationToken ct);

    /// <summary>Reads the live figures of one machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The figures.</returns>
    Task<ProxmoxVmStatus> GetStatusAsync(string node, int vmid, CancellationToken ct);

    /// <summary>Asks the platform for the next machine id that is free in the cluster.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The id.</returns>
    /// <summary>Reads the history of the network traffic of a machine over the last month.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The samples of the history, empty when the platform holds none.</returns>
    Task<IReadOnlyList<ProxmoxTrafficSample>> GetTrafficAsync(string node, int vmid, CancellationToken ct);

    Task<int> NextIdAsync(CancellationToken ct);

    /// <summary>Starts a full clone of a template.</summary>
    /// <param name="node">The node the template is on; the clone is made there.</param>
    /// <param name="templateVmid">The id of the template.</param>
    /// <param name="order">The id, the name and the description of the new machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that makes the clone.</returns>
    Task<ProxmoxTask> CloneAsync(string node, int templateVmid, ProxmoxCloneOrder order, CancellationToken ct);

    /// <summary>Changes the configuration of one machine; the platform does it at once.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="change">What to change; a member left out is not touched.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the platform accepted the change.</returns>
    Task ChangeConfigAsync(string node, int vmid, ProxmoxConfigChange change, CancellationToken ct);

    /// <summary>Grows a disk to a size; the platform does it at once.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="diskKey">The configuration key of the disk.</param>
    /// <param name="sizeGiB">The size the disk should have, in GiB.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the platform accepted the new size.</returns>
    Task ResizeDiskAsync(string node, int vmid, string diskKey, long sizeGiB, CancellationToken ct);

    /// <summary>Starts a machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that starts it.</returns>
    Task<ProxmoxTask> StartAsync(string node, int vmid, CancellationToken ct);

    /// <summary>
    /// Shuts a machine down: a graceful shutdown that the platform turns into a power off when the guest does not
    /// answer in time.
    /// </summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that shuts it down.</returns>
    Task<ProxmoxTask> ShutdownAsync(string node, int vmid, CancellationToken ct);

    /// <summary>Restarts a running machine gracefully.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that restarts it.</returns>
    Task<ProxmoxTask> RebootAsync(string node, int vmid, CancellationToken ct);

    /// <summary>Deletes a stopped machine and every disk it owns.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that deletes it.</returns>
    Task<ProxmoxTask> DeleteAsync(string node, int vmid, CancellationToken ct);

    /// <summary>Lists the snapshots of one machine, without the live state the platform lists beside them.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The snapshots, in the order the platform gave them.</returns>
    Task<IReadOnlyList<ProxmoxSnapshot>> ListSnapshotsAsync(string node, int vmid, CancellationToken ct);

    /// <summary>Takes a snapshot of a machine, without its memory.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="name">The name of the snapshot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that makes the snapshot.</returns>
    Task<ProxmoxTask> CreateSnapshotAsync(string node, int vmid, string name, CancellationToken ct);

    /// <summary>Deletes a snapshot.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="name">The name of the snapshot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that deletes it.</returns>
    Task<ProxmoxTask> DeleteSnapshotAsync(string node, int vmid, string name, CancellationToken ct);

    /// <summary>Returns a machine to a snapshot; the disks of the machine are replaced.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="name">The name of the snapshot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that rolls the machine back.</returns>
    Task<ProxmoxTask> RollbackSnapshotAsync(string node, int vmid, string name, CancellationToken ct);

    /// <summary>Lists the backups of one machine on a storage.</summary>
    /// <param name="node">The node the storage is read on.</param>
    /// <param name="storage">The id of the backup storage.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The backups, in the order the platform gave them.</returns>
    Task<IReadOnlyList<ProxmoxBackup>> ListBackupsAsync(string node, string storage, int vmid, CancellationToken ct);

    /// <summary>Starts a backup of a machine; the machine keeps running.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="storage">The id of the backup storage.</param>
    /// <param name="notes">The notes of the backup, which hold the name the host asked for.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that makes the backup.</returns>
    Task<ProxmoxTask> StartBackupAsync(string node, int vmid, string storage, string notes, CancellationToken ct);

    /// <summary>Deletes a backup.</summary>
    /// <param name="node">The node the storage is read on.</param>
    /// <param name="storage">The id of the backup storage.</param>
    /// <param name="volid">The id of the backup volume.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that deletes it, or <see langword="null"/> when the platform did it at once.</returns>
    Task<ProxmoxTask?> DeleteBackupAsync(string node, string storage, string volid, CancellationToken ct);

    /// <summary>Restores a machine from a backup, replacing the machine that has the id.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="volid">The id of the backup volume.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that restores the machine.</returns>
    Task<ProxmoxTask> RestoreBackupAsync(string node, int vmid, string volid, CancellationToken ct);

    /// <summary>Reads the firewall switches of one machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The switches.</returns>
    Task<ProxmoxFirewallOptions> GetFirewallOptionsAsync(string node, int vmid, CancellationToken ct);

    /// <summary>
    /// Switches the firewall of a machine on and lets it pass the traffic no rule matches, in both directions.
    /// </summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the platform accepted the change.</returns>
    Task OpenFirewallAsync(string node, int vmid, CancellationToken ct);

    /// <summary>Lists the firewall rules of one machine, in the order they apply.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The rules with their positions; a rule the host's rule cannot describe carries none.</returns>
    Task<IReadOnlyList<ProxmoxFirewallEntry>> ListFirewallRulesAsync(string node, int vmid, CancellationToken ct);

    /// <summary>Adds a firewall rule at the end of the list of a machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the platform accepted the rule.</returns>
    Task AddFirewallRuleAsync(string node, int vmid, VirtualServerFirewallRule rule, CancellationToken ct);

    /// <summary>Deletes the firewall rule at a position; the rules after it move up by one.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="position">The position of the rule in the list.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the platform accepted the delete.</returns>
    Task DeleteFirewallRuleAsync(string node, int vmid, int position, CancellationToken ct);

    /// <summary>Reads where a task is.</summary>
    /// <param name="task">The task.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Running, succeeded or failed.</returns>
    Task<ProxmoxTaskState> GetTaskStateAsync(ProxmoxTask task, CancellationToken ct);
}
