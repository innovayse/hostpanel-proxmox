using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>
/// The limits of a plan, the network of a server, the plans a server saves for itself, and the traffic of a usage read.
/// </summary>
public sealed class ProxmoxLimitsAndNetworkTests
{
    /// <summary>A plan line that names every limit.</summary>
    private const string LimitedPlans =
        "starter, 1, 1024, 20, cpulimit=1, cpuunits=500, rate=5, mbps=40, iops=900, traffic=100";

    /// <summary>Builds the saved server with settings of its own.</summary>
    /// <param name="values">The settings saved on the server.</param>
    /// <returns>The server connection.</returns>
    private static PanelServerConnection ServerWith(Dictionary<string, string> values)
    {
        return new PanelServerConnection(
            ProviderHarness.ServerId,
            "pve-test",
            ProviderHarness.Host,
            null,
            null,
            true,
            ProviderHarness.TokenId,
            null,
            ProviderHarness.TokenSecret)
        {
            Settings = new PanelServerSettings(values),
        };
    }

    /// <summary>Builds a create on a server.</summary>
    /// <param name="server">The server.</param>
    /// <returns>The create context.</returns>
    private static VirtualServerCreateContext CreateOn(PanelServerConnection server)
    {
        return ProviderHarness.Create() with { Server = server };
    }

    /// <summary>The limits a plan names are set on the new machine and its first interface and boot disk.</summary>
    [Fact]
    public async Task Create_PlanWithLimits_SetsThemOnTheMachine()
    {
        var harness = new ProviderHarness(LimitedPlans);

        var result = await harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var machine = harness.Cluster.Find(100);
        Assert.NotNull(machine);
        Assert.Equal(1, machine.CpuLimit);
        Assert.Equal(500, machine.CpuUnits);
        Assert.Equal("virtio=BC:24:11:00:00:01,bridge=vmbr0,rate=5", machine.Net0);
        Assert.Equal("mbps_rd=40,mbps_wr=40,iops_rd=900,iops_wr=900", machine.DiskExtras);
    }

    /// <summary>The network of the server is set on the new machine, and the plans of the server win.</summary>
    [Fact]
    public async Task Create_ServerSettings_SetNetworkAndPlans()
    {
        var harness = new ProviderHarness();
        var server = ServerWith(new Dictionary<string, string>
        {
            [ProxmoxConfigKeys.Plans] = "starter, 2, 2048, 20",
            [ProxmoxConfigKeys.NetworkBridge] = "vmbr1",
            [ProxmoxConfigKeys.NetworkVlan] = "120",
            [ProxmoxConfigKeys.NetworkFirewall] = "true",
            [ProxmoxConfigKeys.NetworkIpv4] = "dhcp",
            [ProxmoxConfigKeys.NetworkIpv6] = "auto",
            [ProxmoxConfigKeys.NetworkNameserver] = "1.1.1.1 9.9.9.9",
            [ProxmoxConfigKeys.NetworkSearchDomain] = "example.test",
        });

        var result = await harness.Provider.CreateServerAsync(CreateOn(server), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var machine = harness.Cluster.Find(100);
        Assert.NotNull(machine);
        Assert.Equal(2, machine.Cores);
        Assert.Equal("virtio=BC:24:11:00:00:01,bridge=vmbr1,tag=120,firewall=1", machine.Net0);
        Assert.Equal("ip=dhcp,ip6=auto", machine.IpConfig);
        Assert.Equal("1.1.1.1 9.9.9.9", machine.Nameserver);
        Assert.Equal("example.test", machine.SearchDomain);
    }

    /// <summary>A network setting Proxmox VE would not accept stops the create before anything is cloned.</summary>
    [Fact]
    public async Task Create_BadNetworkSetting_ThrowsBeforeAnyChange()
    {
        var harness = new ProviderHarness();
        var server = ServerWith(new Dictionary<string, string> { [ProxmoxConfigKeys.NetworkVlan] = "5000" });

        await Assert.ThrowsAsync<ProxmoxSettingException>(
            () => harness.Provider.CreateServerAsync(CreateOn(server), CancellationToken.None));

        Assert.Empty(harness.Cluster.ChangeLines);
    }

    /// <summary>A plan change sets the limits of the new plan once, and a repeat has nothing to do.</summary>
    [Fact]
    public async Task ChangePlan_NewLimits_AreSetOnceAndRepeatIsAlreadyApplied()
    {
        var harness = new ProviderHarness(LimitedPlans);
        harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var first = await harness.Provider.ChangePlanAsync(
            ProviderHarness.ChangePlan(100, "starter"),
            CancellationToken.None);
        var second = await harness.Provider.ChangePlanAsync(
            ProviderHarness.ChangePlan(100, "starter"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, second.Outcome);
        Assert.Equal(500, harness.Cluster.Find(100)?.CpuUnits);
    }

    /// <summary>The usage reports the traffic of the history and the allowance of the plan.</summary>
    [Fact]
    public async Task Usage_ReportsTrafficAndAllowance()
    {
        var harness = new ProviderHarness(LimitedPlans);
        harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        var machine = harness.Cluster.Find(100)!;
        machine.Traffic.Add((1000, 10, 10));
        machine.Traffic.Add((1100, 30, 20));
        machine.Traffic.Add((1200, null, null));

        var result = await harness.Provider.GetServerUsageAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(5000, result.Value?.BandwidthUsedBytes);
        Assert.Equal(100L * ProxmoxSizes.BytesPerGiB, result.Value?.BandwidthLimitBytes);
    }
}
