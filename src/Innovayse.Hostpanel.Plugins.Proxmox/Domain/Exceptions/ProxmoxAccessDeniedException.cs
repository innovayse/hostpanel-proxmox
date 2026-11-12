namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

/// <summary>
/// Proxmox VE answered that the token is not accepted or not allowed to do what was asked (HTTP 401 or 403). It is the
/// one answer of the platform that can be a clear, final refusal: the entry point turns it into an outcome when the
/// operation has changed nothing yet, and lets it end the operation as unfinished when it has. The message carries no
/// address, no user and no token.
/// </summary>
internal sealed class ProxmoxAccessDeniedException : Exception
{
    /// <summary>The fixed message; it names nothing the caller sent.</summary>
    private const string FixedMessage = "Proxmox VE did not accept the token for this call.";

    /// <summary>Initializes the exception.</summary>
    public ProxmoxAccessDeniedException()
        : base(FixedMessage)
    {
    }
}
