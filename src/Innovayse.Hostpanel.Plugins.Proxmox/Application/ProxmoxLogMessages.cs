namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// The message templates of the plugin's log lines. Each names ids and exception types only, never a name, a password,
/// a token, an address or a sentence of the platform.
/// </summary>
internal static class ProxmoxLogMessages
{
    /// <summary>A server was created.</summary>
    public const string Created = "Proxmox VE server {Vmid} created for service {ServiceId}.";

    /// <summary>A server was rebuilt.</summary>
    public const string Rebuilt = "Proxmox VE server {Vmid} of service {ServiceId} rebuilt.";

    /// <summary>A server was moved to another plan.</summary>
    public const string PlanChanged = "Proxmox VE server {Vmid} of service {ServiceId} moved to another plan.";

    /// <summary>A server got a new root password.</summary>
    public const string PasswordChanged = "Proxmox VE server {Vmid} of service {ServiceId} got a new root password.";

    /// <summary>A server was terminated.</summary>
    public const string Terminated = "Proxmox VE server {Vmid} of service {ServiceId} terminated.";

    /// <summary>A rebuild stopped after the delete of the old machine began.</summary>
    public const string RebuildIncomplete =
        "Proxmox VE rebuild of machine {Vmid} for service {ServiceId} stopped after the delete began.";

    /// <summary>A server was started.</summary>
    public const string Started = "Proxmox VE server {Vmid} of service {ServiceId} started.";

    /// <summary>A server was stopped.</summary>
    public const string Stopped = "Proxmox VE server {Vmid} of service {ServiceId} stopped.";

    /// <summary>A server was restarted.</summary>
    public const string Restarted = "Proxmox VE server {Vmid} of service {ServiceId} restarted.";

    /// <summary>A server was suspended.</summary>
    public const string Suspended = "Proxmox VE server {Vmid} of service {ServiceId} suspended.";

    /// <summary>A suspension was lifted.</summary>
    public const string Unsuspended = "Proxmox VE server {Vmid} of service {ServiceId} unsuspended.";

    /// <summary>A connection test failed; only the exception type is named.</summary>
    public const string ConnectionTestFailed =
        "Proxmox VE connection test failed for server {ServerId} ({ErrorType}).";

    /// <summary>The platform did not accept the token of a server.</summary>
    public const string TokenNotAccepted = "Proxmox VE did not accept the token of server {ServerId}.";

    /// <summary>A snapshot was taken.</summary>
    public const string SnapshotCreated = "Proxmox VE server {Vmid} of service {ServiceId} got a snapshot.";

    /// <summary>A snapshot was deleted.</summary>
    public const string SnapshotDeleted = "Proxmox VE server {Vmid} of service {ServiceId} lost a snapshot.";

    /// <summary>A server was returned to a snapshot or a backup.</summary>
    public const string Restored = "Proxmox VE server {Vmid} of service {ServiceId} restored.";

    /// <summary>A backup of a server was started.</summary>
    public const string BackupStarted = "Proxmox VE server {Vmid} of service {ServiceId} got a backup started.";

    /// <summary>A backup of a server was deleted.</summary>
    public const string BackupDeleted = "Proxmox VE server {Vmid} of service {ServiceId} lost a backup.";

    /// <summary>The firewall rules of a server were changed.</summary>
    public const string FirewallChanged = "Proxmox VE server {Vmid} of service {ServiceId} got new firewall rules.";
}
