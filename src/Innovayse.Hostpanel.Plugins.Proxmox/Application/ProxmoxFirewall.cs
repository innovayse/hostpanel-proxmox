using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// The firewall rules of a server. The host sends the whole set it wants, and the plugin makes the machine hold exactly
/// that set: the firewall of the machine is switched on with open default policies, so the list is the whole behaviour
/// and an empty list means no restriction, and the first network interface is made to carry the firewall. Only rules
/// the host's rule can describe are managed; a security group reference or a rule with a macro, a source port or an
/// interface is left where it is and never reported. The change is not atomic, but every step is safe to repeat and a
/// repeat works out what is left from what the platform holds.
/// </summary>
internal sealed class ProxmoxFirewall
{
    /// <summary>The platform the firewall is read and changed through.</summary>
    private readonly IProxmoxApi _api;

    /// <summary>Finds the machine of a service.</summary>
    private readonly ProxmoxInventory _inventory;

    /// <summary>Structured logger; it receives ids and never a name, an address or a platform sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the firewall.</summary>
    /// <param name="api">The platform the firewall is read and changed through.</param>
    /// <param name="inventory">Finds the machine of a service.</param>
    /// <param name="logger">Structured logger.</param>
    public ProxmoxFirewall(IProxmoxApi api, ProxmoxInventory inventory, ILogger logger)
    {
        _api = api;
        _inventory = inventory;
        _logger = logger;
    }

    /// <summary>Reads the rules of a server, in the order they apply.</summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><c>Succeeded</c> with the rules the plugin manages, or <c>NotFound</c>.</returns>
    public async Task<ValueResult<IReadOnlyList<VirtualServerFirewallRule>, PanelRefusalReason>> GetRulesAsync(
        PanelService service,
        CancellationToken ct)
    {
        var server = await _inventory.FindOwnedAsync(service, ct);
        if (server is null)
        {
            return ValueResult<IReadOnlyList<VirtualServerFirewallRule>, PanelRefusalReason>.NotFound();
        }

        var entries = await _api.ListFirewallRulesAsync(server.Vm.Node, server.Vm.Vmid, ct);
        var rules = entries
            .Select(entry => entry.Rule)
            .OfType<VirtualServerFirewallRule>()
            .Select(ProxmoxFirewallPlan.Normalize)
            .ToList();
        return ValueResult<IReadOnlyList<VirtualServerFirewallRule>, PanelRefusalReason>.Done(rules);
    }

    /// <summary>Makes a server hold exactly the rules the host sent.</summary>
    /// <param name="service">The service and the reference of its machine.</param>
    /// <param name="rules">The whole set of rules wanted, in the order they apply.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>Succeeded</c>, <c>AlreadyApplied</c> when the server held the set and the firewall was set up already,
    /// <c>NotFound</c>, or <c>Refused</c>: <see cref="PanelRefusalReason.Other"/> for a rule whose address is not an IP
    /// address or network or whose comment is too long, and <see cref="PanelRefusalReason.AccessDenied"/> for a
    /// suspended server.
    /// </returns>
    public async Task<PanelActionResult> SetRulesAsync(
        PanelService service,
        IReadOnlyList<VirtualServerFirewallRule> rules,
        CancellationToken ct)
    {
        // The whole set is checked before the platform is asked anything, so a bad rule never leaves the machine with
        // its old rules deleted and the new ones half added.
        var wanted = rules.Select(ProxmoxFirewallPlan.Normalize).ToList();
        if (!ProxmoxFirewallRuleCheck.AreValid(wanted))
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

        var changedInterface = await EnsureInterfaceFilteredAsync(server, ct);
        var changedOptions = await EnsureOpenPoliciesAsync(server, ct);
        var current = await _api.ListFirewallRulesAsync(server.Vm.Node, server.Vm.Vmid, ct);
        var plan = ProxmoxFirewallPlan.Between(current, wanted);
        foreach (var position in plan.Delete)
        {
            await _api.DeleteFirewallRuleAsync(server.Vm.Node, server.Vm.Vmid, position, ct);
        }

        foreach (var rule in plan.Add)
        {
            await _api.AddFirewallRuleAsync(server.Vm.Node, server.Vm.Vmid, rule, ct);
        }

        if (!changedInterface && !changedOptions && plan.IsEmpty)
        {
            return PanelActionResult.AlreadyDone();
        }

        _logger.LogInformation(ProxmoxLogMessages.FirewallChanged, server.Vm.Vmid, service.ServiceId);
        return PanelActionResult.Done();
    }

    /// <summary>
    /// Makes the first network interface carry the firewall, because the firewall of a machine filters only an
    /// interface that does. A machine without an interface has nothing to filter and is left as it is.
    /// </summary>
    /// <param name="server">The machine and its configuration, read when it was found.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when the interface was changed.</returns>
    private async Task<bool> EnsureInterfaceFilteredAsync(ProxmoxServer server, CancellationToken ct)
    {
        if (server.Config.Net0 is not { } net)
        {
            return false;
        }

        var filtered = ProxmoxNetworkInterface.WithFirewall(net);
        if (string.Equals(filtered, net, StringComparison.Ordinal))
        {
            return false;
        }

        await _api.ChangeConfigAsync(server.Vm.Node, server.Vm.Vmid, new ProxmoxConfigChange(Net0: filtered), ct);
        return true;
    }

    /// <summary>
    /// Switches the firewall of the machine on, with default policies that let unmatched traffic pass.
    /// </summary>
    /// <param name="server">The machine, read when it was found.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when the options were changed.</returns>
    private async Task<bool> EnsureOpenPoliciesAsync(ProxmoxServer server, CancellationToken ct)
    {
        var options = await _api.GetFirewallOptionsAsync(server.Vm.Node, server.Vm.Vmid, ct);
        if (options.IsOpen)
        {
            return false;
        }

        await _api.OpenFirewallAsync(server.Vm.Node, server.Vm.Vmid, ct);
        return true;
    }
}
