namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

/// <summary>
/// A Proxmox VE task ended without reporting success. What went wrong is not known (the platform's task log is text
/// that may
/// echo what the caller sent), so the operation is unfinished and the host retries it. The message carries nothing of
/// the task.
/// </summary>
public sealed class ProxmoxTaskFailedException : Exception
{
    /// <summary>The fixed message; it names no task, no machine and no log line.</summary>
    private const string FixedMessage = "A Proxmox VE task ended without success.";

    /// <summary>Initializes the exception.</summary>
    public ProxmoxTaskFailedException()
        : base(FixedMessage)
    {
    }
}
