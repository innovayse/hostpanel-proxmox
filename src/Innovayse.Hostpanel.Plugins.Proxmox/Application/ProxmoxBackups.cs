using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// The backups of a server: list, start, delete and restore. Backups go to the storage the operator named in the
/// <c>backup_storage</c> setting; without it every backup operation is refused, because the plugin has no place to
/// read or write them. The id of a backup is its volume id on that storage, and the name the host chose is kept in the
/// notes of the backup, which is how a repeat of the same request finds the backup it made. A backup can run for
/// hours, so the plugin never waits for it: it answers <c>Pending</c> and keeps the task in its store.
/// </summary>
internal sealed class ProxmoxBackups
{
    /// <summary>The platform the backups are read and changed through.</summary>
    private readonly IProxmoxApi _api;

    /// <summary>Waits for the delete task of a backup.</summary>
    private readonly ProxmoxWaiter _waiter;

    /// <summary>Finds the machine of a service.</summary>
    private readonly ProxmoxInventory _inventory;

    /// <summary>What the plugin remembers about the machines: the task of a backup that has not ended.</summary>
    private readonly IProxmoxMarks _marks;

    /// <summary>Restores a machine from a backup.</summary>
    private readonly ProxmoxRestorer _restorer;

    /// <summary>The text of the backup storage setting, or <see langword="null"/> when none is saved.</summary>
    private readonly string? _storageText;

    /// <summary>Structured logger; it receives ids and never a name, a credential or a platform sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the backups.</summary>
    /// <param name="api">The platform the backups are read and changed through.</param>
    /// <param name="waiter">Waits for the delete task of a backup.</param>
    /// <param name="inventory">Finds the machine of a service.</param>
    /// <param name="marks">What the plugin remembers about the machines.</param>
    /// <param name="restorer">Restores a machine from a backup.</param>
    /// <param name="storageText">
    /// The text of the backup storage setting, or <see langword="null"/> when none is saved.
    /// </param>
    /// <param name="logger">Structured logger.</param>
    public ProxmoxBackups(
        IProxmoxApi api,
        ProxmoxWaiter waiter,
        ProxmoxInventory inventory,
        IProxmoxMarks marks,
        ProxmoxRestorer restorer,
        string? storageText,
        ILogger logger)
    {
        _api = api;
        _waiter = waiter;
        _inventory = inventory;
        _marks = marks;
        _restorer = restorer;
        _storageText = storageText;
        _logger = logger;
    }

    /// <summary>Lists the backups of a server on the backup storage.</summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c> with the backups, <c>NotFound</c>, or <c>Refused</c> with
    /// <see cref="PanelRefusalReason.Other"/> when no backup storage is set.
    /// </returns>
    /// <exception cref="ProxmoxSettingException">The backup storage setting is not a storage id.</exception>
    public async Task<ValueResult<IReadOnlyList<VirtualServerRestorePoint>, PanelRefusalReason>> ListAsync(
        PanelService service,
        CancellationToken ct)
    {
        var storage = ProxmoxPlacementSettings.ReadBackupStorage(_storageText);
        if (storage is null)
        {
            return ValueResult<IReadOnlyList<VirtualServerRestorePoint>, PanelRefusalReason>.Refused(
                PanelRefusalReason.Other);
        }

        var server = await _inventory.FindOwnedAsync(service, ct);
        if (server is null)
        {
            return ValueResult<IReadOnlyList<VirtualServerRestorePoint>, PanelRefusalReason>.NotFound();
        }

        var backups = await ListOwnAsync(server, storage, ct);
        var points = backups
            .Select(backup => new VirtualServerRestorePoint(
                backup.Volid,
                ProxmoxBackupNotes.NameOf(backup.Notes) ?? backup.Volid,
                backup.CreatedAt,
                backup.SizeBytes))
            .ToList();
        return ValueResult<IReadOnlyList<VirtualServerRestorePoint>, PanelRefusalReason>.Done(points);
    }

    /// <summary>Starts a backup of a server unless one with the name exists or is being made.</summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="name">The name of the backup, which is written into its notes.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Pending</c> once the backup runs, <c>AlreadyApplied</c> for a backup that exists, <c>NotFound</c>, or
    /// <c>Refused</c>: <see cref="PanelRefusalReason.NameInvalid"/> for a name the notes cannot hold and
    /// <see cref="PanelRefusalReason.Other"/> when no backup storage is set, when the backup this name started
    /// failed, or while a backup of another name runs.
    /// </returns>
    /// <exception cref="ProxmoxSettingException">The backup storage setting is not a storage id.</exception>
    public async Task<PanelActionResult> CreateAsync(PanelService service, string name, CancellationToken ct)
    {
        var storage = ProxmoxPlacementSettings.ReadBackupStorage(_storageText);
        if (storage is null)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        if (!ProxmoxBackupNotes.IsValid(name))
        {
            return PanelActionResult.Refused(PanelRefusalReason.NameInvalid);
        }

        var server = await _inventory.FindOwnedAsync(service, ct);
        if (server is null)
        {
            return PanelActionResult.NotFound();
        }

        var vmid = server.Vm.Vmid;

        // The task is read before the listing, so a backup that ends between the two reads is seen as listed and
        // never started a second time.
        var earlier = await _marks.ReadPendingAsync(vmid, ProxmoxPendingKind.Backup, ct);
        ProxmoxTaskState? state = earlier is null ? null : await _api.GetTaskStateAsync(earlier.Task, ct);
        var same = earlier is not null && string.Equals(earlier.Name, name, StringComparison.Ordinal);
        if (state == ProxmoxTaskState.Running)
        {
            return same ? PanelActionResult.Pending() : PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        if (earlier is not null)
        {
            await _marks.ClearPendingAsync(vmid, ProxmoxPendingKind.Backup, ct);
        }

        var settled = await _marks.ReadPendingAsync(vmid, ProxmoxPendingKind.BackupSettled, ct);
        var backups = await ListOwnAsync(server, storage, ct);
        if (backups.Any(backup => ProxmoxBackupNotes.NameOf(backup.Notes) == name))
        {
            await ClearSettledAsync(vmid, settled, ct);
            return PanelActionResult.AlreadyDone();
        }

        // A task that ended well made the backup: this name never starts another. The listing may lag behind the end
        // of the task, so the first repeat that does not find the backup answers pending once more, and every repeat
        // after takes the backup as made. The record stays until the listing holds the backup or another backup starts.
        if (settled is not null && string.Equals(settled.Name, name, StringComparison.Ordinal))
        {
            return PanelActionResult.AlreadyDone();
        }

        if (state == ProxmoxTaskState.Succeeded && same && earlier is not null)
        {
            await _marks.RecordPendingAsync(vmid, ProxmoxPendingKind.BackupSettled, earlier, ct);
            return PanelActionResult.Pending();
        }

        if (state == ProxmoxTaskState.Failed && same)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        // The lock is the platform's own word that something else works on the machine; the backup waits for it.
        if (server.Config.IsLocked)
        {
            return PanelActionResult.Pending();
        }

        await ClearSettledAsync(vmid, settled, ct);
        var task = await _api.StartBackupAsync(server.Vm.Node, vmid, storage, name, ct);
        await _marks.RecordPendingAsync(vmid, ProxmoxPendingKind.Backup, new ProxmoxPendingTask(name, task), ct);
        _logger.LogInformation(ProxmoxLogMessages.BackupStarted, vmid, service.ServiceId);
        return PanelActionResult.Pending();
    }

    /// <summary>Deletes a backup of a server; only a backup the listing of this server holds is deleted.</summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="backupId">The volume id of the backup.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c>, <c>AlreadyApplied</c> for a backup that is gone or is not one of this server, <c>NotFound</c>
    /// for a server that is not there, or <c>Refused</c> with <see cref="PanelRefusalReason.Other"/> when no backup
    /// storage is set.
    /// </returns>
    /// <exception cref="ProxmoxSettingException">The backup storage setting is not a storage id.</exception>
    /// <exception cref="ProxmoxTaskFailedException">The delete task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The delete task was still running when the wait ran out.</exception>
    public async Task<PanelActionResult> DeleteAsync(PanelService service, string backupId, CancellationToken ct)
    {
        var storage = ProxmoxPlacementSettings.ReadBackupStorage(_storageText);
        if (storage is null)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        var server = await _inventory.FindOwnedAsync(service, ct);
        if (server is null)
        {
            return PanelActionResult.NotFound();
        }

        var backups = await ListOwnAsync(server, storage, ct);
        if (!HoldsBackup(backups, backupId))
        {
            return PanelActionResult.AlreadyDone();
        }

        var task = await _api.DeleteBackupAsync(server.Vm.Node, storage, backupId, ct);
        if (task is not null)
        {
            await _waiter.WaitForTaskAsync(task, ct);
        }

        _logger.LogInformation(ProxmoxLogMessages.BackupDeleted, server.Vm.Vmid, service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>Returns a server to a backup.</summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="backupId">The volume id of the backup.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c>, <c>Pending</c> while a restore runs or the machine is locked by other work, <c>NotFound</c>
    /// for a server or a backup that is not there, or <c>Refused</c>: <see cref="PanelRefusalReason.AccessDenied"/>
    /// for a suspended server and <see cref="PanelRefusalReason.Other"/> when no backup storage is set or while a
    /// restore of another name runs.
    /// </returns>
    /// <exception cref="ProxmoxSettingException">The backup storage setting is not a storage id.</exception>
    /// <exception cref="ProxmoxTaskFailedException">The restore task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The restore task was still running when the wait ran out.</exception>
    public async Task<PanelActionResult> RestoreAsync(PanelService service, string backupId, CancellationToken ct)
    {
        var storage = ProxmoxPlacementSettings.ReadBackupStorage(_storageText);
        if (storage is null)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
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

        var backups = await ListOwnAsync(server, storage, ct);
        if (!HoldsBackup(backups, backupId))
        {
            return PanelActionResult.NotFound();
        }

        var result = await _restorer.RestoreAsync(
            server,
            backupId,
            () => _api.RestoreBackupAsync(server.Vm.Node, server.Vm.Vmid, backupId, ct),
            ct);
        if (result.Outcome == PanelOperationOutcome.Succeeded)
        {
            _logger.LogInformation(ProxmoxLogMessages.Restored, server.Vm.Vmid, service.ServiceId);
        }

        return result;
    }

    /// <summary>Tells whether a listing holds a backup.</summary>
    /// <param name="backups">The backups the platform listed for the machine.</param>
    /// <param name="volid">The volume id of the backup.</param>
    /// <returns><see langword="true"/> when a backup has the volume id.</returns>
    private static bool HoldsBackup(IReadOnlyList<ProxmoxBackup> backups, string volid)
    {
        return backups.Any(backup => string.Equals(backup.Volid, volid, StringComparison.Ordinal));
    }

    /// <summary>
    /// Lists the backups of a machine on the storage. The platform is asked for the machine's backups, and each entry
    /// is checked again against the machine by its own id, so a listing that ignores the filter never hands another
    /// machine's backup to a list, a delete or a restore.
    /// </summary>
    /// <param name="server">The machine.</param>
    /// <param name="storage">The id of the backup storage.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The backups that were taken of this machine.</returns>
    private async Task<IReadOnlyList<ProxmoxBackup>> ListOwnAsync(
        ProxmoxServer server,
        string storage,
        CancellationToken ct)
    {
        var listed = await _api.ListBackupsAsync(server.Vm.Node, storage, server.Vm.Vmid, ct);
        return listed.Where(backup => backup.IsOf(server.Vm.Vmid)).ToList();
    }

    /// <summary>Clears the record of a backup whose task ended, when there is one.</summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="settled">The record, or <see langword="null"/> when none was read.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when nothing is left of the record.</returns>
    private async Task ClearSettledAsync(int vmid, ProxmoxPendingTask? settled, CancellationToken ct)
    {
        if (settled is not null)
        {
            await _marks.ClearPendingAsync(vmid, ProxmoxPendingKind.BackupSettled, ct);
        }
    }
}
