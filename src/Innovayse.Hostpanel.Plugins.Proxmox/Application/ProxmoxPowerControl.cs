using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// The power operations of a server: start, stop, restart, suspend and unsuspend. Each looks at the machine first and
/// acts only when the wanted state is not there, so a repeat answers <see cref="PanelOperationOutcome.AlreadyApplied"/>
/// and changes nothing. Proxmox VE has no suspension of its own, so a suspended server is a stopped machine that
/// carries a tag, and a machine with the tag is never started for the client.
/// </summary>
internal sealed class ProxmoxPowerControl
{
    /// <summary>The platform the machines are driven through.</summary>
    private readonly IProxmoxApi _api;

    /// <summary>Waits for the tasks the power calls start.</summary>
    private readonly ProxmoxWaiter _waiter;

    /// <summary>Finds the machine of a service.</summary>
    private readonly ProxmoxInventory _inventory;

    /// <summary>Writes the suspension tag.</summary>
    private readonly ProxmoxTagWriter _tags;

    /// <summary>Structured logger; it receives ids and never a name, a credential or a platform sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the power control.</summary>
    /// <param name="api">The platform the machines are driven through.</param>
    /// <param name="waiter">Waits for the tasks the power calls start.</param>
    /// <param name="inventory">Finds the machine of a service.</param>
    /// <param name="tags">Writes the suspension tag.</param>
    /// <param name="logger">Structured logger.</param>
    public ProxmoxPowerControl(
        IProxmoxApi api,
        ProxmoxWaiter waiter,
        ProxmoxInventory inventory,
        ProxmoxTagWriter tags,
        ILogger logger)
    {
        _api = api;
        _waiter = waiter;
        _inventory = inventory;
        _tags = tags;
        _logger = logger;
    }

    /// <summary>Powers a server on, unless the host has it suspended.</summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c>, <c>AlreadyApplied</c> for a running server, <c>NotFound</c>, or <c>Refused</c> with
    /// <see cref="PanelRefusalReason.AccessDenied"/> for a suspended one and <see cref="PanelRefusalReason.Other"/> for
    /// one in a state other than running or stopped.
    /// </returns>
    /// <exception cref="ProxmoxTaskFailedException">The start task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The start task was still running when the wait ran out.</exception>
    public async Task<PanelActionResult> StartAsync(PanelService service, CancellationToken ct)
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

        if (server.Vm.Power == ProxmoxPower.Running)
        {
            return PanelActionResult.AlreadyDone();
        }

        if (server.Vm.Power == ProxmoxPower.Other)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        await StartMachineAsync(server.Vm.Node, server.Vm.Vmid, ct);
        _logger.LogInformation(ProxmoxLogMessages.Started, server.Vm.Vmid, service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>
    /// Powers a server off. A stop by the client is final: it also removes the restart tag, so a later plan change or
    /// password reset does not start a server the client stopped.
    /// </summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c>, <c>AlreadyApplied</c> for a stopped server, <c>NotFound</c>, or <c>Refused</c> with
    /// <see cref="PanelRefusalReason.Other"/> for one in a state other than running or stopped.
    /// </returns>
    /// <exception cref="ProxmoxTaskFailedException">The shutdown task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The shutdown task was still running when the wait ran out.</exception>
    public async Task<PanelActionResult> StopAsync(PanelService service, CancellationToken ct)
    {
        var server = await _inventory.FindOwnedAsync(service, ct);
        if (server is null)
        {
            return PanelActionResult.NotFound();
        }

        if (server.Vm.Power == ProxmoxPower.Stopped)
        {
            await _tags.RemoveAsync(server.Vm.Node, server.Vm.Vmid, server.Config.Tags, ProxmoxMarkers.RestartTag, ct);
            return PanelActionResult.AlreadyDone();
        }

        if (server.Vm.Power == ProxmoxPower.Other)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        await EnsureStoppedAsync(server.Vm, ct);
        await _tags.RemoveAsync(server.Vm.Node, server.Vm.Vmid, server.Config.Tags, ProxmoxMarkers.RestartTag, ct);
        _logger.LogInformation(ProxmoxLogMessages.Stopped, server.Vm.Vmid, service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>Restarts a running server. A repeat restarts it again, as the contract says.</summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c>, <c>NotFound</c>, or <c>Refused</c>: <see cref="PanelRefusalReason.AccessDenied"/> for a
    /// suspended server and <see cref="PanelRefusalReason.Other"/> for one that is not running.
    /// </returns>
    /// <exception cref="ProxmoxTaskFailedException">The restart task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The restart task was still running when the wait ran out.</exception>
    public async Task<PanelActionResult> RebootAsync(PanelService service, CancellationToken ct)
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

        if (server.Vm.Power != ProxmoxPower.Running)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        var task = await _api.RebootAsync(server.Vm.Node, server.Vm.Vmid, ct);
        await _waiter.WaitForTaskAsync(task, ct);
        _logger.LogInformation(ProxmoxLogMessages.Restarted, server.Vm.Vmid, service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>
    /// Suspends a server: the tag goes on first and the machine is powered off after, so a call that stops half way is
    /// finished by its retry, which sees a tagged machine that still runs and powers it off. A suspension is final too:
    /// the same write takes the restart tag off, so a later plan change or password reset does not start the server.
    /// </summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c>, <c>AlreadyApplied</c> for a server that is tagged and stopped, <c>NotFound</c>, or
    /// <c>Refused</c> with <see cref="PanelRefusalReason.Other"/> for one in a state other than running or stopped.
    /// </returns>
    /// <exception cref="ProxmoxTaskFailedException">The shutdown task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The shutdown task was still running when the wait ran out.</exception>
    public async Task<PanelActionResult> SuspendAsync(PanelService service, CancellationToken ct)
    {
        var server = await _inventory.FindOwnedAsync(service, ct);
        if (server is null)
        {
            return PanelActionResult.NotFound();
        }

        if (server.IsSuspended && server.Vm.Power == ProxmoxPower.Stopped)
        {
            await _tags.RemoveAsync(server.Vm.Node, server.Vm.Vmid, server.Config.Tags, ProxmoxMarkers.RestartTag, ct);
            return PanelActionResult.AlreadyDone();
        }

        if (server.Vm.Power == ProxmoxPower.Other)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        await _tags.ReplaceAsync(
            server.Vm.Node,
            server.Vm.Vmid,
            server.Config.Tags,
            ProxmoxMarkers.SuspendedTag,
            ProxmoxMarkers.RestartTag,
            ct);
        await EnsureStoppedAsync(server.Vm, ct);
        _logger.LogInformation(ProxmoxLogMessages.Suspended, server.Vm.Vmid, service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>Lifts a suspension. It does not power the server on; the host asks for that separately.</summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c>, <c>AlreadyApplied</c> for a server that is not suspended, or <c>NotFound</c>.
    /// </returns>
    public async Task<PanelActionResult> UnsuspendAsync(PanelService service, CancellationToken ct)
    {
        var server = await _inventory.FindOwnedAsync(service, ct);
        if (server is null)
        {
            return PanelActionResult.NotFound();
        }

        if (!server.IsSuspended)
        {
            return PanelActionResult.AlreadyDone();
        }

        await _tags.RemoveAsync(server.Vm.Node, server.Vm.Vmid, server.Config.Tags, ProxmoxMarkers.SuspendedTag, ct);
        _logger.LogInformation(ProxmoxLogMessages.Unsuspended, server.Vm.Vmid, service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>Shuts a machine down unless it is stopped already.</summary>
    /// <param name="machine">The machine, with the power state read when it was found.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the machine is stopped.</returns>
    /// <exception cref="ProxmoxMachineStateException">The machine is neither running nor stopped.</exception>
    /// <exception cref="ProxmoxTaskFailedException">The shutdown task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The shutdown task was still running when the wait ran out.</exception>
    public async Task EnsureStoppedAsync(ProxmoxVm machine, CancellationToken ct)
    {
        if (machine.Power == ProxmoxPower.Stopped)
        {
            return;
        }

        if (machine.Power == ProxmoxPower.Other)
        {
            throw new ProxmoxMachineStateException();
        }

        var task = await _api.ShutdownAsync(machine.Node, machine.Vmid, ct);
        await _waiter.WaitForTaskAsync(task, ct);
    }

    /// <summary>
    /// Starts a machine unless it runs already; the power state is read now, because a machine just cloned or just
    /// stopped is not the one a listing showed.
    /// </summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the machine runs.</returns>
    /// <exception cref="ProxmoxTaskFailedException">The start task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The start task was still running when the wait ran out.</exception>
    public async Task EnsureRunningAsync(string node, int vmid, CancellationToken ct)
    {
        var status = await _api.GetStatusAsync(node, vmid, ct);
        if (status.Power == ProxmoxPower.Running)
        {
            return;
        }

        await StartMachineAsync(node, vmid, ct);
    }

    /// <summary>
    /// Takes a machine down for a change that needs it stopped, and says whether it has to be started afterwards. A
    /// machine that runs gets the restart tag first and is shut down second, so a call that stops half way leaves the
    /// tag behind and the retry knows the machine ran: it finds the machine stopped, reads the tag and starts it.
    /// </summary>
    /// <param name="server">The machine and its configuration, read when it was found.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <see langword="true"/> when the machine ran, or an earlier call shut it down for the same reason and did not
    /// start it again, so <see cref="StartAfterChangeAsync"/> has to follow the change.
    /// </returns>
    /// <exception cref="ProxmoxMachineStateException">The machine is neither running nor stopped.</exception>
    /// <exception cref="ProxmoxTaskFailedException">The shutdown task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The shutdown task was still running when the wait ran out.</exception>
    public async Task<bool> StopForChangeAsync(ProxmoxServer server, CancellationToken ct)
    {
        if (server.Vm.Power == ProxmoxPower.Running)
        {
            await _tags.AddAsync(server.Vm.Node, server.Vm.Vmid, server.Config.Tags, ProxmoxMarkers.RestartTag, ct);
        }

        await EnsureStoppedAsync(server.Vm, ct);
        return server.Vm.Power == ProxmoxPower.Running || server.IsRestartPending;
    }

    /// <summary>
    /// Starts a machine that <see cref="StopForChangeAsync"/> took down, or that an earlier call left stopped, and then
    /// removes the restart tag. The tag goes last, so a start that fails is tried again by the next call.
    /// </summary>
    /// <param name="server">The machine and its configuration, read when it was found.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the machine runs and no longer carries the restart tag.</returns>
    /// <exception cref="ProxmoxTaskFailedException">The start task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The start task was still running when the wait ran out.</exception>
    public async Task StartAfterChangeAsync(ProxmoxServer server, CancellationToken ct)
    {
        await EnsureRunningAsync(server.Vm.Node, server.Vm.Vmid, ct);
        var tags = ProxmoxTags.Add(server.Config.Tags, ProxmoxMarkers.RestartTag);
        await _tags.RemoveAsync(server.Vm.Node, server.Vm.Vmid, tags, ProxmoxMarkers.RestartTag, ct);
    }

    /// <summary>Sends the start and waits for it.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the start task ended with success.</returns>
    /// <exception cref="ProxmoxTaskFailedException">The start task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The start task was still running when the wait ran out.</exception>
    private async Task StartMachineAsync(string node, int vmid, CancellationToken ct)
    {
        var task = await _api.StartAsync(node, vmid, ct);
        await _waiter.WaitForTaskAsync(task, ct);
    }
}
