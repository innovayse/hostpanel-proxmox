namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>The numbers a Proxmox VE address is built from when the host saved nothing more specific.</summary>
public static class ProxmoxConnectionDefaults
{
    /// <summary>
    /// The port the Proxmox VE API answers on unless the administrator moved it; the host never guesses a port for a
    /// plugin.
    /// </summary>
    public const int Port = 8006;

    /// <summary>The lowest TCP port a server address may carry.</summary>
    public const int MinPort = 1;

    /// <summary>The highest TCP port a server address may carry.</summary>
    public const int MaxPort = 65535;
}
