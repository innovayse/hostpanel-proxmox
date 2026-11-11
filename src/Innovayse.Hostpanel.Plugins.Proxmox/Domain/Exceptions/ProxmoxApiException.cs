using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

/// <summary>
/// A call to Proxmox VE ended in a way that leaves the outcome unknown: it answered with an unexpected status, or with
/// something that is not its JSON API, or the token stopped being accepted after a change was already made. The message
/// names the call and the HTTP status and nothing else: no response body, no address, no token and no machine name.
/// </summary>
internal sealed class ProxmoxApiException : Exception
{
    /// <summary>The message text; the operation, the status and the problem are the only parts filled in.</summary>
    private const string MessageFormat = "Proxmox VE {0} failed with HTTP {1}: {2}.";

    /// <summary>Initializes the exception.</summary>
    /// <param name="operation">The name of the call, from <c>ProxmoxOperations</c>.</param>
    /// <param name="httpStatus">The HTTP status the platform answered.</param>
    /// <param name="problem">What was wrong with the answer, in words that carry no platform text.</param>
    public ProxmoxApiException(string operation, int httpStatus, string problem)
        : base(string.Format(CultureInfo.InvariantCulture, MessageFormat, operation, httpStatus, problem))
    {
    }
}
