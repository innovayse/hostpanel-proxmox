namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

/// <summary>
/// A machine is in a state the plugin does not act on, such as paused or being moved, in the middle of an
/// operation that has to stop it. The operation is unfinished and the host retries it once the machine is running
/// or stopped again.
/// </summary>
internal sealed class ProxmoxMachineStateException : Exception
{
    /// <summary>The fixed message; it names no machine.</summary>
    private const string FixedMessage = "A machine is neither running nor stopped, so the plugin does not change it.";

    /// <summary>Initializes the exception.</summary>
    public ProxmoxMachineStateException()
        : base(FixedMessage)
    {
    }
}
