namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

/// <summary>Where an asynchronous Proxmox VE task is. The values start at 1 and 0 is not valid.</summary>
internal enum ProxmoxTaskState
{
    /// <summary>The task is still running.</summary>
    Running = 1,

    /// <summary>The task ended and reported success.</summary>
    Succeeded = 2,

    /// <summary>The task ended and did not report success.</summary>
    Failed = 3,
}
