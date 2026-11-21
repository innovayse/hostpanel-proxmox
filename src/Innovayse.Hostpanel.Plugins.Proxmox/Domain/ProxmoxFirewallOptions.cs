using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The firewall switches of one machine. The plugin wants the machine's own firewall on with both default policies
/// open, so the rule list the host sends is the whole behaviour: an empty list means no restriction, and a host that
/// wants a closed default ends its list with a rule that denies everything.
/// </summary>
/// <param name="Enabled"><see langword="true"/> when the firewall of the machine is on.</param>
/// <param name="PolicyIn">
/// What happens to inbound traffic no rule matches, or <see langword="null"/> when the platform did not say.
/// </param>
/// <param name="PolicyOut">
/// What happens to outbound traffic no rule matches, or <see langword="null"/> when the platform did not say.
/// </param>
internal sealed record ProxmoxFirewallOptions(
    bool Enabled,
    ProxmoxFirewallPolicy? PolicyIn,
    ProxmoxFirewallPolicy? PolicyOut)
{
    /// <summary>
    /// Gets a value indicating whether the firewall is on and passes the traffic no rule matches, in both directions.
    /// </summary>
    public bool IsOpen =>
        Enabled && PolicyIn == ProxmoxFirewallPolicy.Accept && PolicyOut == ProxmoxFirewallPolicy.Accept;
}
