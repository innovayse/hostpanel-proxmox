namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>What the plugin asks Proxmox VE for when it makes a virtual machine from a template.</summary>
/// <param name="NewVmid">The id the new machine gets.</param>
/// <param name="Name">
/// The name of the new machine, which is also its host name, or <see langword="null"/> to leave the platform's default.
/// </param>
/// <param name="Description">
/// The description of the new machine; it carries the marker that tells the plugin's own machines from other ones.
/// </param>
/// <param name="Placement">Where the clone goes; every choice left to the platform when it is not given.</param>
internal sealed record ProxmoxCloneOrder(
    int NewVmid,
    string? Name,
    string Description,
    ProxmoxPlacement? Placement = null);
