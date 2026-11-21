using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The one change the plugin makes to the text of a network interface: the firewall switch.</summary>
public sealed class ProxmoxNetworkInterfaceTests
{
    /// <summary>The firewall part is added once, at the end, and every other part stays as it is.</summary>
    [Fact]
    public void WithFirewall_NoFlag_AddsIt()
    {
        var result = ProxmoxNetworkInterface.WithFirewall("virtio=BC:24:11:00:00:01,bridge=vmbr0,tag=20");

        Assert.Equal("virtio=BC:24:11:00:00:01,bridge=vmbr0,tag=20,firewall=1", result);
    }

    /// <summary>A switch that is off is turned on in place, without moving the other parts.</summary>
    [Fact]
    public void WithFirewall_FlagOff_TurnsItOnInPlace()
    {
        var result = ProxmoxNetworkInterface.WithFirewall("virtio=BC:24:11:00:00:01,firewall=0,bridge=vmbr0");

        Assert.Equal("virtio=BC:24:11:00:00:01,firewall=1,bridge=vmbr0", result);
    }

    /// <summary>
    /// A switch that is on already leaves the text unchanged, which is how the caller sees nothing to do.
    /// </summary>
    [Fact]
    public void WithFirewall_FlagOn_IsUnchanged()
    {
        const string net = "virtio=BC:24:11:00:00:01,bridge=vmbr0,firewall=1";

        Assert.Equal(net, ProxmoxNetworkInterface.WithFirewall(net));
    }
}
