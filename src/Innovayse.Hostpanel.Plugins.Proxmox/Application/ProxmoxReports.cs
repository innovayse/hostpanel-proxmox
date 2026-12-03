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
/// The read only operations: the image list, the server listing, the usage figures and the connection test. None of
/// them changes the platform.
/// </summary>
internal sealed class ProxmoxReports
{
    /// <summary>How many servers one page of the listing holds.</summary>
    public const int ServersPerPage = 50;

    /// <summary>The factor that turns the platform's processor fraction into a percentage.</summary>
    private const double PercentFactor = 100;

    /// <summary>The message for a power state the plugin has no word for.</summary>
    private const string UnknownPowerMessage = "The power state is not one the plugin knows.";

    /// <summary>The lowest percentage.</summary>
    private const double MinPercent = 0;

    /// <summary>The highest percentage.</summary>
    private const double MaxPercent = 100;

    /// <summary>The platform the figures are read from.</summary>
    private readonly IProxmoxApi _api;

    /// <summary>Finds the machine of a service.</summary>
    private readonly ProxmoxInventory _inventory;

    /// <summary>What the plugin remembers about the machines; it says which listed server is suspended.</summary>
    private readonly IProxmoxMarks _marks;

    /// <summary>The identity of this installation, which the tag of a machine it made carries.</summary>
    private readonly string _installation;

    /// <summary>The text of the plans setting, used to name the plan a listed server is on.</summary>
    private readonly string? _plansText;

    /// <summary>The clock the usage figures are stamped with.</summary>
    private readonly TimeProvider _time;

    /// <summary>Structured logger; it receives ids and exception types and never a platform sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the reports.</summary>
    /// <param name="api">The platform the figures are read from.</param>
    /// <param name="inventory">Finds the machine of a service.</param>
    /// <param name="marks">What the plugin remembers about the machines.</param>
    /// <param name="installation">The identity of this installation.</param>
    /// <param name="plansText">The text of the plans setting, or <see langword="null"/> when none is saved.</param>
    /// <param name="time">The clock the usage figures are stamped with.</param>
    /// <param name="logger">Structured logger.</param>
    public ProxmoxReports(
        IProxmoxApi api,
        ProxmoxInventory inventory,
        IProxmoxMarks marks,
        string installation,
        string? plansText,
        TimeProvider time,
        ILogger logger)
    {
        _api = api;
        _inventory = inventory;
        _marks = marks;
        _installation = installation;
        _plansText = plansText;
        _time = time;
        _logger = logger;
    }

    /// <summary>Lists the templates a server can be created or rebuilt from.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Every template once, in id order; an empty list when the cluster has none.</returns>
    public async Task<ValueResult<IReadOnlyList<VirtualServerImage>, PanelRefusalReason>> ListImagesAsync(
        CancellationToken ct)
    {
        var machines = await _api.ListMachinesAsync(ct);
        var images = machines
            .Where(machine => machine.IsTemplate)
            .OrderBy(machine => machine.Vmid)
            .Select(machine => new VirtualServerImage(ProxmoxVmIds.Format(machine.Vmid), DisplayName(machine)))
            .ToList();
        return ValueResult<IReadOnlyList<VirtualServerImage>, PanelRefusalReason>.Done(images);
    }

    /// <summary>
    /// Lists one page of the machines the cluster holds, so the host can reconcile its services against them.
    /// </summary>
    /// <param name="cursor">
    /// The id of the last machine of the previous page, or <see langword="null"/> for the first page.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A page in id order, or a refusal for a cursor that is not an id.</returns>
    /// <exception cref="ProxmoxSettingException">The plans setting is malformed.</exception>
    public async Task<PanelAccountListResult> ListServersAsync(string? cursor, CancellationToken ct)
    {
        var after = 0;
        if (cursor is not null && !ProxmoxVmIds.TryParse(cursor, out after))
        {
            return PanelAccountListResult.Refused(PanelRefusalReason.Other);
        }

        var catalogue = ProxmoxPlanCatalogue.Parse(_plansText);
        var machines = await _api.ListMachinesAsync(ct);
        var window = machines
            .Where(machine => ProxmoxMarkers.IsManaged(machine.Tags, _installation) && machine.Vmid > after)
            .OrderBy(machine => machine.Vmid)
            .Take(ServersPerPage + 1)
            .ToList();
        var accounts = new List<PanelAccount>();
        foreach (var machine in window.Take(ServersPerPage))
        {
            var suspended = await _marks.IsSetAsync(machine.Vmid, ProxmoxMark.Suspended, ct);
            accounts.Add(new PanelAccount(
                ProxmoxVmIds.Format(machine.Vmid),
                machine.Name,
                suspended ? PanelAccountStatus.Suspended : PanelAccountStatus.Active,
                catalogue.Match(machine.Cores, machine.MemoryBytes, machine.DiskBytes),
                null));
        }

        var next = window.Count > ServersPerPage ? ProxmoxVmIds.Format(window[ServersPerPage - 1].Vmid) : null;
        return PanelAccountListResult.Page(accounts, next);
    }

    /// <summary>
    /// Reads the power state and the figures of a server. Traffic is not reported: the platform keeps a counter since
    /// the start, not one per accounting period.
    /// </summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The figures, or <c>NotFound</c>.</returns>
    /// <exception cref="InvalidOperationException">
    /// The platform reports a power state the plugin does not know.
    /// </exception>
    public async Task<ValueResult<VirtualServerUsage, PanelRefusalReason>> GetUsageAsync(
        PanelService service,
        CancellationToken ct)
    {
        var server = await _inventory.FindOwnedAsync(service, ct);
        if (server is null)
        {
            return ValueResult<VirtualServerUsage, PanelRefusalReason>.NotFound();
        }

        var status = await _api.GetStatusAsync(server.Vm.Node, server.Vm.Vmid, ct);
        var traffic = ProxmoxTraffic.TotalBytes(await _api.GetTrafficAsync(server.Vm.Node, server.Vm.Vmid, ct));
        var plan = ProxmoxPlanCatalogue.Parse(_plansText).MatchPlan(
            server.Config.Cores,
            server.Config.MemoryMiB * ProxmoxSizes.BytesPerMiB,
            server.Config.BootDisk?.SizeBytes);
        var usage = new VirtualServerUsage(
            PowerStateOf(server, status),
            PercentOf(status.CpuFraction),
            status.MemoryUsedBytes,
            status.MemoryLimitBytes,
            null,
            status.DiskLimitBytes,
            traffic,
            plan?.EffectiveLimits.TrafficBytes,
            _time.GetUtcNow());
        return ValueResult<VirtualServerUsage, PanelRefusalReason>.Done(usage);
    }

    /// <summary>
    /// Checks that the token is accepted and the platform answers like Proxmox VE. It answers instead of throwing,
    /// whatever the platform does, because finding out that it cannot be reached is its purpose.
    /// </summary>
    /// <param name="serverId">The host's id of the server, for the log line.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// Connected with the version and the number of servers, a refused token as
    /// <see cref="PanelConnectionOutcome.AuthenticationFailed"/>, or anything else as
    /// <see cref="PanelConnectionOutcome.Unreachable"/>.
    /// </returns>
    public async Task<PanelConnectionTestResult> TestAsync(int serverId, CancellationToken ct)
    {
        try
        {
            var version = await _api.GetVersionAsync(ct);
            var machines = await _api.ListMachinesAsync(ct);
            var managed = machines.Count(machine => ProxmoxMarkers.IsManaged(machine.Tags, _installation));
            return PanelConnectionTestResult.Connected(version, managed);
        }
        catch (ProxmoxAccessDeniedException)
        {
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.AuthenticationFailed);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Only the exception type is logged: its text could name the address that was refused.
            _logger.LogWarning(ProxmoxLogMessages.ConnectionTestFailed, serverId, ex.GetType().Name);
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.Unreachable);
        }
    }

    /// <summary>Gives a template the name the admin sees: its own name, or its id when it has none.</summary>
    /// <param name="machine">The template.</param>
    /// <returns>The display name.</returns>
    private static string DisplayName(ProxmoxVm machine)
    {
        return string.IsNullOrWhiteSpace(machine.Name) ? ProxmoxVmIds.Format(machine.Vmid) : machine.Name;
    }

    /// <summary>
    /// Picks the power state the host sees. A suspended server is reported as such whatever its machine does, and a
    /// locked one is still being made or changed.
    /// </summary>
    /// <param name="server">The machine and its configuration.</param>
    /// <param name="status">The live figures.</param>
    /// <returns>The state, or <see langword="null"/> when the platform reports one the host has no word for.</returns>
    /// <exception cref="InvalidOperationException">The power state is not one the plugin knows.</exception>
    private static VirtualServerPowerState? PowerStateOf(ProxmoxServer server, ProxmoxVmStatus status)
    {
        if (server.IsSuspended)
        {
            return VirtualServerPowerState.Suspended;
        }

        if (server.Config.IsLocked)
        {
            return VirtualServerPowerState.Provisioning;
        }

        return status.Power switch
        {
            ProxmoxPower.Running => VirtualServerPowerState.Running,
            ProxmoxPower.Stopped => VirtualServerPowerState.Stopped,
            ProxmoxPower.Other => null,
            _ => throw new InvalidOperationException(UnknownPowerMessage),
        };
    }

    /// <summary>Turns a processor fraction into a percentage inside 0 to 100.</summary>
    /// <param name="fraction">The fraction the platform reports, or <see langword="null"/>.</param>
    /// <returns>The percentage, or <see langword="null"/> when none was reported.</returns>
    private static double? PercentOf(double? fraction)
    {
        return fraction is null ? null : Math.Clamp(fraction.Value * PercentFactor, MinPercent, MaxPercent);
    }
}
