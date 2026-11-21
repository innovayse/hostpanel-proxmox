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
        Assert.True(PluginStoreKeys.IsValidKey(ProxmoxMarkKeys.ForRestoreIntent(int.MaxValue, int.MaxValue)));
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

    /// <summary>
    /// The key of a pending task is a valid store key, one per kind and per machine, and never a mark's key.
    /// </summary>
    [Fact]
    public void ForPending_IsAValidStoreKeyOfItsOwn()
    {
        var keys = new[]
        {
            ProxmoxMarkKeys.ForPending(7, 100, ProxmoxPendingKind.Restore),
            ProxmoxMarkKeys.ForPending(7, 100, ProxmoxPendingKind.Backup),
            ProxmoxMarkKeys.ForPending(7, 100, ProxmoxPendingKind.BackupSettled),
            ProxmoxMarkKeys.ForRestoreIntent(7, 100),
            ProxmoxMarkKeys.ForPending(7, 101, ProxmoxPendingKind.Restore),
            ProxmoxMarkKeys.ForPending(8, 100, ProxmoxPendingKind.Restore),
            ProxmoxMarkKeys.ForRebuild(7, 100),
            ProxmoxMarkKeys.For(7, 100, ProxmoxMark.Suspended),
        };

        Assert.Equal(keys.Length, keys.Distinct().Count());
        Assert.Equal("machine:7:100:restore", keys[0]);
        Assert.Equal("machine:7:100:backup", keys[1]);
        Assert.Equal("machine:7:100:backupsettled", keys[2]);
        Assert.Equal("machine:7:100:restoring", keys[3]);
        Assert.All(keys, key => Assert.True(PluginStoreKeys.IsValidKey(key)));
        foreach (var kind in Enum.GetValues<ProxmoxPendingKind>())
        {
            Assert.True(PluginStoreKeys.IsValidKey(ProxmoxMarkKeys.ForPending(int.MaxValue, int.MaxValue, kind)));
        }
    }

    /// <summary>A kind of work this code does not handle is refused, not given a key of its own.</summary>
    [Fact]
    public void ForPending_UnknownKind_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => ProxmoxMarkKeys.ForPending(7, 100, (ProxmoxPendingKind)99));
    }
}
