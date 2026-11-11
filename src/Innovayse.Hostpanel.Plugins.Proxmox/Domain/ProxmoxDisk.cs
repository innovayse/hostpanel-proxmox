namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>A disk of a virtual machine, as its configuration lists it.</summary>
/// <param name="Key">The configuration key of the disk, for example <c>scsi0</c>.</param>
/// <param name="SizeBytes">The size of the disk in bytes.</param>
internal sealed record ProxmoxDisk(string Key, long SizeBytes);
