using System.Net.Security;
using Hostpanel.Sdk.Plugins.Provisioning;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>
/// A test double of the host's transport that behaves the way the contract of
/// <see cref="IPanelTransport.CreateClient(PanelServerConnection)"/> describes: no client follows a redirect, and a
/// self signed certificate is trusted only for the host name and port of a server the operator allowed.
/// </summary>
internal sealed class SelfSigningPanelTransport : IPanelTransport
{
    /// <summary>The ids of the servers the operator allowed a self signed certificate for.</summary>
    private readonly HashSet<int> _allowed;

    /// <summary>Initializes the transport.</summary>
    /// <param name="allowedServerIds">The ids of the servers the operator allowed a self signed certificate.</param>
    public SelfSigningPanelTransport(params int[] allowedServerIds)
    {
        _allowed = [.. allowedServerIds];
    }

    /// <inheritdoc/>
    public HttpClient CreateClient()
    {
        return Build(_ => false);
    }

    /// <inheritdoc/>
    public HttpClient CreateClient(PanelServerConnection server)
    {
        // The allowance is for one host name and port: the certificate of any other address is still refused.
        return _allowed.Contains(server.ServerId)
            ? Build(uri => uri.Host == server.Hostname && uri.Port == server.Port)
            : CreateClient();
    }

    /// <summary>Builds a client that does not follow redirects and trusts the addresses the filter allows.</summary>
    /// <param name="trusted">Tells whether the address of a request may use a self signed certificate.</param>
    /// <returns>The client.</returns>
    private static HttpClient Build(Func<Uri, bool> trusted)
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = (message, _, _, errors) =>
                errors == SslPolicyErrors.None || (message.RequestUri is { } uri && trusted(uri)),
        };
        return new HttpClient(handler);
    }
}
