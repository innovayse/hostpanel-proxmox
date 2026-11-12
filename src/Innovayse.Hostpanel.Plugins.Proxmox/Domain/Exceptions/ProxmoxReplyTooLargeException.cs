using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

/// <summary>
/// An answer of Proxmox VE is larger than the plugin is willing to read. The read stops at the limit, so a platform or
/// a device in between cannot make the plugin hold an answer of any size in memory. The message names the limit only.
/// </summary>
internal sealed class ProxmoxReplyTooLargeException : Exception
{
    /// <summary>The message text; the limit is the only part filled in.</summary>
    private const string MessageFormat = "A Proxmox VE answer is larger than the {0} bytes the plugin reads.";

    /// <summary>Initializes the exception.</summary>
    /// <param name="limitBytes">The limit that was passed.</param>
    public ProxmoxReplyTooLargeException(int limitBytes)
        : base(string.Format(CultureInfo.InvariantCulture, MessageFormat, limitBytes))
    {
    }
}
