using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>
/// The firewall rules of a server: the whole set is replaced, and the machine's own firewall is set up for it.
/// </summary>
public sealed class ProxmoxFirewallTests
{
    /// <summary>An inbound rule for SSH from a network, with a note.</summary>
    private static readonly VirtualServerFirewallRule Ssh = new(
        VirtualServerFirewallDirection.Inbound,
        VirtualServerFirewallAction.Allow,
        VirtualServerFirewallProtocol.Tcp,
        22,
        null,
        "10.0.0.0/24",
        "ssh");

    /// <summary>An inbound rule for a range of ports.</summary>
    private static readonly VirtualServerFirewallRule Web = new(
        VirtualServerFirewallDirection.Inbound,
        VirtualServerFirewallAction.Allow,
        VirtualServerFirewallProtocol.Tcp,
        8000,
        8100,
        null,
        null);

    /// <summary>An outbound rule that denies every protocol to one address.</summary>
    private static readonly VirtualServerFirewallRule Egress = new(
        VirtualServerFirewallDirection.Outbound,
        VirtualServerFirewallAction.Deny,
        VirtualServerFirewallProtocol.Any,
        null,
        null,
        "192.0.2.1",
        null);

    /// <summary>An inbound rule for ICMP.</summary>
    private static readonly VirtualServerFirewallRule Ping = new(
        VirtualServerFirewallDirection.Inbound,
        VirtualServerFirewallAction.Allow,
        VirtualServerFirewallProtocol.Icmp,
        null,
        null,
        null,
        null);

    /// <summary>An inbound rule that denies one UDP port.</summary>
    private static readonly VirtualServerFirewallRule Dns = new(
        VirtualServerFirewallDirection.Inbound,
        VirtualServerFirewallAction.Deny,
        VirtualServerFirewallProtocol.Udp,
        53,
        null,
        null,
        null);

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>
    /// A repeated set makes the rules once: every member of a rule is written in the platform's words, the firewall of
    /// the machine is switched on with open policies, the first interface carries the firewall, and the repeats change
    /// nothing.
    /// </summary>
    [Fact]
    public async Task Set_Repeated_SetsTheRulesOnce()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var first = await VirtualServerContract.AssertSetFirewallRulesIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.Firewall(100, Ssh, Web, Egress, Ping, Dns),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(5, Harness.Cluster.Count(HttpMethod.Post, "/firewall/rules"));
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Put, "/firewall/options"));
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Put, "/config"));
        Assert.True(machine.FirewallEnabled);
        Assert.Equal("ACCEPT", machine.PolicyIn);
        Assert.Equal("ACCEPT", machine.PolicyOut);
        Assert.Equal("virtio=BC:24:11:00:00:01,bridge=vmbr0,firewall=1", machine.Net0);
        Assert.Equal(5, machine.FirewallRules.Count);
        var ssh = machine.FirewallRules[0];
        Assert.Equal("in", ssh["type"]);
        Assert.Equal("ACCEPT", ssh["action"]);
        Assert.Equal("tcp", ssh["proto"]);
        Assert.Equal("22", ssh["dport"]);
        Assert.Equal("10.0.0.0/24", ssh["source"]);
        Assert.Equal("ssh", ssh["comment"]);
        Assert.Equal("8000:8100", machine.FirewallRules[1]["dport"]);
        var egress = machine.FirewallRules[2];
        Assert.Equal("out", egress["type"]);
        Assert.Equal("DROP", egress["action"]);
        Assert.False(egress.ContainsKey("proto"));
        Assert.Equal("192.0.2.1", egress["dest"]);
        Assert.False(egress.ContainsKey("source"));
        Assert.Equal("icmp", machine.FirewallRules[3]["proto"]);
        Assert.Equal("udp", machine.FirewallRules[4]["proto"]);
    }

    /// <summary>The rules read back are the rules that were set, in the same order, and each is a valid rule.</summary>
    [Fact]
    public async Task Get_ReadsBackWhatWasSet()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        var wanted = new[] { Ssh, Web, Egress, Ping, Dns };
        await Harness.Provider.SetFirewallRulesAsync(
            ProviderHarness.Firewall(100, wanted),
            CancellationToken.None);

        var rules = await VirtualServerContract.AssertFirewallRulesAreWellFormedAsync(
            Harness.Provider,
            ProviderHarness.Account(100),
            CancellationToken.None);

        Assert.Equal(wanted, rules);
    }

    /// <summary>
    /// An empty set means no restriction: the firewall is switched on with open policies, so a machine is never cut off
    /// by the platform's own default, and the rules the plugin manages are removed.
    /// </summary>
    [Fact]
    public async Task Set_EmptyList_OpensTheFirewallAndRemovesTheManagedRules()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.FirewallRules.Add(PlainRule("in", "ACCEPT", "tcp", "22"));
        machine.FirewallRules.Add(PlainRule("in", "DROP", "udp", "53"));

        var result = await Harness.Provider.SetFirewallRulesAsync(
            ProviderHarness.Firewall(100),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Empty(machine.FirewallRules);
        Assert.True(machine.FirewallEnabled);
        Assert.Equal("ACCEPT", machine.PolicyIn);
    }

    /// <summary>
    /// The rules are deleted from the highest position down, so the positions still to delete stay valid.
    /// </summary>
    [Fact]
    public async Task Set_DeletesFromTheHighestPositionDown()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.Net0 = null;
        machine.FirewallEnabled = true;
        machine.PolicyIn = "ACCEPT";
        machine.FirewallRules.Add(PlainRule("in", "ACCEPT", "tcp", "22"));
        machine.FirewallRules.Add(PlainRule("in", "ACCEPT", "tcp", "80"));
        machine.FirewallRules.Add(PlainRule("in", "ACCEPT", "tcp", "443"));

        await Harness.Provider.SetFirewallRulesAsync(ProviderHarness.Firewall(100), CancellationToken.None);

        Assert.Equal(
            new[]
            {
                "DELETE nodes/pve1/qemu/100/firewall/rules/2",
                "DELETE nodes/pve1/qemu/100/firewall/rules/1",
                "DELETE nodes/pve1/qemu/100/firewall/rules/0",
            },
            Harness.Cluster.ChangeLines);
    }

    /// <summary>
    /// A machine that already holds the set, with the firewall set up, is left alone and answers already applied.
    /// </summary>
    [Fact]
    public async Task Set_SameSetAgain_IsAlreadyAppliedAndChangesNothing()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        await Harness.Provider.SetFirewallRulesAsync(ProviderHarness.Firewall(100, Ssh, Dns), CancellationToken.None);
        var changes = Harness.Cluster.Changes.Count();

        var again = await Harness.Provider.SetFirewallRulesAsync(
            ProviderHarness.Firewall(100, Ssh, Dns),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, again.Outcome);
        Assert.Equal(changes, Harness.Cluster.Changes.Count());
        Assert.Equal(2, machine.FirewallRules.Count);
    }

    /// <summary>A blank address or note is none, so the same rule is not rewritten because of it.</summary>
    [Fact]
    public async Task Set_BlankAddressAndNote_AreTheSameAsNone()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        var plain = Dns;
        var blank = Dns with { Address = "  ", Description = "" };
        await Harness.Provider.SetFirewallRulesAsync(ProviderHarness.Firewall(100, plain), CancellationToken.None);

        var again = await Harness.Provider.SetFirewallRulesAsync(
            ProviderHarness.Firewall(100, blank),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, again.Outcome);
        Assert.False(machine.FirewallRules[0].ContainsKey("source"));
        Assert.False(machine.FirewallRules[0].ContainsKey("comment"));
    }

    /// <summary>
    /// A rule the host's rule cannot describe (a security group, a list of ports, a macro, a disabled rule) is left in
    /// place, never reported, and not counted when the set is compared.
    /// </summary>
    [Fact]
    public async Task Set_RulesThePluginDoesNotManage_AreLeftInPlaceAndNotReported()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.FirewallRules.Add(PlainRule("group", "web_group", null, null));
        machine.FirewallRules.Add(PlainRule("in", "ACCEPT", "tcp", "80,443"));
        var macro = PlainRule("in", "ACCEPT", "tcp", "22");
        macro["macro"] = "SSH";
        machine.FirewallRules.Add(macro);
        var disabled = PlainRule("in", "ACCEPT", "tcp", "25");
        disabled["enable"] = "0";
        machine.FirewallRules.Add(disabled);
        machine.FirewallRules.Add(PlainRule("in", "ACCEPT", "tcp", "22"));

        var before = await Harness.Provider.GetFirewallRulesAsync(ProviderHarness.Account(100), CancellationToken.None);
        await Harness.Provider.SetFirewallRulesAsync(ProviderHarness.Firewall(100, Dns), CancellationToken.None);

        Assert.Equal(1, before.Value?.Count);
        Assert.Equal(5, machine.FirewallRules.Count);
        Assert.Equal("group", machine.FirewallRules[0]["type"]);
        Assert.Equal("80,443", machine.FirewallRules[1]["dport"]);
        Assert.Equal("SSH", machine.FirewallRules[2]["macro"]);
        Assert.Equal("0", machine.FirewallRules[3]["enable"]);
        Assert.Equal("udp", machine.FirewallRules[4]["proto"]);
    }

    /// <summary>
    /// An interface that carries the firewall is left as it is, and one that switches it off is switched on.
    /// </summary>
    [Fact]
    public async Task Set_InterfaceFirewallFlag_IsOnlyChangedWhenNeeded()
    {
        var filtered = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        filtered.Net0 = "virtio=AA:BB:CC:DD:EE:FF,bridge=vmbr0,firewall=1";
        var off = Harness.Cluster.AddServer(101, "web-02", ProviderHarness.ServiceId + 1);
        off.Net0 = "virtio=AA:BB:CC:DD:EE:00,bridge=vmbr0,firewall=0";

        await Harness.Provider.SetFirewallRulesAsync(ProviderHarness.Firewall(100), CancellationToken.None);
        var second = await Harness.Provider.SetFirewallRulesAsync(
            new VirtualServerFirewallContext(
                ProviderHarness.Server(),
                new PanelService(ProviderHarness.ServiceId + 1, "101"),
                []),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, second.Outcome);
        Assert.Equal("virtio=AA:BB:CC:DD:EE:FF,bridge=vmbr0,firewall=1", filtered.Net0);
        Assert.Equal("virtio=AA:BB:CC:DD:EE:00,bridge=vmbr0,firewall=1", off.Net0);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Put, "/config"));
    }

    /// <summary>
    /// A machine without a network interface has nothing to filter: the configuration is not changed.
    /// </summary>
    [Fact]
    public async Task Set_MachineWithoutAnInterface_ChangesNoConfiguration()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.Net0 = null;

        var result = await Harness.Provider.SetFirewallRulesAsync(
            ProviderHarness.Firewall(100, Ssh),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Put, "/config"));
    }

    /// <summary>
    /// A set that stops half way is finished by the repeat, which works the rest out from what the platform holds: the
    /// machine ends with exactly the wanted rules.
    /// </summary>
    [Fact]
    public async Task Set_StopsHalfWay_TheRepeatFinishesTheSet()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        var posts = 0;
        Harness.Cluster.StatusWhen = request =>
            request.Method == HttpMethod.Post
            && request.Path.EndsWith("/firewall/rules", StringComparison.Ordinal)
            && ++posts == 2
                ? 500
                : null;

        await Assert.ThrowsAsync<ProxmoxApiException>(
            () => Harness.Provider.SetFirewallRulesAsync(
                ProviderHarness.Firewall(100, Ssh, Dns),
                CancellationToken.None));
        Harness.Cluster.StatusWhen = null;
        var result = await Harness.Provider.SetFirewallRulesAsync(
            ProviderHarness.Firewall(100, Ssh, Dns),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(2, machine.FirewallRules.Count);
        Assert.Equal("22", machine.FirewallRules[0]["dport"]);
        Assert.Equal("53", machine.FirewallRules[1]["dport"]);
    }

    /// <summary>A suspended server is refused, and an unknown one is not found, by a set and a read.</summary>
    [Fact]
    public async Task SuspendedAndUnknownServers_AreRefusedAndNotFound()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        await Harness.Marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);

        var suspended = await Harness.Provider.SetFirewallRulesAsync(
            ProviderHarness.Firewall(100, Ssh),
            CancellationToken.None);
        var unknown = await Harness.Provider.SetFirewallRulesAsync(
            ProviderHarness.Firewall(555, Ssh),
            CancellationToken.None);
        var read = await Harness.Provider.GetFirewallRulesAsync(ProviderHarness.Account(555), CancellationToken.None);

        Assert.Equal(PanelRefusalReason.AccessDenied, suspended.Reason);
        Assert.Equal(PanelOperationOutcome.NotFound, unknown.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, read.Outcome);
        Assert.Empty(Harness.Cluster.Changes);
        Assert.Empty(machine.FirewallRules);
    }

    /// <summary>
    /// A rule whose address is not one IP address or one network, or whose comment is too long or holds a control
    /// character, is refused before any call, and the rules the machine holds stay as they are.
    /// </summary>
    /// <param name="address">The address of the rule, or <see langword="null"/> for none.</param>
    /// <param name="description">The comment of the rule, or <see langword="null"/> for none.</param>
    [Theory]
    [InlineData("+management", null)]
    [InlineData("office_alias", null)]
    [InlineData("10.0.0.1-10.0.0.9", null)]
    [InlineData("10.0.0.1,10.0.0.2", null)]
    [InlineData("10.1", null)]
    [InlineData("10.0.0.0/33", null)]
    [InlineData("2001:db8::/129", null)]
    [InlineData("10.0.0.0/24/8", null)]
    [InlineData("[2001:db8::1]", null)]
    [InlineData("0x7f.0.0.1", null)]
    [InlineData(null, "two\nlines")]
    public async Task Set_BadAddressOrComment_IsRefusedWithoutACall(string? address, string? description)
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.FirewallRules.Add(PlainRule("in", "ACCEPT", "tcp", "22"));
        var bad = Ssh with { Address = address, Description = description };

        var result = await Harness.Provider.SetFirewallRulesAsync(
            ProviderHarness.Firewall(100, Web, bad),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Empty(Harness.Cluster.Requests);
        Assert.Single(machine.FirewallRules);
    }

    /// <summary>A comment over the limit is refused, and one of exactly the limit is written.</summary>
    [Fact]
    public async Task Set_CommentLength_IsHeldToTheLimit()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        var longest = Ssh with { Description = new string('a', ProxmoxFirewallRuleCheck.MaxCommentLength) };
        var tooLong = Ssh with { Description = new string('a', ProxmoxFirewallRuleCheck.MaxCommentLength + 1) };

        var refused = await Harness.Provider.SetFirewallRulesAsync(
            ProviderHarness.Firewall(100, tooLong),
            CancellationToken.None);
        var accepted = await Harness.Provider.SetFirewallRulesAsync(
            ProviderHarness.Firewall(100, longest),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, refused.Reason);
        Assert.Equal(PanelOperationOutcome.Succeeded, accepted.Outcome);
    }

    /// <summary>
    /// One bad rule in the middle of a set refuses the whole set before the first delete, so the machine is never left
    /// without its old rules and with only some of the new ones.
    /// </summary>
    [Fact]
    public async Task Set_BadRuleLastInTheSet_DeletesNothing()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.FirewallRules.Add(PlainRule("in", "DROP", "udp", "53"));
        var bad = Ssh with { Address = "+management" };

        var result = await Harness.Provider.SetFirewallRulesAsync(
            ProviderHarness.Firewall(100, Web, Egress, bad),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Empty(Harness.Cluster.Changes);
        Assert.Single(machine.FirewallRules);
    }

    /// <summary>Builds a rule of the platform as a test seeds it: enabled, with only the members given.</summary>
    /// <param name="type">The type: <c>in</c>, <c>out</c> or <c>group</c>.</param>
    /// <param name="action">The action, or the name of a security group.</param>
    /// <param name="protocol">The protocol, or <see langword="null"/> for none.</param>
    /// <param name="port">The destination port text, or <see langword="null"/> for none.</param>
    /// <returns>The members of the rule by name.</returns>
    private static Dictionary<string, string> PlainRule(string type, string action, string? protocol, string? port)
    {
        var rule = new Dictionary<string, string> { ["type"] = type, ["action"] = action, ["enable"] = "1" };
        if (protocol is not null)
        {
            rule["proto"] = protocol;
        }

        if (port is not null)
        {
            rule["dport"] = port;
        }

        return rule;
    }
}
