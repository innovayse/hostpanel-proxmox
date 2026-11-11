namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>The size a virtual machine is given: what a plan states and what a rebuild keeps.</summary>
/// <param name="Cores">The number of virtual processors.</param>
/// <param name="MemoryMiB">The memory in MiB.</param>
/// <param name="DiskBytes">The size of the boot disk in bytes; a disk only ever grows.</param>
internal sealed record ProxmoxSizing(int Cores, int MemoryMiB, long DiskBytes);
