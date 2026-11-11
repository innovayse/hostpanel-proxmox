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
/// one is left alone.
/// </summary>
internal sealed class ProxmoxLifecycle
{
    /// <summary>The user the root password is set for through the cloud-init drive.</summary>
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

    /// <summary>
    /// The text of the plans setting, read each time it is needed so a settings mistake only stops what needs a plan.
    /// </summary>
    private readonly string? _plansText;

    /// <summary>Structured logger; it receives ids and never a name, a password or a platform sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the lifecycle.</summary>
    /// <param name="api">The platform the machines are made on.</param>
    /// <param name="waiter">Waits for the tasks and locks of a clone and a delete.</param>
    /// <param name="inventory">Finds the machine of a service.</param>
    /// <param name="power">Starts and stops the machines.</param>
    /// <param name="tags">Writes the managed tag.</param>
    /// <param name="plansText">The text of the plans setting, or <see langword="null"/> when none is saved.</param>
    /// <param name="logger">Structured logger.</param>
    public ProxmoxLifecycle(
        IProxmoxApi api,
        ProxmoxWaiter waiter,
        ProxmoxInventory inventory,
        ProxmoxPowerControl power,
        ProxmoxTagWriter tags,
        string? plansText,
        ILogger logger)
    {
        _api = api;
        _waiter = waiter;
        _inventory = inventory;
        _power = power;
        _tags = tags;
        _plansText = plansText;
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
        var existing = machines.FirstOrDefault(
            machine => !machine.IsTemplate && string.Equals(machine.Name, context.Name, StringComparison.Ordinal));
        if (existing is not null)
        {
            return await ResumeAsync(existing, context, ct);
        }

        var plan = ProxmoxPlanCatalogue.Parse(_plansText).Find(context.Plan.Name);
        if (plan is null)
        {
            return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(PanelRefusalReason.PackageUnknown);
        }

        if (!ProxmoxVmIds.TryParse(context.ImageId, out var templateVmid))
        {
            return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(PanelRefusalReason.ImageUnknown);
        }

        if (!ProxmoxRootPasswords.IsAcceptable(context.RootPassword))
        {
            return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(PanelRefusalReason.PasswordRejected);
        }

        var template = ProxmoxInventory.FindTemplate(machines, templateVmid);
        if (template is null)
        {
            return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(PanelRefusalReason.ImageUnknown);
        }

        var vmid = await _api.NextIdAsync(ct);
        var order = new ProxmoxCloneOrder(vmid, context.Name, ProxmoxMarkers.Description(context.Service.ServiceId));
        var clone = await _api.CloneAsync(template.Node, template.Vmid, order, ct);
        await _waiter.WaitForTaskAsync(clone, ct);
        await FinishAsync(template.Node, vmid, plan.Sizing, context.RootPassword, context.SshPublicKey, ct);
        _logger.LogInformation(
            ProxmoxLogMessages.Created,
            vmid,
            context.Service.ServiceId);
        return ValueResult<VirtualServerInstance, PanelRefusalReason>.Done(Instance(vmid));
    }

    /// <summary>
    /// Reinstalls a server from a template. Proxmox VE cannot reinstall a machine in place, so the machine is deleted
    /// and cloned again under the same id, name and description, and given the size it had. A call that stops between
    /// the delete and the clone leaves no machine behind for the reference, and its retry answers <c>NotFound</c>.
    /// </summary>
    /// <param name="context">The platform, the service, the image and the root password.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c> with no generated password, since the requested one is applied; <c>NotFound</c>; or a refusal.
    /// </returns>
    /// <exception cref="ProxmoxConfigUnreadableException">
    /// The machine's configuration names no boot disk, no processors or no memory, so its size cannot be kept.
    /// </exception>
    /// <exception cref="ProxmoxTimeoutException">
    /// A delete, a clone or a lock did not end in the time the plugin waits.
    /// </exception>
    /// <exception cref="ProxmoxRebuildIncompleteException">
    /// The clone or the end of the create failed after the old machine was deleted; it is logged with the machine id
    /// and the service id, and a retry answers <c>NotFound</c>.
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

        var server = await _inventory.FindOwnedAsync(context.Service, ct);
        if (server is null)
        {
            return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.NotFound();
        }

        if (server.IsSuspended)
        {
            return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Refused(PanelRefusalReason.AccessDenied);
        }

        var template = ProxmoxInventory.FindTemplate(await _api.ListMachinesAsync(ct), templateVmid);
        if (template is null)
        {
            return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Refused(PanelRefusalReason.ImageUnknown);
        }

        var sizing = SizingOf(server);
        await DeleteAsync(server.Vm, ct);
        await RecreateAfterDeleteAsync(server.Vm, template, sizing, context, ct);
        _logger.LogInformation(
            ProxmoxLogMessages.Rebuilt,
            server.Vm.Vmid,
            context.Service.ServiceId);
        return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Done(new VirtualServerRootPassword(null));
    }

    /// <summary>
    /// Moves a server to another plan. A disk only grows, so a plan with a smaller disk changes the processors and the
    /// memory and leaves the disk, and a server whose disk is at least the plan's is on the plan once those two match.
    /// A running server is shut down and started again, because processors and memory are not changed while it runs.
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
    public async Task<PanelActionResult> ChangePlanAsync(PanelChangePackageContext context, CancellationToken ct)
    {
        var plan = ProxmoxPlanCatalogue.Parse(_plansText).Find(context.Package.Name);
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
        if (!growDisk && !resizeMachine)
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

        if (resizeMachine)
        {
            await ResizeMachineAsync(server, plan.Sizing, ct);
        }

        _logger.LogInformation(
            ProxmoxLogMessages.PlanChanged,
            server.Vm.Vmid,
            context.Service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>
    /// Sets the root password through the cloud-init drive. The drive is read when the machine starts, so a running
    /// server is shut down and started again for the password to apply.
    /// </summary>
    /// <param name="context">The platform, the service and the new password.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c> with no generated password, since the requested one is applied; <c>NotFound</c>; or a refusal.
    /// </returns>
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

        await _api.ChangeConfigAsync(
            server.Vm.Node,
            server.Vm.Vmid,
            new ProxmoxConfigChange(CloudInitUser: RootUser, CloudInitPassword: context.NewPassword),
            ct);
        if (server.Vm.Power == ProxmoxPower.Running)
        {
            await _power.EnsureStoppedAsync(server.Vm, ct);
            await _power.EnsureRunningAsync(server.Vm.Node, server.Vm.Vmid, ct);
        }

        _logger.LogInformation(
            ProxmoxLogMessages.PasswordChanged,
            server.Vm.Vmid,
            context.Service.ServiceId);
        return ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Done(new VirtualServerRootPassword(null));
    }

    /// <summary>
    /// Deletes a server and its disks. A server that is already gone is the wanted state and
    /// answers <c>AlreadyApplied</c>.
    /// </summary>
    /// <param name="context">The platform, the service and the host's reason.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><c>Succeeded</c> when the server was deleted now, <c>AlreadyApplied</c> when there was none.</returns>
    /// <exception cref="ProxmoxTimeoutException">
    /// The shutdown or the delete did not end in the time the plugin waits.
    /// </exception>
    public async Task<PanelActionResult> TerminateAsync(PanelTerminateContext context, CancellationToken ct)
    {
        var server = await _inventory.FindOwnedAsync(context.Service, ct);
        if (server is null)
        {
            return PanelActionResult.AlreadyDone();
        }

        await DeleteAsync(server.Vm, ct);
        _logger.LogInformation(
            ProxmoxLogMessages.Terminated,
            server.Vm.Vmid,
            context.Service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>
    /// Makes the machine again after its delete: clones the template under the same id, name and description, and takes
    /// the clone to the end of a create. Whatever stops it from here on is logged with the machine id and the service
    /// id and ends as a <see cref="ProxmoxRebuildIncompleteException"/>, because the old machine is gone and a refusal
    /// or a plain retry would hide that.
    /// </summary>
    /// <param name="old">The machine that was deleted.</param>
    /// <param name="template">The template to clone.</param>
    /// <param name="sizing">The size the old machine had.</param>
    /// <param name="context">The rebuild.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the new machine is complete and tagged.</returns>
    /// <exception cref="ProxmoxRebuildIncompleteException">The clone or the end of the create failed.</exception>
    private async Task RecreateAfterDeleteAsync(
        ProxmoxVm old,
        ProxmoxVm template,
        ProxmoxSizing sizing,
        VirtualServerRebuildContext context,
        CancellationToken ct)
    {
        try
        {
            var description = ProxmoxMarkers.Description(context.Service.ServiceId);
            var order = new ProxmoxCloneOrder(old.Vmid, old.Name, description);
            var clone = await _api.CloneAsync(template.Node, template.Vmid, order, ct);
            await _waiter.WaitForTaskAsync(clone, ct);
            await FinishAsync(template.Node, old.Vmid, sizing, context.RootPassword, null, ct);
        }
        catch (OperationCanceledException)
        {
            LogIncomplete(old.Vmid, context.Service.ServiceId);
            throw;
        }
        catch (Exception ex)
        {
            LogIncomplete(old.Vmid, context.Service.ServiceId);
            throw new ProxmoxRebuildIncompleteException(old.Vmid, context.Service.ServiceId, ex);
        }
    }

    /// <summary>Logs that a rebuild stopped after the delete.</summary>
    /// <param name="vmid">The id of the machine that was deleted.</param>
    /// <param name="serviceId">The host's id of the service.</param>
    private void LogIncomplete(int vmid, int serviceId)
    {
        _logger.LogError(
            ProxmoxLogMessages.RebuildIncomplete,
            vmid,
            serviceId);
    }

    /// <summary>Carries on a create whose earlier attempt left a machine under the name.</summary>
    /// <param name="existing">The machine that has the name.</param>
    /// <param name="plan">The plan the create asks for.</param>
    /// <param name="context">The create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>AlreadyApplied</c> with the machine's reference when the machine is the one made for this service, otherwise
    /// a refusal because another party holds the name.
    /// </returns>
    private async Task<ValueResult<VirtualServerInstance, PanelRefusalReason>> ResumeAsync(
        ProxmoxVm existing,
        VirtualServerCreateContext context,
        CancellationToken ct)
    {
        var server = await _inventory.LoadAsync(existing, ct);
        if (!ProxmoxMarkers.IsOwnedBy(server.Config.Description, context.Service.ServiceId))
        {
            return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(PanelRefusalReason.NameInvalid);
        }

        if (!server.IsReady)
        {
            var plan = ProxmoxPlanCatalogue.Parse(_plansText).Find(context.Plan.Name);
            if (plan is null)
            {
                return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(
                    PanelRefusalReason.PackageUnknown);
            }

            if (!ProxmoxRootPasswords.IsAcceptable(context.RootPassword))
            {
                return ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused(
                    PanelRefusalReason.PasswordRejected);
            }

            await FinishAsync(
                existing.Node,
                existing.Vmid,
                plan.Sizing,
                context.RootPassword,
                context.SshPublicKey,
                ct);
        }

        return ValueResult<VirtualServerInstance, PanelRefusalReason>.AlreadyDone(Instance(existing.Vmid));
    }

    /// <summary>
    /// Takes a cloned machine to the end of a create: waits until the clone's lock is gone, grows the boot disk to the
    /// plan's, sets processors, memory and the root credentials, starts the machine, and tags it as managed. Every step
    /// is safe to run again, and the tag is last, so a run that stopped half way is finished by the next one.
    /// </summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="sizing">The size the machine gets.</param>
    /// <param name="password">The root password. Secret.</param>
    /// <param name="sshPublicKey">The public key to authorize, or <see langword="null"/> for none.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the machine is complete and tagged.</returns>
    /// <exception cref="ProxmoxConfigUnreadableException">
    /// The machine's configuration names no readable boot disk.
    /// </exception>
    private async Task FinishAsync(
        string node,
        int vmid,
        ProxmoxSizing sizing,
        string password,
        string? sshPublicKey,
        CancellationToken ct)
    {
        var config = await _waiter.WaitForUnlockAsync(node, vmid, ct);
        var boot = BootDiskOf(config);
        if (boot.SizeBytes < sizing.DiskBytes)
        {
            await _api.ResizeDiskAsync(node, vmid, boot.Key, ProxmoxSizes.ToGiBCeiling(sizing.DiskBytes), ct);
        }

        await _api.ChangeConfigAsync(
            node,
            vmid,
            new ProxmoxConfigChange(
                Cores: sizing.Cores,
                MemoryMiB: sizing.MemoryMiB,
                CloudInitUser: RootUser,
                CloudInitPassword: password,
                SshPublicKey: sshPublicKey),
            ct);
        await _power.EnsureRunningAsync(node, vmid, ct);
        await _tags.AddAsync(node, vmid, config.Tags, ProxmoxMarkers.ManagedTag, ct);
    }

    /// <summary>
    /// Sets processors and memory on a machine, shutting it down first and starting it again when it ran.
    /// </summary>
    /// <param name="server">The machine and its configuration.</param>
    /// <param name="sizing">The size to set.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the size is set and the machine runs again if it did.</returns>
    private async Task ResizeMachineAsync(ProxmoxServer server, ProxmoxSizing sizing, CancellationToken ct)
    {
        var wasRunning = server.Vm.Power == ProxmoxPower.Running;
        if (wasRunning)
        {
            await _power.EnsureStoppedAsync(server.Vm, ct);
        }

        await _api.ChangeConfigAsync(
            server.Vm.Node,
            server.Vm.Vmid,
            new ProxmoxConfigChange(Cores: sizing.Cores, MemoryMiB: sizing.MemoryMiB),
            ct);
        if (wasRunning)
        {
            await _power.EnsureRunningAsync(server.Vm.Node, server.Vm.Vmid, ct);
        }
    }

    /// <summary>Stops a machine, deletes it and waits for the delete.</summary>
    /// <param name="machine">The machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the delete task ended with success.</returns>
    private async Task DeleteAsync(ProxmoxVm machine, CancellationToken ct)
    {
        await _power.EnsureStoppedAsync(machine, ct);
        var deletion = await _api.DeleteAsync(machine.Node, machine.Vmid, ct);
        await _waiter.WaitForTaskAsync(deletion, ct);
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
