using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>When the firewall switches of a machine are the ones the plugin wants.</summary>
public sealed class ProxmoxFirewallOptionsTests
{
    /// <summary>The firewall is open when it is on and passes unmatched traffic in both directions.</summary>
    [Fact]
    public void IsOpen_OnWithBothPoliciesAccept_IsTrue()
    {
        var options = new ProxmoxFirewallOptions(true, ProxmoxFirewallPolicy.Accept, ProxmoxFirewallPolicy.Accept);

        Assert.True(options.IsOpen);
    }

    /// <summary>
    /// A firewall that is off, or has a policy other than accept in either direction, or none, is not open.
    /// </summary>
    [Fact]
    public void IsOpen_OffOrAnotherPolicy_IsFalse()
    {
        const ProxmoxFirewallPolicy accept = ProxmoxFirewallPolicy.Accept;

        Assert.False(new ProxmoxFirewallOptions(false, accept, accept).IsOpen);
        Assert.False(new ProxmoxFirewallOptions(true, ProxmoxFirewallPolicy.Drop, accept).IsOpen);
        Assert.False(new ProxmoxFirewallOptions(true, accept, ProxmoxFirewallPolicy.Reject).IsOpen);
        Assert.False(new ProxmoxFirewallOptions(true, null, accept).IsOpen);
    }
}
