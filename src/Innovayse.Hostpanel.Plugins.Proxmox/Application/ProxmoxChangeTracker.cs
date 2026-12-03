using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// Hands every call to the client of the cluster and remembers whether a call that changes something was sent. The
/// client reports a rejected token the same way whenever it happens, and what it means depends on what the operation
/// has written: a rejection before the first change is a clear refusal, and one after it leaves the operation half
/// done, which the host has to retry. This is the one place that knows which of the two it is. A tracker lives for one
/// operation, like the session around it. The marks the plugin keeps in its store count as changes too (see
/// <see cref="ProxmoxTrackedMarks"/>).
/// </summary>
internal sealed class ProxmoxChangeTracker : IProxmoxApi
{
    /// <summary>The client of the cluster every call is handed to.</summary>
    private readonly IProxmoxApi _api;

    /// <summary>Initializes the tracker.</summary>
    /// <param name="api">The client of the cluster.</param>
    public ProxmoxChangeTracker(IProxmoxApi api)
    {
        _api = api;
    }

    /// <summary>
    /// Gets a value indicating whether a call that changes something was sent and was not rejected for its token. A
    /// call that failed in any other way counts, because the platform may have done the work before the failure.
    /// </summary>
    public bool HasChanged { get; private set; }

    /// <summary>
    /// Records that the operation changed something outside the cluster that its outcome depends on, such as a mark
    /// in the plugin store, so a token the platform rejects afterwards leaves the operation half done and not refused.
    /// </summary>
    public void RecordChange()
    {
        HasChanged = true;
    }

    /// <inheritdoc/>
    public Task<string> GetVersionAsync(CancellationToken ct)
    {
        return _api.GetVersionAsync(ct);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<ProxmoxVm>> ListMachinesAsync(CancellationToken ct)
    {
        return _api.ListMachinesAsync(ct);
    }

    /// <inheritdoc/>
    public Task<ProxmoxVmConfig> GetConfigAsync(string node, int vmid, CancellationToken ct)
    {
        return _api.GetConfigAsync(node, vmid, ct);
    }

    /// <inheritdoc/>
    public Task<ProxmoxVmStatus> GetStatusAsync(string node, int vmid, CancellationToken ct)
    {
        return _api.GetStatusAsync(node, vmid, ct);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<ProxmoxTrafficSample>> GetTrafficAsync(string node, int vmid, CancellationToken ct)
    {
        return _api.GetTrafficAsync(node, vmid, ct);
    }

    /// <inheritdoc/>
    public Task<int> NextIdAsync(CancellationToken ct)
    {
        return _api.NextIdAsync(ct);
    }

    /// <inheritdoc/>
    public Task<ProxmoxTask> CloneAsync(string node, int templateVmid, ProxmoxCloneOrder order, CancellationToken ct)
    {
        return WriteAsync(() => _api.CloneAsync(node, templateVmid, order, ct));
    }

    /// <inheritdoc/>
    public Task ChangeConfigAsync(string node, int vmid, ProxmoxConfigChange change, CancellationToken ct)
    {
        return WriteAsync(() => _api.ChangeConfigAsync(node, vmid, change, ct));
    }

    /// <inheritdoc/>
    public Task ResizeDiskAsync(string node, int vmid, string diskKey, long sizeGiB, CancellationToken ct)
    {
        return WriteAsync(() => _api.ResizeDiskAsync(node, vmid, diskKey, sizeGiB, ct));
    }

    /// <inheritdoc/>
    public Task<ProxmoxTask> StartAsync(string node, int vmid, CancellationToken ct)
    {
        return WriteAsync(() => _api.StartAsync(node, vmid, ct));
    }

    /// <inheritdoc/>
    public Task<ProxmoxTask> ShutdownAsync(string node, int vmid, CancellationToken ct)
    {
        return WriteAsync(() => _api.ShutdownAsync(node, vmid, ct));
    }

    /// <inheritdoc/>
    public Task<ProxmoxTask> RebootAsync(string node, int vmid, CancellationToken ct)
    {
        return WriteAsync(() => _api.RebootAsync(node, vmid, ct));
    }

    /// <inheritdoc/>
    public Task<ProxmoxTask> DeleteAsync(string node, int vmid, CancellationToken ct)
    {
        return WriteAsync(() => _api.DeleteAsync(node, vmid, ct));
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<ProxmoxSnapshot>> ListSnapshotsAsync(string node, int vmid, CancellationToken ct)
    {
        return _api.ListSnapshotsAsync(node, vmid, ct);
    }

    /// <inheritdoc/>
    public Task<ProxmoxTask> CreateSnapshotAsync(string node, int vmid, string name, CancellationToken ct)
    {
        return WriteAsync(() => _api.CreateSnapshotAsync(node, vmid, name, ct));
    }

    /// <inheritdoc/>
    public Task<ProxmoxTask> DeleteSnapshotAsync(string node, int vmid, string name, CancellationToken ct)
    {
        return WriteAsync(() => _api.DeleteSnapshotAsync(node, vmid, name, ct));
    }

    /// <inheritdoc/>
    public Task<ProxmoxTask> RollbackSnapshotAsync(string node, int vmid, string name, CancellationToken ct)
    {
        return WriteAsync(() => _api.RollbackSnapshotAsync(node, vmid, name, ct));
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<ProxmoxBackup>> ListBackupsAsync(
        string node,
        string storage,
        int vmid,
        CancellationToken ct)
    {
        return _api.ListBackupsAsync(node, storage, vmid, ct);
    }

    /// <inheritdoc/>
    public Task<ProxmoxTask> StartBackupAsync(
        string node,
        int vmid,
        string storage,
        string notes,
        CancellationToken ct)
    {
        return WriteAsync(() => _api.StartBackupAsync(node, vmid, storage, notes, ct));
    }

    /// <inheritdoc/>
    public Task<ProxmoxTask?> DeleteBackupAsync(string node, string storage, string volid, CancellationToken ct)
    {
        return WriteAsync(() => _api.DeleteBackupAsync(node, storage, volid, ct));
    }

    /// <inheritdoc/>
    public Task<ProxmoxTask> RestoreBackupAsync(string node, int vmid, string volid, CancellationToken ct)
    {
        return WriteAsync(() => _api.RestoreBackupAsync(node, vmid, volid, ct));
    }

    /// <inheritdoc/>
    public Task<ProxmoxFirewallOptions> GetFirewallOptionsAsync(string node, int vmid, CancellationToken ct)
    {
        return _api.GetFirewallOptionsAsync(node, vmid, ct);
    }

    /// <inheritdoc/>
    public Task OpenFirewallAsync(string node, int vmid, CancellationToken ct)
    {
        return WriteAsync(() => _api.OpenFirewallAsync(node, vmid, ct));
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<ProxmoxFirewallEntry>> ListFirewallRulesAsync(
        string node,
        int vmid,
        CancellationToken ct)
    {
        return _api.ListFirewallRulesAsync(node, vmid, ct);
    }

    /// <inheritdoc/>
    public Task AddFirewallRuleAsync(string node, int vmid, VirtualServerFirewallRule rule, CancellationToken ct)
    {
        return WriteAsync(() => _api.AddFirewallRuleAsync(node, vmid, rule, ct));
    }

    /// <inheritdoc/>
    public Task DeleteFirewallRuleAsync(string node, int vmid, int position, CancellationToken ct)
    {
        return WriteAsync(() => _api.DeleteFirewallRuleAsync(node, vmid, position, ct));
    }

    /// <inheritdoc/>
    public Task<ProxmoxTaskState> GetTaskStateAsync(ProxmoxTask task, CancellationToken ct)
    {
        return _api.GetTaskStateAsync(task, ct);
    }

    /// <summary>Sends a call that changes something and records that it was sent.</summary>
    /// <typeparam name="T">What the call answers.</typeparam>
    /// <param name="write">The call.</param>
    /// <returns>The answer of the call.</returns>
    /// <exception cref="ProxmoxAccessDeniedException">The platform rejected the token; nothing is recorded.</exception>
    private async Task<T> WriteAsync<T>(Func<Task<T>> write)
    {
        var denied = false;
        try
        {
            return await write();
        }
        catch (ProxmoxAccessDeniedException)
        {
            denied = true;
            throw;
        }
        finally
        {
            HasChanged |= !denied;
        }
    }

    /// <summary>Sends a call that changes something, answers nothing, and records that it was sent.</summary>
    /// <param name="write">The call.</param>
    /// <returns>A task that completes when the call has.</returns>
    /// <exception cref="ProxmoxAccessDeniedException">The platform rejected the token; nothing is recorded.</exception>
    private async Task WriteAsync(Func<Task> write)
    {
        await WriteAsync(async () =>
        {
            await write();
            return true;
        });
    }
}
