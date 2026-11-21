using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The rule for the address and the comment of a firewall rule.</summary>
public sealed class ProxmoxFirewallRuleCheckTests
{
    /// <summary>Builds a rule with the given address and comment and nothing else of note.</summary>
    /// <param name="address">The address, or <see langword="null"/> for none.</param>
    /// <param name="description">The comment, or <see langword="null"/> for none.</param>
    /// <returns>The rule.</returns>
    private static VirtualServerFirewallRule Rule(string? address, string? description)
    {
        return new VirtualServerFirewallRule(
            VirtualServerFirewallDirection.Inbound,
            VirtualServerFirewallAction.Allow,
            VirtualServerFirewallProtocol.Tcp,
            22,
            null,
            address,
            description);
    }

    /// <summary>An IP address, a network of either family and no address at all are accepted.</summary>
    /// <param name="address">The address.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("10.0.0.1")]
    [InlineData("10.0.0.0/24")]
    [InlineData("0.0.0.0/0")]
    [InlineData("2001:db8::1")]
    [InlineData("2001:db8::/32")]
    [InlineData("::/0")]
    public void IsValid_Address_IsTrue(string? address)
    {
        Assert.True(ProxmoxFirewallRuleCheck.IsValid(Rule(address, null)));
    }

    /// <summary>A name, a set reference, a range, a list and a malformed address or prefix are refused.</summary>
    /// <param name="address">The address.</param>
    [Theory]
    [InlineData("+ipset")]
    [InlineData("alias")]
    [InlineData("10.0.0.1-10.0.0.9")]
    [InlineData("10.0.0.1,10.0.0.2")]
    [InlineData("10.1")]
    [InlineData("10.0.0.256")]
    [InlineData("10.0.0.0/33")]
    [InlineData("10.0.0.0/")]
    [InlineData("10.0.0.0/-1")]
    [InlineData("2001:db8::/129")]
    [InlineData("fe80::1%eth0")]
    [InlineData("[2001:db8::1]")]
    [InlineData("0x7f.0.0.1")]
    public void IsValid_Address_IsFalse(string address)
    {
        Assert.False(ProxmoxFirewallRuleCheck.IsValid(Rule(address, null)));
    }

    /// <summary>A comment is accepted up to the limit and refused beyond it or with a control character.</summary>
    [Fact]
    public void IsValid_Comment_IsHeldToTheLimitAndToOneLine()
    {
        var longest = new string('a', ProxmoxFirewallRuleCheck.MaxCommentLength);
        var tooLong = new string('a', ProxmoxFirewallRuleCheck.MaxCommentLength + 1);

        Assert.True(ProxmoxFirewallRuleCheck.IsValid(Rule(null, longest)));
        Assert.False(ProxmoxFirewallRuleCheck.IsValid(Rule(null, tooLong)));
        Assert.False(ProxmoxFirewallRuleCheck.IsValid(Rule(null, "two\nlines")));
    }

    /// <summary>A set is valid when it is empty and when every rule is, and not when one is not.</summary>
    [Fact]
    public void AreValid_Set_IsTrueOnlyWhenEveryRuleIs()
    {
        Assert.True(ProxmoxFirewallRuleCheck.AreValid([]));
        Assert.True(ProxmoxFirewallRuleCheck.AreValid([Rule("10.0.0.1", null), Rule(null, "ok")]));
        Assert.False(ProxmoxFirewallRuleCheck.AreValid([Rule("10.0.0.1", null), Rule("+set", null)]));
    }
}
