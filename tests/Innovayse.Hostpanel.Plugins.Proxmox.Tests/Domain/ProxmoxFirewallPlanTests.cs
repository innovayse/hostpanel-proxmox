using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>What it takes to make the rules of a machine the set the host wants.</summary>
public sealed class ProxmoxFirewallPlanTests
{
    /// <summary>An inbound rule for SSH.</summary>
    private static readonly VirtualServerFirewallRule Ssh = Rule(22, "ssh");

    /// <summary>An inbound rule for HTTP.</summary>
    private static readonly VirtualServerFirewallRule Http = Rule(80, null);

    /// <summary>Builds an inbound allow rule for one TCP port.</summary>
    /// <param name="port">The port.</param>
    /// <param name="note">The note, or <see langword="null"/>.</param>
    /// <returns>The rule.</returns>
    private static VirtualServerFirewallRule Rule(int port, string? note)
    {
        return new VirtualServerFirewallRule(
            VirtualServerFirewallDirection.Inbound,
            VirtualServerFirewallAction.Allow,
            VirtualServerFirewallProtocol.Tcp,
            port,
            null,
            null,
            note);
    }

    /// <summary>A machine that holds the wanted rules in the wanted order needs no change.</summary>
    [Fact]
    public void Between_SameRulesInTheSameOrder_IsEmpty()
    {
        var plan = ProxmoxFirewallPlan.Between(
            [new ProxmoxFirewallEntry(0, Ssh), new ProxmoxFirewallEntry(1, Http)],
            [Ssh, Http]);

        Assert.True(plan.IsEmpty);
    }

    /// <summary>The same rules in another order are another set, because rules apply from the top down.</summary>
    [Fact]
    public void Between_SameRulesInAnotherOrder_ReplacesThem()
    {
        var plan = ProxmoxFirewallPlan.Between(
            [new ProxmoxFirewallEntry(0, Http), new ProxmoxFirewallEntry(1, Ssh)],
            [Ssh, Http]);

        Assert.Equal(new[] { 1, 0 }, plan.Delete);
        Assert.Equal(new[] { Ssh, Http }, plan.Add);
    }

    /// <summary>Positions are deleted from the highest down, whatever order the platform listed them in.</summary>
    [Fact]
    public void Between_Delete_RunsFromTheHighestPositionDown()
    {
        var plan = ProxmoxFirewallPlan.Between(
            [new ProxmoxFirewallEntry(1, Ssh), new ProxmoxFirewallEntry(5, Http), new ProxmoxFirewallEntry(3, Ssh)],
            []);

        Assert.Equal(new[] { 5, 3, 1 }, plan.Delete);
        Assert.Empty(plan.Add);
    }

    /// <summary>A rule the plugin does not manage is never deleted and never compared.</summary>
    [Fact]
    public void Between_UnmanagedEntries_AreNeverDeleted()
    {
        var plan = ProxmoxFirewallPlan.Between(
            [new ProxmoxFirewallEntry(0, null), new ProxmoxFirewallEntry(1, Ssh), new ProxmoxFirewallEntry(2, null)],
            [Ssh]);

        Assert.True(plan.IsEmpty);

        var replaced = ProxmoxFirewallPlan.Between(
            [new ProxmoxFirewallEntry(0, null), new ProxmoxFirewallEntry(1, Ssh), new ProxmoxFirewallEntry(2, null)],
            [Http]);

        Assert.Equal(new[] { 1 }, replaced.Delete);
        Assert.Equal(new[] { Http }, replaced.Add);
    }

    /// <summary>A blank address or note is none, in the plan and in the rules it adds.</summary>
    [Fact]
    public void Between_BlankAddressAndNote_AreNone()
    {
        var blank = Http with { Address = " ", Description = "" };

        var same = ProxmoxFirewallPlan.Between([new ProxmoxFirewallEntry(0, Http)], [blank]);
        var added = ProxmoxFirewallPlan.Between([], [blank]);

        Assert.True(same.IsEmpty);
        Assert.Equal(Http, Assert.Single(added.Add));
    }

    /// <summary>An address and a note are trimmed.</summary>
    [Fact]
    public void Normalize_TrimsAddressAndNote()
    {
        var rule = Http with { Address = " 10.0.0.1 ", Description = " web " };

        var normal = ProxmoxFirewallPlan.Normalize(rule);

        Assert.Equal("10.0.0.1", normal.Address);
        Assert.Equal("web", normal.Description);
    }
}
