using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>One QEMU virtual machine or template, as the cluster's resource list shows it.</summary>
/// <param name="Vmid">The id of the machine in the cluster; the plugin's provisioning reference for it.</param>
/// <param name="Node">The cluster node the machine is on.</param>
/// <param name="Name">The name of the machine, or <see langword="null"/> when it has none.</param>
/// <param name="Power">The power state the platform reports.</param>
/// <param name="IsTemplate"><see langword="true"/> for a template, which is an image and never a server.</param>
/// <param name="Tags">The tag text of the machine, or <see langword="null"/> when the platform did not list it.</param>
/// <param name="Cores">
/// The number of virtual processors, or <see langword="null"/> when the platform did not say.
/// </param>
/// <param name="MemoryBytes">The memory in bytes, or <see langword="null"/> when the platform did not say.</param>
/// <param name="DiskBytes">
/// The size of the boot disk in bytes, or <see langword="null"/> when the platform did not say.
/// </param>
internal sealed record ProxmoxVm(
    int Vmid,
    string Node,
    string? Name,
    ProxmoxPower Power,
    bool IsTemplate,
    string? Tags,
    int? Cores,
    long? MemoryBytes,
    long? DiskBytes)
{
    /// <summary>Gets a value indicating whether the plugin made the machine and finished it.</summary>
    public bool IsManaged => ProxmoxMarkers.IsManaged(Tags);

    /// <summary>Gets a value indicating whether the machine carries the tag of a suspended server.</summary>
    public bool IsSuspended => ProxmoxMarkers.IsSuspended(Tags);
}
