namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>The part of a virtual machine's configuration the plugin reads.</summary>
/// <param name="Description">The description of the machine, or <see langword="null"/> when it has none.</param>
/// <param name="IsLocked">
/// <see langword="true"/> while the platform holds a lock on the machine, which it does during a clone, a backup or
/// a move.
/// </param>
/// <param name="Tags">The tag text of the machine, or <see langword="null"/> when it has none.</param>
/// <param name="Cores">
/// The number of virtual processors, or <see langword="null"/> when the configuration does not say.
/// </param>
/// <param name="MemoryMiB">The memory in MiB, or <see langword="null"/> when the configuration does not say.</param>
/// <param name="BootDisk">
/// The boot disk, or <see langword="null"/> when the configuration names none the plugin can read.
/// </param>
/// <param name="Net0">
/// The configuration text of the first network interface, or <see langword="null"/> when the machine has none.
/// </param>
/// <param name="BootDiskSpec">
/// The configuration text of the boot disk, or <see langword="null"/> when there is no boot disk.
/// </param>
/// <param name="CpuLimit">The processor time cap, in whole processors, or <see langword="null"/> when none is set.</param>
/// <param name="CpuUnits">The processor weight, or <see langword="null"/> when none is set.</param>
internal sealed record ProxmoxVmConfig(
    string? Description,
    bool IsLocked,
    string? Tags,
    int? Cores,
    int? MemoryMiB,
    ProxmoxDisk? BootDisk,
    string? Net0,
    string? BootDiskSpec = null,
    int? CpuLimit = null,
    int? CpuUnits = null);
