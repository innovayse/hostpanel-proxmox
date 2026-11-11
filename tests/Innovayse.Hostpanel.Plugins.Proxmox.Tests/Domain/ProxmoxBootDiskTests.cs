using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>Finding the boot disk in a configuration.</summary>
public sealed class ProxmoxBootDiskTests
{
    /// <summary>
    /// The first disk of the boot order that has a size is the boot disk; optical drives and other devices are skipped.
    /// </summary>
    [Fact]
    public void Find_BootOrder_PicksTheFirstSizedDisk()
    {
        var configuration = new Dictionary<string, string>
        {
            ["boot"] = "order=ide2;net0;virtio1;scsi0",
            ["ide2"] = "local:iso/a.iso,media=cdrom,size=400M",
            ["virtio1"] = "local-lvm:vm-1-disk-1,iothread=1,size=64G",
            ["scsi0"] = "local-lvm:vm-1-disk-0,size=32G",
        };

        Assert.Equal(new ProxmoxDisk("virtio1", 64L * ProxmoxSizes.BytesPerGiB), ProxmoxBootDisk.Find(configuration));
    }

    /// <summary>The older single boot disk key is read when there is no boot order.</summary>
    [Fact]
    public void Find_LegacyBootDisk_IsRead()
    {
        var configuration = new Dictionary<string, string> { ["bootdisk"] = "sata0", ["sata0"] = "x:y,size=8G" };

        Assert.Equal(new ProxmoxDisk("sata0", 8L * ProxmoxSizes.BytesPerGiB), ProxmoxBootDisk.Find(configuration));
    }

    /// <summary>
    /// A configuration that names no disk, or a disk without a size, gives no boot disk, and nothing is guessed.
    /// </summary>
    [Fact]
    public void Find_NothingReadable_IsNull()
    {
        Assert.Null(ProxmoxBootDisk.Find(new Dictionary<string, string>()));
        Assert.Null(ProxmoxBootDisk.Find(new Dictionary<string, string> { ["scsi0"] = "x:y,size=8G" }));
        Assert.Null(
            ProxmoxBootDisk.Find(new Dictionary<string, string> { ["boot"] = "order=scsi0", ["scsi0"] = "x:y" }));
        Assert.Null(
            ProxmoxBootDisk.Find(new Dictionary<string, string> { ["boot"] = "order=scsi", ["scsi"] = "x:y,size=8G" }));
    }

    /// <summary>A member that only starts like the optical marker does not make a drive an optical one.</summary>
    [Fact]
    public void Find_MemberThatOnlyResemblesTheOpticalMarker_IsStillADisk()
    {
        var configuration = new Dictionary<string, string>
        {
            ["boot"] = "order=scsi0",
            ["scsi0"] = "x:y,tag=media=cdrom-like,size=8G",
        };

        Assert.Equal(new ProxmoxDisk("scsi0", 8L * ProxmoxSizes.BytesPerGiB), ProxmoxBootDisk.Find(configuration));
    }
}
