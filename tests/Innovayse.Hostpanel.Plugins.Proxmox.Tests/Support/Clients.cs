using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>
/// Builds the client of the plugin over a handler, the way the provider builds it over the host's client.
/// </summary>
internal static class Clients
{
    /// <summary>Builds a client for the sample server over a handler.</summary>
    /// <param name="handler">The handler the client talks to.</param>
    /// <returns>The client.</returns>
    public static ProxmoxApiClient Over(HttpMessageHandler handler)
    {
        var endpoint = ProxmoxEndpoint.TryCreate(ProviderHarness.Server());
        return new ProxmoxApiClient(
            new HttpClient(new RequestNamingHandler(handler), disposeHandler: false),
            endpoint ?? throw new InvalidOperationException("The sample server is usable."),
            new PluginHttp(TimeProvider.System));
    }
}
