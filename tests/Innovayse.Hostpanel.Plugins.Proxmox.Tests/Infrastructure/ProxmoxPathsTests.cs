using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Infrastructure;

/// <summary>The paths of the snapshot, backup and firewall calls.</summary>
public sealed class ProxmoxPathsTests
{
    /// <summary>The snapshot paths hang below the machine, and the name is escaped as one segment.</summary>
    [Fact]
    public void Snapshot_PathsHangBelowTheMachine()
    {
        Assert.Equal("nodes/pve1/qemu/100/snapshot", ProxmoxPaths.Snapshots("pve1", 100));
        Assert.Equal("nodes/pve1/qemu/100/snapshot/snap_one", ProxmoxPaths.Snapshot("pve1", 100, "snap_one"));
        Assert.Equal("nodes/pve1/qemu/100/snapshot/a%2Fb", ProxmoxPaths.Snapshot("pve1", 100, "a/b"));
        Assert.Equal("nodes/pve1/qemu/100/snapshot/snap_one/rollback", ProxmoxPaths.Rollback("pve1", 100, "snap_one"));
    }

    /// <summary>
    /// The backup paths hang below the node and the storage, and a volume id is escaped as one segment.
    /// </summary>
    [Fact]
    public void Backup_PathsHangBelowTheNodeAndTheStorage()
    {
        Assert.Equal("nodes/pve1/vzdump", ProxmoxPaths.VzDump("pve1"));
        Assert.Equal("nodes/pve1/qemu", ProxmoxPaths.NodeMachines("pve1"));
        Assert.Equal("nodes/pve1/storage/backups/content", ProxmoxPaths.StorageContent("pve1", "backups"));
        Assert.Equal(
            "nodes/pve1/storage/backups/content/backups%3Abackup%2Fvzdump-qemu-100.vma.zst",
            ProxmoxPaths.StorageVolume("pve1", "backups", "backups:backup/vzdump-qemu-100.vma.zst"));
    }

    /// <summary>The firewall paths hang below the machine, and a rule is named by its position.</summary>
    [Fact]
    public void Firewall_PathsHangBelowTheMachine()
    {
        Assert.Equal("nodes/pve1/qemu/100/firewall/options", ProxmoxPaths.FirewallOptions("pve1", 100));
        Assert.Equal("nodes/pve1/qemu/100/firewall/rules", ProxmoxPaths.FirewallRules("pve1", 100));
        Assert.Equal("nodes/pve1/qemu/100/firewall/rules/3", ProxmoxPaths.FirewallRule("pve1", 100, 3));
    }
}
