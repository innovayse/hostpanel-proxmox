using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>The live figures Proxmox VE reports for one virtual machine.</summary>
/// <param name="Power">The power state.</param>
/// <param name="CpuFraction">
/// The processor load as a fraction of what the machine has, 0 to 1, or <see langword="null"/> when not reported.
/// </param>
/// <param name="MemoryUsedBytes">The memory in use, or <see langword="null"/> when not reported.</param>
/// <param name="MemoryLimitBytes">The memory the machine has, or <see langword="null"/> when not reported.</param>
/// <param name="DiskLimitBytes">The size of the boot disk, or <see langword="null"/> when not reported.</param>
internal sealed record ProxmoxVmStatus(
    ProxmoxPower Power,
    double? CpuFraction,
    long? MemoryUsedBytes,
    long? MemoryLimitBytes,
    long? DiskLimitBytes);
