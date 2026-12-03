using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The plan limits, the device text rules, the network settings and the traffic sum.</summary>
public sealed class ProxmoxLimitsDomainTests
{
    /// <summary>A plan line reads its optional limits.</summary>
    [Fact]
    public void Plan_ReadsLimits()
    {
        var plan = ProxmoxPlanCatalogue.Parse("a, 1, 1024, 20, cpulimit=2, traffic=50").Plans[0];

        Assert.Equal(new ProxmoxPlanLimits(CpuLimit: 2, TrafficGiB: 50), plan.EffectiveLimits);
        Assert.Equal(50L * ProxmoxSizes.BytesPerGiB, plan.EffectiveLimits.TrafficBytes);
        Assert.Equal(ProxmoxPlanLimits.None, ProxmoxPlanCatalogue.Parse("a, 1, 1, 1").Plans[0].EffectiveLimits);
    }

    /// <summary>An unknown, repeated or out of range limit is a mistake in the settings.</summary>
    /// <param name="text">The plan line.</param>
    [Theory]
    [InlineData("a, 1, 1, 1, speed=3")]
    [InlineData("a, 1, 1, 1, rate=1, rate=2")]
    [InlineData("a, 1, 1, 1, cpulimit=500")]
    [InlineData("a, 1, 1, 1, cpuunits=0")]
    [InlineData("a, 1, 1, 1, rate=x")]
    [InlineData("a, 1, 1, 1, rate")]
    public void Plan_BadLimit_Throws(string text)
    {
        Assert.Throws<ProxmoxSettingException>(() => ProxmoxPlanCatalogue.Parse(text));
    }

    /// <summary>A part is replaced in its place or added, and nothing else changes.</summary>
    [Fact]
    public void SpecText_SetsAKeyInPlace()
    {
        Assert.Equal("a=1,b=9,c=3", ProxmoxSpecText.Set("a=1,b=2,c=3", "b", "9"));
        Assert.Equal("a=1,b=2,c=3", ProxmoxSpecText.Set("a=1,b=2", "c", "3"));
        Assert.Equal("a=1,b=2", ProxmoxSpecText.Set("a=1,b=2", "b", "2"));
    }

    /// <summary>The caps of a plan are set on a disk and a cap it does not name is left alone.</summary>
    [Fact]
    public void DiskLimits_SetOnlyWhatThePlanNames()
    {
        Assert.Equal(
            "local:vm-1,size=8G,mbps_rd=5,mbps_wr=5",
            ProxmoxDiskLimits.With("local:vm-1,size=8G", new ProxmoxPlanLimits(DiskMBps: 5)));
        Assert.Equal("local:vm-1,size=8G", ProxmoxDiskLimits.With("local:vm-1,size=8G", ProxmoxPlanLimits.None));
    }

    /// <summary>The network settings are checked and make the interface text and cloud-init settings.</summary>
    [Fact]
    public void NetworkSettings_ReadAndApply()
    {
        var network = new ProxmoxNetworkSettings("vmbr2", "7", "false", "dhcp", "manual", "9.9.9.9", "a.test").Read();

        Assert.Equal("ip=dhcp,ip6=manual", network.IpConfig);
        Assert.Equal(
            "virtio=AA,bridge=vmbr2,firewall=0,tag=7,rate=3",
            ProxmoxNetworkInterface.With("virtio=AA,bridge=vmbr0,firewall=1", network, 3));
        Assert.Equal(ProxmoxNetwork.None, new ProxmoxNetworkSettings(null, " ", null, null, null, null, null).Read());
    }

    /// <summary>A value Proxmox VE would not accept is a mistake in the settings.</summary>
    /// <param name="bridge">The bridge.</param>
    /// <param name="vlan">The VLAN.</param>
    /// <param name="ipv4">The IPv4 setting.</param>
    /// <param name="nameserver">The name servers.</param>
    /// <param name="domain">The search domain.</param>
    [Theory]
    [InlineData("1bad", null, null, null, null)]
    [InlineData(null, "0", null, null, null)]
    [InlineData(null, null, "10.0.0.5/24", null, null)]
    [InlineData(null, null, null, "1.1.1.1 x", null)]
    [InlineData(null, null, null, "1.2.3.4 1.2.3.5 1.2.3.6 1.2.3.7", null)]
    [InlineData(null, null, null, null, "-bad.test")]
    public void NetworkSettings_Bad_Throw(string? bridge, string? vlan, string? ipv4, string? nameserver, string? domain)
    {
        Assert.Throws<ProxmoxSettingException>(
            () => new ProxmoxNetworkSettings(bridge, vlan, null, ipv4, null, nameserver, domain).Read());
    }

    /// <summary>The traffic is the rate of each sample over the time since the sample before it.</summary>
    [Fact]
    public void Traffic_SumsRatesOverTime()
    {
        var samples = new[]
        {
            new ProxmoxTrafficSample(200, 20),
            new ProxmoxTrafficSample(100, 99),
            new ProxmoxTrafficSample(300, null),
        };

        Assert.Equal(2000, ProxmoxTraffic.TotalBytes(samples));
        Assert.Null(ProxmoxTraffic.TotalBytes([]));
        Assert.Null(ProxmoxTraffic.TotalBytes([new ProxmoxTrafficSample(1, 5)]));
    }
}
