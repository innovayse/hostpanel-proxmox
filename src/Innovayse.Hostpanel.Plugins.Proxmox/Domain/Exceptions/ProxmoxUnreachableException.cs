using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

/// <summary>
/// A call to Proxmox VE got no answer: the connection failed, was refused or timed out. The outcome of the call is
/// unknown, so the operation is unfinished and the host retries it. The transport's own text can name the host and the
/// port, so it is not kept: the message names the call and nothing else, and there is no inner exception.
/// </summary>
internal sealed class ProxmoxUnreachableException : Exception
{
    /// <summary>The message text; the name of the call is the only part filled in.</summary>
    private const string MessageFormat = "Proxmox VE {0} could not reach the cluster.";

    /// <summary>Initializes the exception.</summary>
    /// <param name="operation">The name of the call, from <c>ProxmoxOperations</c>.</param>
    public ProxmoxUnreachableException(string operation)
        : base(string.Format(CultureInfo.InvariantCulture, MessageFormat, operation))
    {
    }
}
