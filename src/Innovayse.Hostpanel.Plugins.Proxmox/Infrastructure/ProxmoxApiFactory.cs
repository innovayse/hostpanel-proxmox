using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure;

/// <summary>
/// Builds the client of a cluster from the host's transport. It is the one place that creates the HTTP client of an
/// operation, so the transport and the sending code stay out of the application layer.
/// </summary>
internal sealed class ProxmoxApiFactory : IProxmoxApiFactory
{
    /// <summary>The host's transport, the only way the plugin reaches a cluster.</summary>
    private readonly IPanelTransport _transport;

    /// <summary>
    /// Sends the requests and reads the bodies. Its deadlines are real time, never the clock of the waits, which a test
    /// steps.
    /// </summary>
    private readonly PluginHttp _pluginHttp = new(TimeProvider.System);

    /// <summary>Initializes the factory.</summary>
    /// <param name="transport">The host's transport, which creates the client every platform request is sent on.</param>
    public ProxmoxApiFactory(IPanelTransport transport)
    {
        _transport = transport;
    }

    /// <inheritdoc/>
    public IProxmoxApi? Create(PanelServerConnection server)
    {
        var endpoint = ProxmoxEndpoint.TryCreate(server);
        if (endpoint is null)
        {
            return null;
        }

        // The client is created for the server, so the operator's setting for a self signed certificate applies.
        return new ProxmoxApiClient(_transport.CreateClient(server), endpoint, _pluginHttp);
    }
}
