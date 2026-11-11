namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

/// <summary>
/// A task or a lock of Proxmox VE was still there when the bounded wait ran out. The operation is unfinished and the
/// host retries it, which is safe, and the retry carries on from where the platform is. The message names no machine
/// and no task.
/// </summary>
internal sealed class ProxmoxTimeoutException : TimeoutException
{
    /// <summary>The fixed message.</summary>
    private const string FixedMessage = "Proxmox VE did not finish in the time the plugin waits for.";

    /// <summary>Initializes the exception.</summary>
    public ProxmoxTimeoutException()
        : base(FixedMessage)
    {
    }
}
