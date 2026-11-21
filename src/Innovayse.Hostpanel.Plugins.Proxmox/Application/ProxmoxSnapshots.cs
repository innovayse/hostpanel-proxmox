using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// The snapshots of a server: list, take, delete and return to one. The id of a snapshot is its name, which the host
/// chooses. Each operation looks at the machine first and acts only when the wanted state is not there, so a repeat
/// changes nothing. The lock the platform puts on a machine while it works on a snapshot, a backup or a clone is what
/// tells an operation that the machine is busy: it answers <c>Pending</c> and the host asks again.
/// </summary>
internal sealed class ProxmoxSnapshots
{
    /// <summary>The platform the snapshots are read and changed through.</summary>
    private readonly IProxmoxApi _api;

    /// <summary>Waits for the tasks the snapshot calls start.</summary>
    private readonly ProxmoxWaiter _waiter;

    /// <summary>Finds the machine of a service.</summary>
    private readonly ProxmoxInventory _inventory;

    /// <summary>Returns a machine to a snapshot.</summary>
    private readonly ProxmoxRestorer _restorer;

    /// <summary>Structured logger; it receives ids and never a name, a credential or a platform sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the snapshots.</summary>
    /// <param name="api">The platform the snapshots are read and changed through.</param>
    /// <param name="waiter">Waits for the tasks the snapshot calls start.</param>
    /// <param name="inventory">Finds the machine of a service.</param>
    /// <param name="restorer">Returns a machine to a snapshot.</param>
    /// <param name="logger">Structured logger.</param>
    public ProxmoxSnapshots(
        IProxmoxApi api,
        ProxmoxWaiter waiter,
        ProxmoxInventory inventory,
        ProxmoxRestorer restorer,
        ILogger logger)
    {
        _api = api;
        _waiter = waiter;
        _inventory = inventory;
        _restorer = restorer;
        _logger = logger;
    }

    /// <summary>Lists the snapshots of a server.</summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><c>Succeeded</c> with the snapshots, or <c>NotFound</c>.</returns>
    public async Task<ValueResult<IReadOnlyList<VirtualServerRestorePoint>, PanelRefusalReason>> ListAsync(
        PanelService service,
        CancellationToken ct)
    {
        var server = await _inventory.FindOwnedAsync(service, ct);
        if (server is null)
        {
            return ValueResult<IReadOnlyList<VirtualServerRestorePoint>, PanelRefusalReason>.NotFound();
        }

        var snapshots = await _api.ListSnapshotsAsync(server.Vm.Node, server.Vm.Vmid, ct);
        var points = snapshots
            .Select(snapshot => new VirtualServerRestorePoint(snapshot.Name, snapshot.Name, snapshot.CreatedAt, null))
            .ToList();
        return ValueResult<IReadOnlyList<VirtualServerRestorePoint>, PanelRefusalReason>.Done(points);
    }

    /// <summary>Takes a snapshot of a server unless one with the name exists.</summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="name">The name of the snapshot.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c>, <c>AlreadyApplied</c> for a snapshot that exists, <c>Pending</c> while the machine is locked
    /// by other work, <c>NotFound</c>, or <c>Refused</c>: <see cref="PanelRefusalReason.NameInvalid"/> for a name the
    /// platform would not accept and <see cref="PanelRefusalReason.AccessDenied"/> for a suspended server.
    /// </returns>
    /// <exception cref="ProxmoxTaskFailedException">The snapshot task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The snapshot task was still running when the wait ran out.</exception>
    public async Task<PanelActionResult> CreateAsync(PanelService service, string name, CancellationToken ct)
    {
        if (!ProxmoxSnapshotNames.IsValid(name))
        {
            return PanelActionResult.Refused(PanelRefusalReason.NameInvalid);
        }

        var server = await _inventory.FindOwnedAsync(service, ct);
        if (server is null)
        {
            return PanelActionResult.NotFound();
        }

        if (server.IsSuspended)
        {
            return PanelActionResult.Refused(PanelRefusalReason.AccessDenied);
        }

        var snapshots = await _api.ListSnapshotsAsync(server.Vm.Node, server.Vm.Vmid, ct);
        if (Holds(snapshots, name))
        {
            return PanelActionResult.AlreadyDone();
        }

        if (server.Config.IsLocked)
        {
            return PanelActionResult.Pending();
        }

        var task = await _api.CreateSnapshotAsync(server.Vm.Node, server.Vm.Vmid, name, ct);
        await _waiter.WaitForTaskAsync(task, ct);
        _logger.LogInformation(ProxmoxLogMessages.SnapshotCreated, server.Vm.Vmid, service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>Deletes a snapshot.</summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="snapshotId">The id of the snapshot, which is its name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c>, <c>AlreadyApplied</c> for a snapshot that is gone, <c>Pending</c> while the machine is locked
    /// by other work, or <c>NotFound</c> for a server that is not there.
    /// </returns>
    /// <exception cref="ProxmoxTaskFailedException">The delete task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The delete task was still running when the wait ran out.</exception>
    public async Task<PanelActionResult> DeleteAsync(PanelService service, string snapshotId, CancellationToken ct)
    {
        var server = await _inventory.FindOwnedAsync(service, ct);
        if (server is null)
        {
            return PanelActionResult.NotFound();
        }

        var snapshots = await _api.ListSnapshotsAsync(server.Vm.Node, server.Vm.Vmid, ct);
        if (!Holds(snapshots, snapshotId))
        {
            return PanelActionResult.AlreadyDone();
        }

        if (server.Config.IsLocked)
        {
            return PanelActionResult.Pending();
        }

        var task = await _api.DeleteSnapshotAsync(server.Vm.Node, server.Vm.Vmid, snapshotId, ct);
        await _waiter.WaitForTaskAsync(task, ct);
        _logger.LogInformation(ProxmoxLogMessages.SnapshotDeleted, server.Vm.Vmid, service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>Returns a server to a snapshot.</summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="snapshotId">The id of the snapshot, which is its name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c>, <c>Pending</c> while a restore runs or the machine is locked by other work, <c>NotFound</c>
    /// for a server or a snapshot that is not there, or <c>Refused</c>: <see cref="PanelRefusalReason.AccessDenied"/>
    /// for a suspended server and <see cref="PanelRefusalReason.Other"/> while a restore of another name runs.
    /// </returns>
    /// <exception cref="ProxmoxTaskFailedException">The rollback task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The rollback task was still running when the wait ran out.</exception>
    public async Task<PanelActionResult> RestoreAsync(PanelService service, string snapshotId, CancellationToken ct)
    {
        var server = await _inventory.FindOwnedAsync(service, ct);
        if (server is null)
        {
            return PanelActionResult.NotFound();
        }

        if (server.IsSuspended)
        {
            return PanelActionResult.Refused(PanelRefusalReason.AccessDenied);
        }

        var snapshots = await _api.ListSnapshotsAsync(server.Vm.Node, server.Vm.Vmid, ct);
        if (!Holds(snapshots, snapshotId))
        {
            return PanelActionResult.NotFound();
        }

        var result = await _restorer.RestoreAsync(
            server,
            snapshotId,
            () => _api.RollbackSnapshotAsync(server.Vm.Node, server.Vm.Vmid, snapshotId, ct),
            ct);
        if (result.Outcome == PanelOperationOutcome.Succeeded)
        {
            _logger.LogInformation(ProxmoxLogMessages.Restored, server.Vm.Vmid, service.ServiceId);
        }

        return result;
    }

    /// <summary>Tells whether a listing holds a snapshot.</summary>
    /// <param name="snapshots">The snapshots the platform listed.</param>
    /// <param name="name">The name of the snapshot.</param>
    /// <returns><see langword="true"/> when a snapshot has the name.</returns>
    private static bool Holds(IReadOnlyList<ProxmoxSnapshot> snapshots, string name)
    {
        return snapshots.Any(snapshot => string.Equals(snapshot.Name, name, StringComparison.Ordinal));
    }
}
