using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// Returns a machine to a snapshot or a backup. A restore replaces the disks of the machine, so a repeat of a call that
/// was cut short must not start a second one while the first still runs: the task of the restore is kept in the plugin
/// store from the moment the platform accepted it, and a repeat asks the platform where that task is. The machine is
/// shut down first and started again after when it ran, with the same restart mark as a plan change. A snapshot and a
/// backup share this one flow and differ only in the call that starts the task. The intent to restore is written
/// before the platform is asked, so an answer that is lost never leads to a second restore: the repeat finds the
/// intent without a task and refuses once instead of restoring again.
/// </summary>
internal sealed class ProxmoxRestorer
{
    /// <summary>The platform the task is read from.</summary>
    private readonly IProxmoxApi _api;

    /// <summary>What the plugin remembers about the machines: the task of a restore that has not ended.</summary>
    private readonly IProxmoxMarks _marks;

    /// <summary>Waits for the restore task.</summary>
    private readonly ProxmoxWaiter _waiter;

    /// <summary>Shuts the machine down before the restore and starts it after.</summary>
    private readonly ProxmoxPowerControl _power;

    /// <summary>Initializes the restorer.</summary>
    /// <param name="api">The platform the task is read from.</param>
    /// <param name="marks">What the plugin remembers about the machines.</param>
    /// <param name="waiter">Waits for the restore task.</param>
    /// <param name="power">Shuts the machine down before the restore and starts it after.</param>
    public ProxmoxRestorer(IProxmoxApi api, IProxmoxMarks marks, ProxmoxWaiter waiter, ProxmoxPowerControl power)
    {
        _api = api;
        _marks = marks;
        _waiter = waiter;
        _power = power;
    }

    /// <summary>Restores a machine, or finds out how the restore an earlier call started is going.</summary>
    /// <param name="server">The machine and its configuration, read when it was found.</param>
    /// <param name="name">
    /// The id of the snapshot or backup the host asked for; a repeat of the request carries the same one.
    /// </param>
    /// <param name="start">Starts the restore task on the platform.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c> when the restore ended, <c>Pending</c> while a restore runs or the machine is locked by other
    /// work, or <c>Refused</c> with <see cref="PanelRefusalReason.Other"/> while a restore of another name runs.
    /// </returns>
    /// <exception cref="ProxmoxTaskFailedException">The restore task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The restore task was still running when the wait ran out.</exception>
    public async Task<PanelActionResult> RestoreAsync(
        ProxmoxServer server,
        string name,
        Func<Task<ProxmoxTask>> start,
        CancellationToken ct)
    {
        var vmid = server.Vm.Vmid;
        var earlier = await _marks.ReadPendingAsync(vmid, ProxmoxPendingKind.Restore, ct);
        if (earlier is not null)
        {
            var state = await _api.GetTaskStateAsync(earlier.Task, ct);
            var same = string.Equals(earlier.Name, name, StringComparison.Ordinal);
            if (state == ProxmoxTaskState.Running)
            {
                return same ? PanelActionResult.Pending() : PanelActionResult.Refused(PanelRefusalReason.Other);
            }

            await _marks.ClearPendingAsync(vmid, ProxmoxPendingKind.Restore, ct);
            await _marks.ClearRestoreIntentAsync(vmid, ct);
            if (state == ProxmoxTaskState.Succeeded && same)
            {
                // An earlier call ran out of time while the restore ran; the restore has ended since, so only the
                // start of a machine that call shut down is left.
                if (server.IsRestartPending)
                {
                    await _power.StartAfterChangeAsync(server, ct);
                }

                return PanelActionResult.Done();
            }
        }

        // Another operation (a snapshot, a backup, a clone) holds the machine: the restore waits for it.
        if (server.Config.IsLocked)
        {
            return PanelActionResult.Pending();
        }

        var intent = await _marks.ReadRestoreIntentAsync(vmid, ct);
        if (intent is not null)
        {
            // An earlier call wrote down that it was about to ask for a restore and never recorded the task, so its
            // answer was lost and the restore may have run and ended with the lock. Asking again for the same restore
            // could undo the work done since, so it is refused: a new request after a look at the machine decides.
            await _marks.ClearRestoreIntentAsync(vmid, ct);
            if (string.Equals(intent, name, StringComparison.Ordinal))
            {
                if (server.IsRestartPending)
                {
                    await _power.StartAfterChangeAsync(server, ct);
                }

                return PanelActionResult.Refused(PanelRefusalReason.Other);
            }
        }

        var restart = await _power.StopForChangeAsync(server, ct);
        var task = await StartAsync(vmid, name, start, ct);
        await _marks.RecordPendingAsync(vmid, ProxmoxPendingKind.Restore, new ProxmoxPendingTask(name, task), ct);
        await _marks.ClearRestoreIntentAsync(vmid, ct);
        await _waiter.WaitForTaskAsync(task, ct);
        await _marks.ClearPendingAsync(vmid, ProxmoxPendingKind.Restore, ct);
        if (restart)
        {
            await _power.StartAfterChangeAsync(server, ct);
        }

        return PanelActionResult.Done();
    }

    /// <summary>
    /// Writes down that a restore is about to be asked of the platform, then asks. The intent is written first, so an
    /// answer that is lost leaves a trace; a token the platform does not accept proves that nothing started, and the
    /// intent is taken back.
    /// </summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="name">The id of the snapshot or backup the restore uses.</param>
    /// <param name="start">Starts the restore task on the platform.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The restore task.</returns>
    /// <exception cref="ProxmoxAccessDeniedException">The platform did not accept the token.</exception>
    private async Task<ProxmoxTask> StartAsync(
        int vmid,
        string name,
        Func<Task<ProxmoxTask>> start,
        CancellationToken ct)
    {
        await _marks.RecordRestoreIntentAsync(vmid, name, ct);
        try
        {
            return await start();
        }
        catch (ProxmoxAccessDeniedException)
        {
            await _marks.ClearRestoreIntentAsync(vmid, ct);
            throw;
        }
    }
}
