using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

/// <summary>
/// A rebuild stopped after the old machine was deleted and before the new one was complete. Nothing is left under the
/// reference, so a retry of the rebuild answers not found and the service record needs repair; the exception is how
/// the host and the log learn that this is what happened. The message carries the machine id and the service id and
/// nothing else.
/// </summary>
internal sealed class ProxmoxRebuildIncompleteException : Exception
{
    /// <summary>The message text; the machine id and the service id are the only parts filled in.</summary>
    private const string MessageFormat =
        "The rebuild of machine {0} for service {1} stopped after the old machine was deleted.";

    /// <summary>Initializes the exception.</summary>
    /// <param name="vmid">The id of the machine that was deleted.</param>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <param name="inner">What stopped the rebuild.</param>
    public ProxmoxRebuildIncompleteException(int vmid, int serviceId, Exception inner)
        : base(string.Format(CultureInfo.InvariantCulture, MessageFormat, vmid, serviceId), inner)
    {
    }
}
