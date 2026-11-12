namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>The numbers a Proxmox VE address is built from when the host saved nothing more specific.</summary>
internal static class ProxmoxConnectionDefaults
{
    /// <summary>
    /// The port the Proxmox VE API answers on unless the administrator moved it; the host never guesses a port for
    /// a plugin.
    /// </summary>
    public const int Port = 8006;
}
