using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Infrastructure;

/// <summary>
/// The contract checks of the SDK for the client the plugin works with: it does not follow a redirect, and a self
/// signed certificate is trusted for the one server the operator allowed and nowhere else. They run against a double
/// of the host's transport, because the host's own address guard may refuse a loopback address. The last test checks
/// that the plugin asks for the client of the server it talks to.
/// </summary>
public sealed class ProxmoxTransportContractTests
{
    /// <summary>The id of the server whose operator setting is on.</summary>
    private const int AllowedServerId = 7;

    /// <summary>The id of the server whose operator setting is off.</summary>
    private const int OtherServerId = 8;

    /// <summary>Builds a server at the self signed listener.</summary>
    /// <param name="serverId">The id of the server.</param>
    /// <param name="port">The port of the listener.</param>
    /// <returns>The server.</returns>
    private static PanelServerConnection ServerAt(int serverId, int port)
    {
        return new PanelServerConnection(
            serverId,
            "listener",
            SelfSignedListener.HostName,
            SelfSignedListener.LoopbackAddress,
            port,
            true,
            null,
            null,
            null);
    }

    /// <summary>The client of the transport returns a redirect as it is and makes no second request.</summary>
    [Fact]
    public async Task Client_DoesNotFollowARedirect()
    {
        var transport = new SelfSigningPanelTransport();

        await PluginHttpContract.AssertRedirectIsNotFollowedAsync(transport.CreateClient);
    }

    /// <summary>A server whose setting is off does not get a client that accepts a self signed certificate.</summary>
    [Fact]
    public async Task SelfSigned_IsRefusedByDefault()
    {
        await using var listener = SelfSignedListener.Start();
        var transport = new SelfSigningPanelTransport(AllowedServerId);

        await PanelTransportContract.AssertSelfSignedIsRefusedByDefaultAsync(
            transport,
            ServerAt(OtherServerId, listener.Port));
    }

    /// <summary>A server whose setting is on gets a client that accepts the certificate for that server only.</summary>
    [Fact]
    public async Task SelfSigned_IsAcceptedForTheServerOnly()
    {
        await using var listener = SelfSignedListener.Start();
        var transport = new SelfSigningPanelTransport(AllowedServerId);

        await PanelTransportContract.AssertSelfSignedIsAcceptedForTheServerOnlyAsync(
            transport,
            ServerAt(AllowedServerId, listener.Port));
    }

    /// <summary>
    /// The client of a call is created for the server being talked to, so the operator's setting for a self signed
    /// certificate of that server applies.
    /// </summary>
    [Fact]
    public async Task Request_CreatesTheClientForTheServer()
    {
        var harness = new ProviderHarness();
        harness.Cluster.AddServer(100, "web-01", 1, running: false);

        await harness.Provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.NotNull(harness.Transport.LastServer);
        Assert.Equal(ProviderHarness.Server().ServerId, harness.Transport.LastServer.ServerId);
    }
}
