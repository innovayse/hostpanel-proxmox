namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>A backup of a virtual machine, as the backup storage lists it.</summary>
/// <param name="Volid">The platform's id of the backup volume, such as <c>store:backup/vzdump-qemu-100-x</c>.</param>
/// <param name="Vmid">
/// The id of the machine the backup was taken of, from the entry itself or else from the volume id, or
/// <see langword="null"/> when neither says.
/// </param>
/// <param name="Notes">
/// The first line of the notes of the backup, which is where the plugin writes the name the host asked for, or
/// <see langword="null"/> when the backup has none.
/// </param>
/// <param name="CreatedAt">When the platform made the backup, or <see langword="null"/> when it does not say.</param>
/// <param name="SizeBytes">
/// The size of the backup in bytes, or <see langword="null"/> when the platform does not say.
/// </param>
internal sealed record ProxmoxBackup(string Volid, int? Vmid, string? Notes, DateTimeOffset? CreatedAt, long? SizeBytes)
{
    /// <summary>The start of the file name of a backup of a QEMU machine, up to the id of the machine.</summary>
    private const string VolumePrefix = "vzdump-qemu-";

    /// <summary>The character that ends the id of the machine in the file name of a backup.</summary>
    private const char VolumeSeparator = '-';

    /// <summary>Reads the id of the machine a backup was taken of from the id of its volume.</summary>
    /// <param name="volid">The id of the backup volume.</param>
    /// <returns>The id of the machine, or <see langword="null"/> when the volume id does not hold one.</returns>
    public static int? VmidOfVolume(string volid)
    {
        var start = volid.IndexOf(VolumePrefix, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        var from = start + VolumePrefix.Length;
        var end = volid.IndexOf(VolumeSeparator, from);
        var digits = end < 0 ? volid[from..] : volid[from..end];
        return ProxmoxVmIds.TryParse(digits, out var vmid) ? vmid : null;
    }

    /// <summary>Tells whether the backup was taken of a machine, by its own word and not by a listing filter.</summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns><see langword="true"/> when the backup names this machine; one that names none is not its.</returns>
    public bool IsOf(int vmid)
    {
        return Vmid == vmid;
    }
}
