using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The backup of a machine as the storage lists it: whose it is.</summary>
public sealed class ProxmoxBackupTests
{
    /// <summary>The id of the volume backup of machine 100 that the tests use.</summary>
    private const string Volume = "store:backup/vzdump-qemu-100-2026_11_12-09_00_01.vma.zst";

    /// <summary>The machine id is read from the file name of the volume.</summary>
    /// <param name="volid">The volume id.</param>
    /// <param name="expected">The id of the machine, or <see langword="null"/> for none.</param>
    [Theory]
    [InlineData(Volume, 100)]
    [InlineData("store:backup/vzdump-qemu-4242.vma", 4242)]
    [InlineData("store:backup/vzdump-lxc-100-2026.tar", null)]
    [InlineData("store:backup/vzdump-qemu-12-2026.vma", null)]
    [InlineData("store:backup/vzdump-qemu--2026.vma", null)]
    [InlineData("store:backup/other.vma", null)]
    public void VmidOfVolume_ReadsTheMachineFromTheFileName(string volid, int? expected)
    {
        Assert.Equal(expected, ProxmoxBackup.VmidOfVolume(volid));
    }

    /// <summary>A backup is a machine's when its own id says so; one that names no machine is nobody's.</summary>
    [Fact]
    public void IsOf_IsTrueOnlyForTheMachineTheBackupNames()
    {
        Assert.True(new ProxmoxBackup(Volume, 100, null, null, null).IsOf(100));
        Assert.False(new ProxmoxBackup(Volume, 101, null, null, null).IsOf(100));
        Assert.False(new ProxmoxBackup(Volume, null, null, null, null).IsOf(100));
    }
}
