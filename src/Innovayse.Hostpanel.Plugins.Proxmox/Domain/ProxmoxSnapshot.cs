namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>A snapshot of a virtual machine, as the platform lists it.</summary>
/// <param name="Name">The name of the snapshot, which is also its id.</param>
/// <param name="CreatedAt">When the platform made the snapshot, or <see langword="null"/> when it does not say.</param>
internal sealed record ProxmoxSnapshot(string Name, DateTimeOffset? CreatedAt);
