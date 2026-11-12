using Hostpanel.Sdk.Plugins.Provisioning;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>
/// The fake of the host's transport: it hands the plugin a client that talks to the fake cluster and counts the clients
/// it created.
/// </summary>
internal sealed class FakePanelTransport : IPanelTransport
{
    /// <summary>The handler every client talks to.</summary>
    private readonly HttpMessageHandler _cluster;

    /// <summary>Initializes the transport.</summary>
    /// <param name="cluster">The handler every client talks to.</param>
    public FakePanelTransport(HttpMessageHandler cluster)
    {
        _cluster = cluster;
    }

    /// <summary>Gets the server the plugin last asked a client for, or <see langword="null"/> for none.</summary>
    public PanelServerConnection? LastServer { get; private set; }

    /// <summary>Gets how many clients the plugin asked for.</summary>
    public int ClientsCreated { get; private set; }

    /// <inheritdoc/>
    public HttpClient CreateClient()
    {
        ClientsCreated++;
        return new HttpClient(new RequestNamingHandler(_cluster), disposeHandler: false);
    }

    /// <inheritdoc/>
    public HttpClient CreateClient(PanelServerConnection server)
    {
        LastServer = server;
        return CreateClient();
    }
}
