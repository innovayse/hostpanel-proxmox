namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

/// <summary>
/// The power state Proxmox VE reports for a virtual machine. The values start at 1 and 0 is not valid.
/// </summary>
internal enum ProxmoxPower
{
    /// <summary>The machine is running.</summary>
    Running = 1,

    /// <summary>The machine is powered off.</summary>
    Stopped = 2,

    /// <summary>
    /// Any other state the platform reports, for example paused or being prepared. Never treated as running or stopped.
    /// </summary>
    Other = 3,
}
