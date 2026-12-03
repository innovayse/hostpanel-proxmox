using System.Diagnostics.CodeAnalysis;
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
/// The operations that make, change and remove a server: create, rebuild, plan change, root password and terminate. A
/// server is a machine cloned from a template. The clone carries a description that names the service, so a repeated
/// create finds its own earlier machine by the name, and a machine another party holds under that name is refused.
/// Everything after the clone is written so that a second run of it ends in the same state, and the managed tag,
/// written last, says the create is complete: a create that stopped half way is carried on by its retry, and a finished
/// one is left alone. A rebuild is the same create after a delete, and its clone also carries the size it must get.
/// </summary>
internal sealed class ProxmoxLifecycle
{
    /// <summary>
    /// The user the root password is set for through the cloud-init drive. The contract of a virtual server is the
    /// password of the machine's administrator, and on the Linux cloud images a template is made from that is
    /// <c>root</c>; the guest image may keep the account disabled, which the README says.
    /// </summary>
    private const string RootUser = "root";

    /// <summary>The platform the machines are made on.</summary>
    private readonly IProxmoxApi _api;

    /// <summary>Waits for the tasks and locks of a clone and a delete.</summary>
    private readonly ProxmoxWaiter _waiter;

    /// <summary>Finds the machine of a service.</summary>
    private readonly ProxmoxInventory _inventory;

    /// <summary>Starts and stops the machines.</summary>
    private readonly ProxmoxPowerControl _power;

    /// <summary>Writes the managed tag.</summary>
    private readonly ProxmoxTagWriter _tags;

    /// <summary>What the plugin remembers about the machines: the restart that is due, the rebuild that runs.</summary>
    private readonly IProxmoxMarks _marks;

    /// <summary>The identity of this installation, which the description and the tag of a machine carry.</summary>
    private readonly string _installation;

    /// <summary>
    /// The text of the plans setting, read each time it is needed so a settings mistake only stops what needs a plan.
    /// </summary>
    private readonly string? _plansText;

    /// <summary>
    /// The placement settings as text, read when a clone is made, so a mistake in them only stops a create or a
    /// rebuild.
    /// </summary>
    private readonly ProxmoxPlacementSettings _placement;

    /// <summary>
    /// The network settings as text, read when a machine is made or rebuilt, so a mistake in them only stops that work
    /// and never a start, a stop or a read.
    /// </summary>
    private readonly ProxmoxNetworkSettings _network;

    /// <summary>Structured logger; it receives ids and never a name, a password or a platform sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the lifecycle.</summary>
    /// <param name="api">The platform the machines are made on.</param>
    /// <param name="waiter">Waits for the tasks and locks of a clone and a delete.</param>
    /// <param name="inventory">Finds the machine of a service.</param>
    /// <param name="power">Starts and stops the machines.</param>
    /// <param name="tags">Writes the managed tag.</param>
    /// <param name="marks">What the plugin remembers about the machines.</param>
    /// <param name="installation">The identity of this installation.</param>
    /// <param name="plansText">The text of the plans setting, or <see langword="null"/> when none is saved.</param>
    /// <param name="placement">The placement settings of a clone, as the operator saved them.</param>
    /// <param name="network">The network settings of the server, as the operator saved them.</param>
    /// <param name="logger">Structured logger.</param>
    public ProxmoxLifecycle(
        IProxmoxApi api,
        ProxmoxWaiter waiter,
        ProxmoxInventory inventory,
        ProxmoxPowerControl power,
        ProxmoxTagWriter tags,
        IProxmoxMarks marks,
        string installation,
        string? plansText,
        ProxmoxPlacementSettings placement,
        ProxmoxNetworkSettings network,
        ILogger logger)
    {
        _api = api;
        _waiter = waiter;
        _inventory = inventory;
        _power = power;
        _tags = tags;
        _marks = marks;
        _installation = installation;
        _plansText = plansText;
        _placement = placement;
        _network = network;
        _logger = logger;
    }

    /// <summary>Creates a server, or finds the one an earlier attempt created under the same name.</summary>
    /// <param name="context">The platform, the service, the plan, the image, the name and the root password.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The server, <c>AlreadyApplied</c> when it was there, or a refusal for a name, a plan, an image or a password the
    /// plugin or the platform's state rules out.
    /// </returns>
    /// <exception cref="ProxmoxSettingException">The plans setting is malformed.</exception>
    /// <exception cref="ProxmoxConfigUnreadableException">
    /// The machine's configuration names no readable boot disk.
    /// </exception>
    /// <exception cref="ProxmoxTaskFailedException">The clone or the start task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">
    /// A clone or a lock did not end in the time the plugin waits; the retry carries on.
    /// </exception>
    public async Task<ValueResult<VirtualServerInstance, PanelRefusalReason>> CreateAsync(
        VirtualServerCreateContext context,
        CancellationToken ct)
    {
        if (!ProxmoxNames.IsValid(context.Name))
        {
            return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(PanelRefusalReason.NameInvalid);
        }

        // A machine under the name is the earlier attempt of this create. It is looked for before the plan, the image
        // and the password are judged, so a retry is answered as one even when the settings have changed since.
        var machines = await _api.ListMachinesAsync(ct);
        var holders = machines
            .Where(
                machine => !machine.IsTemplate && string.Equals(machine.Name, context.Name, StringComparison.Ordinal))
            .ToList();
        if (holders.Count > 0)
        {
            return await ResumeAsync(holders, context, ct);
        }

        if (!TryAccept(context.Plan.Name, context.RootPassword, out var plan, out var reason))
        {
            return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(reason);
        }

        if (!ProxmoxVmIds.TryParse(context.ImageId, out var templateVmid))
        {
            return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(PanelRefusalReason.ImageUnknown);
        }

        var template = ProxmoxInventory.FindTemplate(machines, templateVmid);
        if (template is null)
        {
            return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(PanelRefusalReason.ImageUnknown);
        }

        // A product option is the caller's input, so a bad one is refused; a bad setting is the operator's mistake and
        // throws. Both are judged before the id is taken, so nothing changes first.
        if (!ProxmoxPlacementSettings.OptionsAreValid(context.ProductOptions))
        {
            return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(PanelRefusalReason.Other);
        }

        var placement = _placement.WithOptions(context.ProductOptions).Read();
        var provisioning = new ProxmoxProvisioning(plan.Sizing, plan.EffectiveLimits, _network.Read());
        var vmid = await _api.NextIdAsync(ct);
        var order = new ProxmoxCloneOrder(
            vmid,
            context.Name,
            ProxmoxMarkers.Description(_installation, context.Service.ServiceId),
            placement);
        var clone = await _api.CloneAsync(template.Node, template.Vmid, order, ct);
        await _waiter.WaitForTaskAsync(clone, ct);
        await FinishAsync(
            placement.NodeOf(template.Node),
            vmid,
            provisioning,
            context.RootPassword,
            context.SshPublicKey,
            ct);
        _logger.LogInformation(ProxmoxLogMessages.Created, vmid, context.Service.ServiceId);
        return ValueResult<VirtualServerInstance, PanelRefusalReason>.Done(Instance(vmid));
    }

    /// <summary>
    /// Reinstalls a server from a template. Proxmox VE cannot reinstall a machine in place, so the machine is deleted
    /// and cloned again under the same id, name and description, and given the size it had. The size and the name are
    /// written to the plugin store before the delete, so a retry always continues: a call that stops after the delete
    /// began is logged and ends as a <see cref="ProxmoxRebuildIncompleteException"/>, and its retry carries on the
    /// unfinished clone, or makes the clone when the machine is gone, from what the store recorded, without deleting
    /// anything twice. The record is cleared when the new machine is finished.
    /// </summary>
    /// <param name="context">The platform, the service, the image and the root password.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c> with no generated password, since the requested one is applied; <c>NotFound</c>; or a refusal.
    /// </returns>
    /// <exception cref="ProxmoxConfigUnreadableException">
    /// The machine's configuration names no boot disk, no processors or no memory, so its size cannot be kept.
    /// </exception>
    /// <exception cref="ProxmoxMachineStateException">
    /// The machine is neither running nor stopped; nothing has been deleted.
    /// </exception>
    /// <exception cref="ProxmoxTaskFailedException">
    /// The shutdown task ended without success; nothing has been deleted.
    /// </exception>
    /// <exception cref="ProxmoxTimeoutException">
    /// The shutdown did not end in the time the plugin waits; nothing has been deleted.
    /// </exception>
    /// <exception cref="ProxmoxRebuildIncompleteException">
    /// Whatever stopped the rebuild after the delete began: the delete, the clone, a lock or the end of the create. It
    /// is logged with the machine id and the service id.
    /// </exception>
    public async Task<ValueResult<VirtualServerRootPassword, PanelRefusalReason>> RebuildAsync(
        VirtualServerRebuildContext context,
        CancellationToken ct)
    {
        if (!ProxmoxVmIds.TryParse(context.ImageId, out var templateVmid))
        {
            return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Refused(PanelRefusalReason.ImageUnknown);
        }

        if (!ProxmoxRootPasswords.IsAcceptable(context.RootPassword))
        {
            return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Refused(
                PanelRefusalReason.PasswordRejected);
        }

        if (!ProxmoxVmIds.TryParse(context.Service.ProvisioningRef, out var vmid))
        {
            return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.NotFound();
        }

        var machines = await _api.ListMachinesAsync(ct);
        var server = await _inventory.FindOwnedAmongAsync(
            machines.Where(candidate => candidate.Vmid == vmid),
            context.Service.ServiceId,
            ct);
        var intent = await _marks.ReadRebuildAsync(vmid, ct);
        var template = ProxmoxInventory.FindTemplate(machines, templateVmid);
        if (server is null)
        {
            // The old machine is gone. Only a rebuild that deleted it leaves an intent, and that rebuild is carried on.
            return intent is null
                ? ValueResult<VirtualServerRootPassword, PanelRefusalReason>.NotFound()
                : await CarryOnDeletedAsync(template, vmid, intent, context, ct);
        }

        if (server.IsSuspended)
        {
            return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Refused(PanelRefusalReason.AccessDenied);
        }

        if (!server.IsReady && intent is not null)
        {
            // An earlier rebuild cloned this machine and stopped before it was complete: it is carried on and never
            // deleted again, since the size it must get is the one the intent records.
            var provisioning = ProvisioningFor(intent.Sizing);
            await GuardRebuildAsync(
                vmid,
                context.Service.ServiceId,
                () => FinishAsync(server.Vm.Node, vmid, provisioning, context.RootPassword, null, ct));
        }
        else if (template is null)
        {
            return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Refused(PanelRefusalReason.ImageUnknown);
        }
        else
        {
            await ReplaceAsync(server, template, context, ct);
        }

        return await RebuiltAsync(vmid, context.Service.ServiceId, ct);
    }

    /// <summary>
    /// Moves a server to another plan. A disk only grows, so a plan with a smaller disk changes the processors and the
    /// memory and leaves the disk, and a server whose disk is at least the plan's is on the plan once those two match.
    /// A running server is shut down and started again, because processors and memory are not changed while it runs; it
    /// carries the restart tag meanwhile, so a retry of a call that stopped half way starts it.
    /// </summary>
    /// <param name="context">The platform, the service and the plan.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c>, <c>AlreadyApplied</c> for a server already on the plan, <c>NotFound</c>, or a refusal for an
    /// unknown plan or a suspended server.
    /// </returns>
    /// <exception cref="ProxmoxSettingException">The plans setting is malformed.</exception>
    /// <exception cref="ProxmoxConfigUnreadableException">
    /// The machine's configuration names no boot disk, so its disk cannot be compared.
    /// </exception>
    /// <exception cref="ProxmoxMachineStateException">The machine is neither running nor stopped.</exception>
    /// <exception cref="ProxmoxTaskFailedException">The shutdown or the start task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">
    /// The shutdown or the start did not end in the time the plugin waits.
    /// </exception>
    public async Task<PanelActionResult> ChangePlanAsync(PanelChangePackageContext context, CancellationToken ct)
    {
        var plan = FindPlan(context.Package.Name);
        if (plan is null)
        {
            return PanelActionResult.Refused(PanelRefusalReason.PackageUnknown);
        }

        var server = await _inventory.FindOwnedAsync(context.Service, ct);
        if (server is null)
        {
            return PanelActionResult.NotFound();
        }

        if (server.IsSuspended)
        {
            return PanelActionResult.Refused(PanelRefusalReason.AccessDenied);
        }

        var boot = BootDiskOf(server.Config);
        var growDisk = boot.SizeBytes < plan.DiskBytes;
        var resizeMachine = server.Config.Cores != plan.Cores || server.Config.MemoryMiB != plan.MemoryMiB;
        var limitChange = LimitChange(server.Config, plan.EffectiveLimits, ProxmoxNetwork.None);
        if (!growDisk && !resizeMachine && limitChange.IsEmpty && !server.IsRestartPending)
        {
            return PanelActionResult.AlreadyDone();
        }

        if (growDisk)
        {
            await _api.ResizeDiskAsync(
                server.Vm.Node,
                server.Vm.Vmid,
                boot.Key,
                ProxmoxSizes.ToGiBCeiling(plan.DiskBytes),
                ct);
        }

        if (resizeMachine || !limitChange.IsEmpty)
        {
            var change = resizeMachine
                ? limitChange with { Cores = plan.Cores, MemoryMiB = plan.MemoryMiB }
                : limitChange;
            await ChangeWhileStoppedAsync(server, change, ct);
        }
        else if (server.IsRestartPending)
        {
            // The size is right already: an earlier call changed it and stopped before it started the machine again.
            await _power.StartAfterChangeAsync(server, ct);
        }

        _logger.LogInformation(ProxmoxLogMessages.PlanChanged, server.Vm.Vmid, context.Service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>
    /// Sets the root password through the cloud-init drive. The drive is read when the machine starts, so a running
    /// server is shut down and started again for the password to apply; it carries the restart tag meanwhile, so a
    /// retry of a call that stopped half way starts it.
    /// </summary>
    /// <param name="context">The platform, the service and the new password.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c> with no generated password, since the requested one is applied; <c>NotFound</c>; or a refusal.
    /// </returns>
    /// <exception cref="ProxmoxMachineStateException">The machine is neither running nor stopped.</exception>
    /// <exception cref="ProxmoxTaskFailedException">The shutdown or the start task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">
    /// The shutdown or the start did not end in the time the plugin waits.
    /// </exception>
    public async Task<ValueResult<VirtualServerRootPassword, PanelRefusalReason>> ResetRootPasswordAsync(
        PanelChangePasswordContext context,
        CancellationToken ct)
    {
        if (!ProxmoxRootPasswords.IsAcceptable(context.NewPassword))
        {
            return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Refused(
                PanelRefusalReason.PasswordRejected);
        }

        var server = await _inventory.FindOwnedAsync(context.Service, ct);
        if (server is null)
        {
            return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.NotFound();
        }

        if (server.IsSuspended)
        {
            return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Refused(PanelRefusalReason.AccessDenied);
        }

        var change = new ProxmoxConfigChange(CloudInitUser: RootUser, CloudInitPassword: context.NewPassword);
        await ChangeWhileStoppedAsync(server, change, ct);
        _logger.LogInformation(ProxmoxLogMessages.PasswordChanged, server.Vm.Vmid, context.Service.ServiceId);
        return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Done(new VirtualServerRootPassword(null));
    }

    /// <summary>
    /// Deletes a server and its disks. A server that is already gone is the wanted state and answers
    /// <c>AlreadyApplied</c>. What the plugin kept for the machine in its store is cleared, after a delete and when the
    /// machine was gone already, so the keys do not pile up. A server that is neither running nor stopped is refused,
    /// since it cannot be shut down for the delete; the host may ask again once it has settled.
    /// </summary>
    /// <param name="context">The platform, the service and the host's reason.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c> when the server was deleted now, <c>AlreadyApplied</c> when there was none, or <c>Refused</c>
    /// with <see cref="PanelRefusalReason.Other"/> for a server in a state other than running or stopped.
    /// </returns>
    /// <exception cref="ProxmoxTaskFailedException">The shutdown or the delete task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">
    /// The shutdown or the delete did not end in the time the plugin waits.
    /// </exception>
    public async Task<PanelActionResult> TerminateAsync(PanelTerminateContext context, CancellationToken ct)
    {
        var server = await _inventory.FindOwnedAsync(context.Service, ct);
        if (server is null)
        {
            // Gone already, or never the host's: whatever the plugin kept for the id is of no use any more.
            if (ProxmoxVmIds.TryParse(context.Service.ProvisioningRef, out var gone))
            {
                await _marks.ClearAllAsync(gone, ct);
            }

            return PanelActionResult.AlreadyDone();
        }

        if (server.Vm.Power == ProxmoxPower.Other)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        await _power.EnsureStoppedAsync(server.Vm, ct);
        await DeleteAsync(server.Vm, ct);
        await _marks.ClearAllAsync(server.Vm.Vmid, ct);
        _logger.LogInformation(ProxmoxLogMessages.Terminated, server.Vm.Vmid, context.Service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>
    /// Replaces a stopped machine by a new one from the template: stops the old one, which can still fail without
    /// losing anything, and then deletes it and clones the template under the same id, name and description. The
    /// description names the installation and the service. What the new machine gets (the size and the name of the old
    /// one) is recorded in the plugin store before the delete. Whatever stops the work after the delete began ends as a
    /// <see cref="ProxmoxRebuildIncompleteException"/>.
    /// </summary>
    /// <param name="server">The machine to replace, with its configuration.</param>
    /// <param name="template">The template to clone.</param>
    /// <param name="context">The rebuild.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the new machine is complete and tagged.</returns>
    /// <exception cref="ProxmoxConfigUnreadableException">
    /// The machine's configuration names no boot disk, no processors or no memory.
    /// </exception>
    /// <exception cref="ProxmoxMachineStateException">The machine is neither running nor stopped.</exception>
    /// <exception cref="ProxmoxTaskFailedException">The shutdown task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The shutdown task was still running when the wait ran out.</exception>
    /// <exception cref="ProxmoxRebuildIncompleteException">The work after the delete began stopped.</exception>
    private async Task ReplaceAsync(
        ProxmoxServer server,
        ProxmoxVm template,
        VirtualServerRebuildContext context,
        CancellationToken ct)
    {
        var intent = new ProxmoxRebuildIntent(SizingOf(server), server.Vm.Name);

        // Read before anything is deleted: a mistake in the settings must never stop a rebuild half way.
        var placement = _placement.Read();
        var provisioning = ProvisioningFor(intent.Sizing);
        await _power.EnsureStoppedAsync(server.Vm, ct);

        // Recorded before the delete, so a retry that finds the machine gone or half made always has what it needs.
        await _marks.RecordRebuildAsync(server.Vm.Vmid, intent, ct);
        await GuardRebuildAsync(
            server.Vm.Vmid,
            context.Service.ServiceId,
            async () =>
            {
                await DeleteAsync(server.Vm, ct);
                await CloneAndFinishAsync(template, server.Vm.Vmid, intent, provisioning, placement, context, ct);
            });
    }

    /// <summary>
    /// Carries on a rebuild that deleted the old machine and stopped before the clone existed: nothing is left on the
    /// platform, so the clone is made from what the intent recorded.
    /// </summary>
    /// <param name="template">The template to clone, or <see langword="null"/> when no template has the id.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="intent">What the earlier rebuild recorded.</param>
    /// <param name="context">The rebuild.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c> with no generated password, or a refusal for an image the cluster does not have, which leaves
    /// the intent for the next try.
    /// </returns>
    /// <exception cref="ProxmoxRebuildIncompleteException">The work stopped.</exception>
    private async Task<ValueResult<VirtualServerRootPassword, PanelRefusalReason>> CarryOnDeletedAsync(
        ProxmoxVm? template,
        int vmid,
        ProxmoxRebuildIntent intent,
        VirtualServerRebuildContext context,
        CancellationToken ct)
    {
        if (template is null)
        {
            return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Refused(PanelRefusalReason.ImageUnknown);
        }

        var placement = _placement.Read();
        var provisioning = ProvisioningFor(intent.Sizing);
        await GuardRebuildAsync(
            vmid,
            context.Service.ServiceId,
            () => CloneAndFinishAsync(template, vmid, intent, provisioning, placement, context, ct));
        return await RebuiltAsync(vmid, context.Service.ServiceId, ct);
    }

    /// <summary>
    /// Clones the template under the id and the name of the machine a rebuild deleted, and takes the clone to the end
    /// of a create with the size the intent recorded.
    /// </summary>
    /// <param name="template">The template to clone.</param>
    /// <param name="vmid">The id the new machine gets.</param>
    /// <param name="intent">The size and the name the new machine gets.</param>
    /// <param name="provisioning">What the new machine is finished with.</param>
    /// <param name="placement">Where the clone goes.</param>
    /// <param name="context">The rebuild.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the new machine is complete and tagged.</returns>
    /// <exception cref="ProxmoxConfigUnreadableException">The clone names no readable boot disk.</exception>
    /// <exception cref="ProxmoxTaskFailedException">The clone or the start task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">A clone or a lock was still there when the wait ran out.</exception>
    private async Task CloneAndFinishAsync(
        ProxmoxVm template,
        int vmid,
        ProxmoxRebuildIntent intent,
        ProxmoxProvisioning provisioning,
        ProxmoxPlacement placement,
        VirtualServerRebuildContext context,
        CancellationToken ct)
    {
        var description = ProxmoxMarkers.Description(_installation, context.Service.ServiceId);
        var order = new ProxmoxCloneOrder(vmid, intent.Name, description, placement);
        var clone = await _api.CloneAsync(template.Node, template.Vmid, order, ct);
        await _waiter.WaitForTaskAsync(clone, ct);
        await FinishAsync(
            placement.NodeOf(template.Node),
            vmid,
            provisioning,
            context.RootPassword,
            null,
            ct);
    }

    /// <summary>Ends a rebuild: the intent is no longer needed, so it is cleared, and the rebuild is logged.</summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><c>Succeeded</c> with no generated password, since the requested one is applied.</returns>
    private async Task<ValueResult<VirtualServerRootPassword, PanelRefusalReason>> RebuiltAsync(
        int vmid,
        int serviceId,
        CancellationToken ct)
    {
        await _marks.ClearRebuildAsync(vmid, ct);
        _logger.LogInformation(ProxmoxLogMessages.Rebuilt, vmid, serviceId);
        return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Done(new VirtualServerRootPassword(null));
    }

    /// <summary>
    /// Runs the part of a rebuild that follows the start of the delete. Whatever stops it is logged with the machine id
    /// and the service id and ends as a <see cref="ProxmoxRebuildIncompleteException"/>, because the old machine may be
    /// gone and a refusal or a plain exception would hide that.
    /// </summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <param name="work">The delete, the clone and the end of the create, or the end of the create alone.</param>
    /// <returns>A task that completes when the work has.</returns>
    /// <exception cref="ProxmoxRebuildIncompleteException">The work stopped.</exception>
    private async Task GuardRebuildAsync(int vmid, int serviceId, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (OperationCanceledException)
        {
            _logger.LogError(ProxmoxLogMessages.RebuildIncomplete, vmid, serviceId);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ProxmoxLogMessages.RebuildIncomplete, vmid, serviceId);
            throw new ProxmoxRebuildIncompleteException(vmid, serviceId, ex);
        }
    }

    /// <summary>Carries on a create whose earlier attempt left a machine under the name.</summary>
    /// <param name="holders">The machines that have the name; the one made for the service is not always first.</param>
    /// <param name="context">The create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>AlreadyApplied</c> with the machine's reference when one of the machines is the one made for this service,
    /// otherwise a refusal because another party holds the name.
    /// </returns>
    /// <exception cref="ProxmoxSettingException">The plans setting is malformed.</exception>
    /// <exception cref="ProxmoxConfigUnreadableException">
    /// The machine's configuration names no readable boot disk.
    /// </exception>
    /// <exception cref="ProxmoxTaskFailedException">The start task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">
    /// A lock or the start did not end in the time the plugin waits.
    /// </exception>
    private async Task<ValueResult<VirtualServerInstance, PanelRefusalReason>> ResumeAsync(
        IReadOnlyList<ProxmoxVm> holders,
        VirtualServerCreateContext context,
        CancellationToken ct)
    {
        var server = await _inventory.FindOwnedAmongAsync(holders, context.Service.ServiceId, ct);
        if (server is null)
        {
            return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(PanelRefusalReason.NameInvalid);
        }

        if (!server.IsReady)
        {
            if (!TryAccept(context.Plan.Name, context.RootPassword, out var plan, out var reason))
            {
                return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(reason);
            }

            var provisioning = new ProxmoxProvisioning(plan.Sizing, plan.EffectiveLimits, _network.Read());
            await FinishAsync(
                server.Vm.Node,
                server.Vm.Vmid,
                provisioning,
                context.RootPassword,
                context.SshPublicKey,
                ct);
        }

        return ValueResult<VirtualServerInstance, PanelRefusalReason>.AlreadyDone(Instance(server.Vm.Vmid));
    }

    /// <summary>
    /// Takes a cloned machine to the end of a create: waits until the clone's lock is gone, grows the boot disk to the
    /// plan's, sets processors, memory and the root credentials, starts the machine, and tags it as managed. Every step
    /// is safe to run again, and the tag is last, so a run that stopped half way is finished by the next one.
    /// </summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="provisioning">The size, the plan limits and the network the machine gets.</param>
    /// <param name="password">The root password. Secret.</param>
    /// <param name="sshPublicKey">The public key to authorize, or <see langword="null"/> for none.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the machine is complete and tagged.</returns>
    /// <exception cref="ProxmoxConfigUnreadableException">
    /// The machine's configuration names no readable boot disk.
    /// </exception>
    /// <exception cref="ProxmoxTaskFailedException">The start task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">
    /// A lock or the start did not end in the time the plugin waits.
    /// </exception>
    private async Task FinishAsync(
        string node,
        int vmid,
        ProxmoxProvisioning provisioning,
        string password,
        string? sshPublicKey,
        CancellationToken ct)
    {
        var sizing = provisioning.Sizing;
        var config = await _waiter.WaitForUnlockAsync(node, vmid, ct);
        var boot = BootDiskOf(config);
        if (boot.SizeBytes < sizing.DiskBytes)
        {
            await _api.ResizeDiskAsync(node, vmid, boot.Key, ProxmoxSizes.ToGiBCeiling(sizing.DiskBytes), ct);
        }

        var change = LimitChange(config, provisioning.Limits, provisioning.Network) with
        {
            Cores = sizing.Cores,
            MemoryMiB = sizing.MemoryMiB,
            CloudInitUser = RootUser,
            CloudInitPassword = password,
            SshPublicKey = sshPublicKey,
        };
        await _api.ChangeConfigAsync(node, vmid, change, ct);
        await _power.EnsureRunningAsync(node, vmid, ct);
        await _tags.AddAsync(node, vmid, config.Tags, ProxmoxMarkers.ManagedTag(_installation), ct);
    }

    /// <summary>
    /// Works out what a rebuilt machine is finished with: the size the old machine had, the limits of the plan that size
    /// is, and the network of the server. A size that fits no plan, or more than one, gets no limits, because the plugin
    /// never guesses which plan a machine is on.
    /// </summary>
    /// <param name="sizing">The size the machine had.</param>
    /// <returns>What the new machine is finished with.</returns>
    /// <exception cref="ProxmoxSettingException">The plans or the network setting is malformed.</exception>
    private ProxmoxProvisioning ProvisioningFor(ProxmoxSizing sizing)
    {
        var plan = ProxmoxPlanCatalogue.Parse(_plansText)
            .MatchPlan(sizing.Cores, sizing.MemoryMiB * ProxmoxSizes.BytesPerMiB, sizing.DiskBytes);
        return new ProxmoxProvisioning(sizing, plan?.EffectiveLimits ?? ProxmoxPlanLimits.None, _network.Read());
    }

    /// <summary>
    /// Works out the configuration change that brings a machine to the limits of a plan and to the network of its
    /// server: only what differs from the machine's configuration is in it, so a machine that is there already gets an
    /// empty change. A limit the plan does not name, and a network member the operator did not set, are not touched.
    /// A template without a network interface or a boot disk spec has nothing to set them on, and they are left out.
    /// </summary>
    /// <param name="config">The machine's configuration.</param>
    /// <param name="limits">The limits of the plan.</param>
    /// <param name="network">The network of the server; <see cref="ProxmoxNetwork.None"/> for none.</param>
    /// <returns>The change; empty when the machine has all of it.</returns>
    private static ProxmoxConfigChange LimitChange(
        ProxmoxVmConfig config,
        ProxmoxPlanLimits limits,
        ProxmoxNetwork network)
    {
        var net = config.Net0 is { } current ? ProxmoxNetworkInterface.With(current, network, limits.NetRateMBps) : null;
        var disk = config.BootDiskSpec is { } spec ? ProxmoxDiskLimits.With(spec, limits) : null;
        return new ProxmoxConfigChange(
            CpuLimit: limits.CpuLimit is { } cpuLimit && cpuLimit != config.CpuLimit ? cpuLimit : null,
            CpuUnits: limits.CpuUnits is { } cpuUnits && cpuUnits != config.CpuUnits ? cpuUnits : null,
            Net0: net is not null && !string.Equals(net, config.Net0, StringComparison.Ordinal) ? net : null,
            DiskKey: disk is not null && !string.Equals(disk, config.BootDiskSpec, StringComparison.Ordinal)
                ? config.BootDisk?.Key
                : null,
            DiskSpec: disk is not null && !string.Equals(disk, config.BootDiskSpec, StringComparison.Ordinal)
                ? disk
                : null,
            IpConfig: network.IpConfig,
            Nameserver: network.Nameserver,
            SearchDomain: network.SearchDomain);
    }

    /// <summary>
    /// Changes the configuration of a machine that has to be stopped for it, and starts it again when it ran. The
    /// restart tag brackets the stop, so a call that stops half way is finished by its retry.
    /// </summary>
    /// <param name="server">The machine and its configuration.</param>
    /// <param name="change">The change to make.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the change is made and the machine runs again if it did.</returns>
    /// <exception cref="ProxmoxMachineStateException">The machine is neither running nor stopped.</exception>
    /// <exception cref="ProxmoxTaskFailedException">The shutdown or the start task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">
    /// The shutdown or the start did not end in the time the plugin waits.
    /// </exception>
    private async Task ChangeWhileStoppedAsync(ProxmoxServer server, ProxmoxConfigChange change, CancellationToken ct)
    {
        var restart = await _power.StopForChangeAsync(server, ct);
        await _api.ChangeConfigAsync(server.Vm.Node, server.Vm.Vmid, change, ct);
        if (restart)
        {
            await _power.StartAfterChangeAsync(server, ct);
        }
    }

    /// <summary>Waits for the delete of a stopped machine, which the call starts.</summary>
    /// <param name="machine">The stopped machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the delete task ended with success.</returns>
    /// <exception cref="ProxmoxTaskFailedException">The delete task ended without success.</exception>
    /// <exception cref="ProxmoxTimeoutException">The delete task was still running when the wait ran out.</exception>
    private async Task DeleteAsync(ProxmoxVm machine, CancellationToken ct)
    {
        var deletion = await _api.DeleteAsync(machine.Node, machine.Vmid, ct);
        await _waiter.WaitForTaskAsync(deletion, ct);
    }

    /// <summary>Looks a plan up in the plans setting.</summary>
    /// <param name="name">The plan name a product selects.</param>
    /// <returns>The plan, or <see langword="null"/> when no plan has the name.</returns>
    /// <exception cref="ProxmoxSettingException">The plans setting is malformed.</exception>
    private ProxmoxPlan? FindPlan(string name)
    {
        return ProxmoxPlanCatalogue.Parse(_plansText).Find(name);
    }

    /// <summary>Judges the plan and the root password of a create, the two things the plugin decides itself.</summary>
    /// <param name="planName">The plan name the product selected.</param>
    /// <param name="password">The root password. Secret.</param>
    /// <param name="plan">The plan, when both are acceptable.</param>
    /// <param name="reason">Why the create is refused, when one of them is not acceptable.</param>
    /// <returns><see langword="true"/> when the plan exists and the password is acceptable.</returns>
    /// <exception cref="ProxmoxSettingException">The plans setting is malformed.</exception>
    private bool TryAccept(
        string planName,
        string password,
        [NotNullWhen(true)] out ProxmoxPlan? plan,
        out PanelRefusalReason reason)
    {
        plan = FindPlan(planName);
        reason = default;
        if (plan is null)
        {
            reason = PanelRefusalReason.PackageUnknown;
            return false;
        }

        if (!ProxmoxRootPasswords.IsAcceptable(password))
        {
            reason = PanelRefusalReason.PasswordRejected;
            return false;
        }

        return true;
    }

    /// <summary>Reads the boot disk of a configuration, which every operation that touches the disk needs.</summary>
    /// <param name="config">The configuration.</param>
    /// <returns>The boot disk.</returns>
    /// <exception cref="ProxmoxConfigUnreadableException">The configuration names no readable boot disk.</exception>
    private static ProxmoxDisk BootDiskOf(ProxmoxVmConfig config)
    {
        return config.BootDisk
            ?? throw new ProxmoxConfigUnreadableException(ProxmoxConfigUnreadableException.NoBootDisk);
    }

    /// <summary>Reads the size a machine has now, so a rebuild can give it back.</summary>
    /// <param name="server">The machine and its configuration.</param>
    /// <returns>The processors, the memory and the boot disk size.</returns>
    /// <exception cref="ProxmoxConfigUnreadableException">
    /// The configuration lacks the boot disk, the processors or the memory.
    /// </exception>
    private static ProxmoxSizing SizingOf(ProxmoxServer server)
    {
        var boot = BootDiskOf(server.Config);
        var cores = server.Config.Cores
            ?? throw new ProxmoxConfigUnreadableException(ProxmoxConfigUnreadableException.NoSize);
        var memory = server.Config.MemoryMiB
            ?? throw new ProxmoxConfigUnreadableException(ProxmoxConfigUnreadableException.NoSize);
        return new ProxmoxSizing(cores, memory, boot.SizeBytes);
    }

    /// <summary>
    /// Builds the answer for a machine: its id is the reference, and no address or password is known yet.
    /// </summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The instance.</returns>
    private static VirtualServerInstance Instance(int vmid)
    {
        return new VirtualServerInstance(ProxmoxVmIds.Format(vmid), null, null, null);
    }
}
