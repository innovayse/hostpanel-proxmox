namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>A virtual machine the plugin made, with the configuration read when it was found.</summary>
/// <param name="Vm">The machine as the cluster lists it.</param>
/// <param name="Config">The machine's configuration.</param>
public sealed record ProxmoxServer(ProxmoxVm Vm, ProxmoxVmConfig Config)
{
    /// <summary>
    /// Gets a value indicating whether the plugin finished making the machine, which is when it carries the managed
    /// tag.
    /// </summary>
    public bool IsReady => ProxmoxTags.Contains(Config.Tags, ProxmoxMarkers.ManagedTag);

    /// <summary>Gets a value indicating whether the host has the server suspended.</summary>
    public bool IsSuspended => ProxmoxTags.Contains(Config.Tags, ProxmoxMarkers.SuspendedTag);
}
