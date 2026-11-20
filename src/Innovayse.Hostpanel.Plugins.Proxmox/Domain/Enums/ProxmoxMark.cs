namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

/// <summary>
/// A fact about a machine that the plugin keeps in its store, set or absent. The values start at 1 and 0 is not valid.
/// </summary>
internal enum ProxmoxMark
{
    /// <summary>The host has the server suspended.</summary>
    Suspended = 1,

    /// <summary>
    /// A plan change or a password reset shut the machine down because it ran, and it has to be started again.
    /// </summary>
    RestartPending = 2,
}
