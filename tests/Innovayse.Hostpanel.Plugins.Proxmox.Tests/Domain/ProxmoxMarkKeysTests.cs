using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The keys of the plugin store.</summary>
public sealed class ProxmoxMarkKeysTests
{
    /// <summary>Every key is one the host's store accepts, so a mistake shows here and not on a cluster.</summary>
    [Fact]
    public void Keys_AreValidStoreKeys()
    {
        Assert.True(PluginStoreKeys.IsValidKey(ProxmoxMarkKeys.Installation));
        Assert.True(PluginStoreKeys.IsValidKey(ProxmoxMarkKeys.ForRebuild(7, 100)));
        foreach (var mark in Enum.GetValues<ProxmoxMark>())
        {
            Assert.True(PluginStoreKeys.IsValidKey(ProxmoxMarkKeys.For(int.MaxValue, int.MaxValue, mark)));
        }
    }

    /// <summary>
    /// A key holds the server and the machine, so two clusters that have a machine with the same id never share a
    /// mark, and each mark and the rebuild intent have a key of their own.
    /// </summary>
    [Fact]
    public void Keys_DifferByServerMachineAndMark()
    {
        var keys = new[]
        {
            ProxmoxMarkKeys.For(7, 100, ProxmoxMark.Suspended),
            ProxmoxMarkKeys.For(7, 100, ProxmoxMark.RestartPending),
            ProxmoxMarkKeys.ForRebuild(7, 100),
            ProxmoxMarkKeys.For(8, 100, ProxmoxMark.Suspended),
            ProxmoxMarkKeys.For(7, 101, ProxmoxMark.Suspended),
        };

        Assert.Equal(keys.Length, keys.Distinct().Count());
        Assert.Equal("machine:7:100:suspended", keys[0]);
        Assert.Equal("machine:7:100:restart", keys[1]);
        Assert.Equal("machine:7:100:rebuild", keys[2]);
    }

    /// <summary>A mark value this code does not handle is refused, not given a key of its own.</summary>
    [Fact]
    public void For_UnknownMark_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => ProxmoxMarkKeys.For(7, 100, (ProxmoxMark)99));
    }
}
