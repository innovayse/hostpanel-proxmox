namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// Finds the boot disk of a virtual machine in its configuration, the one disk a plan's size applies to.
/// </summary>
internal static class ProxmoxBootDisk
{
    /// <summary>The configuration key that holds the boot order.</summary>
    private const string BootKey = "boot";

    /// <summary>The prefix of the device list inside the boot entry, as in <c>order=scsi0;net0</c>.</summary>
    private const string BootOrderPrefix = "order=";

    /// <summary>The older configuration key that names the boot disk alone.</summary>
    private const string LegacyBootKey = "bootdisk";

    /// <summary>The prefix of the size member of a disk entry.</summary>
    private const string SizePrefix = "size=";

    /// <summary>The member that marks a drive as an optical drive, which is never a boot disk.</summary>
    private const string OpticalMarker = "media=cdrom";

    /// <summary>The separator between the members of a configuration entry.</summary>
    private const char MemberSeparator = ',';

    /// <summary>The separator between the devices of a boot order.</summary>
    private const char DeviceSeparator = ';';

    /// <summary>The key prefix of a SCSI disk.</summary>
    private const string ScsiBus = "scsi";

    /// <summary>The key prefix of a VirtIO disk.</summary>
    private const string VirtioBus = "virtio";

    /// <summary>The key prefix of a SATA disk.</summary>
    private const string SataBus = "sata";

    /// <summary>The key prefix of an IDE disk.</summary>
    private const string IdeBus = "ide";

    /// <summary>The key prefixes of the disk buses a machine can boot from.</summary>
    private static readonly string[] DiskBuses = [ScsiBus, VirtioBus, SataBus, IdeBus];

    /// <summary>Finds the first disk in the boot order that has a size.</summary>
    /// <param name="configuration">The scalar members of the machine's configuration, by key.</param>
    /// <returns>
    /// The disk, or <see langword="null"/> when the configuration names no boot disk the plugin can read.
    /// </returns>
    public static ProxmoxDisk? Find(IReadOnlyDictionary<string, string> configuration)
    {
        foreach (var key in BootCandidates(configuration))
        {
            if (!IsDiskKey(key) || !configuration.TryGetValue(key, out var entry))
            {
                continue;
            }

            if (entry.Split(MemberSeparator).Contains(OpticalMarker, StringComparer.Ordinal))
            {
                continue;
            }

            var size = SizeOf(entry);
            if (size is { } bytes)
            {
                return new ProxmoxDisk(key, bytes);
            }
        }

        return null;
    }

    /// <summary>
    /// Lists the keys the machine boots from, in order: the boot order first, then the older single key.
    /// </summary>
    /// <param name="configuration">The scalar members of the machine's configuration, by key.</param>
    /// <returns>The candidate keys; not all of them are disks.</returns>
    private static IEnumerable<string> BootCandidates(IReadOnlyDictionary<string, string> configuration)
    {
        if (configuration.TryGetValue(BootKey, out var boot))
        {
            foreach (var member in boot.Split(MemberSeparator))
            {
                if (!member.StartsWith(BootOrderPrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (var device in member[BootOrderPrefix.Length..].Split(DeviceSeparator))
                {
                    yield return device;
                }
            }
        }

        if (configuration.TryGetValue(LegacyBootKey, out var legacy))
        {
            yield return legacy;
        }
    }

    /// <summary>Tells whether a configuration key names a disk, such as <c>scsi0</c> or <c>virtio1</c>.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> for a disk bus name followed by digits only.</returns>
    private static bool IsDiskKey(string key)
    {
        foreach (var bus in DiskBuses)
        {
            if (key.StartsWith(bus, StringComparison.Ordinal)
                && key.Length > bus.Length
                && key[bus.Length..].All(char.IsAsciiDigit))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads the size member of a disk entry such as <c>local-lvm:vm-101-disk-0,size=32G</c>.</summary>
    /// <param name="entry">The disk entry.</param>
    /// <returns>The size in bytes, or <see langword="null"/> when the entry has no readable size.</returns>
    private static long? SizeOf(string entry)
    {
        foreach (var member in entry.Split(MemberSeparator))
        {
            if (member.StartsWith(SizePrefix, StringComparison.Ordinal))
            {
                return ProxmoxSizes.ParseDiskSize(member[SizePrefix.Length..]);
            }
        }

        return null;
    }
}
