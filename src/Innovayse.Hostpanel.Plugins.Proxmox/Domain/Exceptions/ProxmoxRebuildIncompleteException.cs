using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

/// <summary>
/// A rebuild stopped after the plugin began to delete the old machine and before the new one was complete. The old
/// machine may be gone, and the new one may be missing or unfinished. A retry carries on a new machine that exists but
/// is unfinished, with the size the rebuild recorded in its description; when no machine is left under the reference it
/// answers not found. The exception is how the host and the log learn that this is what happened. The message carries
/// the machine id and the service id and nothing else.
/// </summary>
internal sealed class ProxmoxRebuildIncompleteException : Exception
{
    /// <summary>The message text; the machine id and the service id are the only parts filled in.</summary>
    private const string MessageFormat =
        "The rebuild of machine {0} for service {1} stopped after the delete of the old machine began.";

    /// <summary>Initializes the exception.</summary>
    /// <param name="vmid">The id of the machine that was being deleted.</param>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <param name="inner">What stopped the rebuild.</param>
    public ProxmoxRebuildIncompleteException(int vmid, int serviceId, Exception inner)
        : base(string.Format(CultureInfo.InvariantCulture, MessageFormat, vmid, serviceId), inner)
    {
    }
}
