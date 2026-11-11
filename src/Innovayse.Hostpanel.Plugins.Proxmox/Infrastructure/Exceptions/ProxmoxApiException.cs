namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Exceptions;

/// <summary>
/// A call to Proxmox VE ended in a way that leaves the outcome unknown: it answered with an unexpected status, or with
/// something that is not its JSON API. The message names the call and the HTTP status and nothing else: no response
/// body,
/// no address, no token and no machine name.
/// </summary>
public sealed class ProxmoxApiException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="operation">The name of the call, from <c>ProxmoxOperations</c>.</param>
    /// <param name="httpStatus">The HTTP status the platform answered.</param>
    /// <param name="problem">What was wrong with the answer, in words that carry no platform text.</param>
    public ProxmoxApiException(string operation, int httpStatus, string problem)
        : base($"Proxmox VE {operation} failed with HTTP {httpStatus}: {problem}.")
    {
    }
}
