using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Infrastructure;

/// <summary>The translation between the firewall of Proxmox VE and the rules of the host, in both directions.</summary>
public sealed class ProxmoxFirewallMappingTests
{
    /// <summary>Builds a rule of the platform from its members.</summary>
    /// <param name="members">The members as <c>name=value</c> pairs.</param>
    /// <returns>The rule.</returns>
    private static ProxmoxObjectWire Wire(params string[] members)
    {
        var fields = members
            .Select(member => member.Split('=', 2))
            .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.Ordinal);
        return new ProxmoxObjectWire(fields);
    }

    /// <summary>An inbound rule with a port and a source address is read as the host's rule.</summary>
    [Fact]
    public void ManagedRule_InboundTcpPortWithSource_IsRead()
    {
        var rule = ProxmoxFirewallMapping.ManagedRule(
            Wire("type=in", "action=ACCEPT", "proto=tcp", "dport=22", "source=10.0.0.0/24", "comment=ssh", "enable=1"));

        Assert.Equal(
            new VirtualServerFirewallRule(
                VirtualServerFirewallDirection.Inbound,
                VirtualServerFirewallAction.Allow,
                VirtualServerFirewallProtocol.Tcp,
                22,
                null,
                "10.0.0.0/24",
                "ssh"),
            rule);
    }

    /// <summary>
    /// An outbound rule takes its address from the destination, a drop is a deny, a range of ports is read as the first
    /// and last port, and no protocol is any.
    /// </summary>
    [Fact]
    public void ManagedRule_OutboundDropWithRangeAndDestination_IsRead()
    {
        var rule = ProxmoxFirewallMapping.ManagedRule(
            Wire("type=out", "action=DROP", "proto=udp", "dport=8000:8100", "dest=192.0.2.0/24"));
        var any = ProxmoxFirewallMapping.ManagedRule(Wire("type=in", "action=ACCEPT"));

        Assert.Equal(VirtualServerFirewallDirection.Outbound, rule?.Direction);
        Assert.Equal(VirtualServerFirewallAction.Deny, rule?.Action);
        Assert.Equal(VirtualServerFirewallProtocol.Udp, rule?.Protocol);
        Assert.Equal(8000, rule?.PortFrom);
        Assert.Equal(8100, rule?.PortTo);
        Assert.Equal("192.0.2.0/24", rule?.Address);
        Assert.Equal(VirtualServerFirewallProtocol.Any, any?.Protocol);
    }

    /// <summary>
    /// A rule the host's rule cannot describe is not read: a security group, a reject, a disabled rule, a log level, an
    /// extra match, a protocol the host does not know, a list or a backward range of ports, ports without a transport,
    /// and an address on the machine's own side.
    /// </summary>
    /// <param name="members">The members of the rule as <c>name=value</c> pairs, separated by a semicolon.</param>
    [Theory]
    [InlineData("type=group;action=web_group")]
    [InlineData("type=forward;action=ACCEPT")]
    [InlineData("type=in;action=REJECT")]
    [InlineData("type=in;action=ACCEPT;enable=0")]
    [InlineData("type=in;action=ACCEPT;log=info")]
    [InlineData("type=in;action=ACCEPT;macro=SSH")]
    [InlineData("type=in;action=ACCEPT;sport=1024")]
    [InlineData("type=in;action=ACCEPT;iface=net0")]
    [InlineData("type=in;action=ACCEPT;proto=tcp;icmp-type=echo-request")]
    [InlineData("type=in;action=ACCEPT;proto=gre")]
    [InlineData("type=in;action=ACCEPT;proto=tcp;dport=80,443")]
    [InlineData("type=in;action=ACCEPT;proto=tcp;dport=9000:8000")]
    [InlineData("type=in;action=ACCEPT;proto=tcp;dport=0")]
    [InlineData("type=in;action=ACCEPT;proto=tcp;dport=70000")]
    [InlineData("type=in;action=ACCEPT;proto=tcp;dport=http")]
    [InlineData("type=in;action=ACCEPT;proto=icmp;dport=22")]
    [InlineData("type=in;action=ACCEPT;dport=22")]
    [InlineData("type=in;action=ACCEPT;dest=10.0.0.1")]
    [InlineData("type=out;action=ACCEPT;source=10.0.0.1")]
    public void ManagedRule_NotDescribable_IsNull(string members)
    {
        Assert.Null(ProxmoxFirewallMapping.ManagedRule(Wire(members.Split(';'))));
    }

    /// <summary>A rule that logs nothing, with a log level that says so, is still a managed rule.</summary>
    [Fact]
    public void ManagedRule_NoLog_IsRead()
    {
        Assert.NotNull(ProxmoxFirewallMapping.ManagedRule(Wire("type=in", "action=ACCEPT", "log=nolog")));
    }

    /// <summary>
    /// A rule of the host is written in the platform's words: an inbound address is the source, a single port is one
    /// number, and no protocol writes none.
    /// </summary>
    [Fact]
    public void ArgumentsOf_InboundRule_WritesSourceAndSinglePort()
    {
        var rule = new VirtualServerFirewallRule(
            VirtualServerFirewallDirection.Inbound,
            VirtualServerFirewallAction.Allow,
            VirtualServerFirewallProtocol.Tcp,
            22,
            null,
            "10.0.0.0/24",
            "ssh");

        var arguments = ProxmoxFirewallMapping.ArgumentsOf(rule).ToDictionary(pair => pair.Key, pair => pair.Value);

        Assert.Equal("in", arguments["type"]);
        Assert.Equal("ACCEPT", arguments["action"]);
        Assert.Equal("1", arguments["enable"]);
        Assert.Equal("tcp", arguments["proto"]);
        Assert.Equal("22", arguments["dport"]);
        Assert.Equal("10.0.0.0/24", arguments["source"]);
        Assert.Equal("ssh", arguments["comment"]);
        Assert.DoesNotContain("dest", arguments.Keys);
    }

    /// <summary>
    /// An outbound rule writes its address as the destination, a range as first and last, and none for any.
    /// </summary>
    [Fact]
    public void ArgumentsOf_OutboundRule_WritesDestinationAndRange()
    {
        var rule = new VirtualServerFirewallRule(
            VirtualServerFirewallDirection.Outbound,
            VirtualServerFirewallAction.Deny,
            VirtualServerFirewallProtocol.Udp,
            8000,
            8100,
            "192.0.2.1",
            null);
        var any = new VirtualServerFirewallRule(
            VirtualServerFirewallDirection.Inbound,
            VirtualServerFirewallAction.Deny,
            VirtualServerFirewallProtocol.Any,
            null,
            null,
            null,
            null);

        var arguments = ProxmoxFirewallMapping.ArgumentsOf(rule).ToDictionary(pair => pair.Key, pair => pair.Value);
        var anyArguments = ProxmoxFirewallMapping.ArgumentsOf(any).ToDictionary(pair => pair.Key, pair => pair.Value);

        Assert.Equal("out", arguments["type"]);
        Assert.Equal("DROP", arguments["action"]);
        Assert.Equal("8000:8100", arguments["dport"]);
        Assert.Equal("192.0.2.1", arguments["dest"]);
        Assert.DoesNotContain("source", arguments.Keys);
        Assert.DoesNotContain("comment", arguments.Keys);
        Assert.DoesNotContain("proto", anyArguments.Keys);
        Assert.DoesNotContain("dport", anyArguments.Keys);
    }

    /// <summary>
    /// A rule with a direction, an action or a protocol this code does not handle is refused, not written.
    /// </summary>
    [Fact]
    public void ArgumentsOf_UnknownValue_Throws()
    {
        var rule = new VirtualServerFirewallRule(
            (VirtualServerFirewallDirection)99,
            VirtualServerFirewallAction.Allow,
            VirtualServerFirewallProtocol.Any,
            null,
            null,
            null,
            null);

        Assert.Throws<InvalidOperationException>(() => ProxmoxFirewallMapping.ArgumentsOf(rule));
    }

    /// <summary>
    /// The switches are read, and a policy the platform does not say or this code does not know is none.
    /// </summary>
    [Fact]
    public void OptionsOf_ReadsTheSwitchesAndPolicies()
    {
        var open = ProxmoxFirewallMapping.OptionsOf(Wire("enable=1", "policy_in=ACCEPT", "policy_out=ACCEPT"));
        var closed = ProxmoxFirewallMapping.OptionsOf(Wire("enable=0", "policy_in=DROP", "policy_out=REJECT"));
        var unsaid = ProxmoxFirewallMapping.OptionsOf(Wire("policy_in=SOMETHING"));

        Assert.True(open.IsOpen);
        Assert.False(closed.Enabled);
        Assert.Equal(ProxmoxFirewallPolicy.Drop, closed.PolicyIn);
        Assert.Equal(ProxmoxFirewallPolicy.Reject, closed.PolicyOut);
        Assert.False(unsaid.Enabled);
        Assert.Null(unsaid.PolicyIn);
        Assert.Null(unsaid.PolicyOut);
    }
}
