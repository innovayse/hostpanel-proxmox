using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Infrastructure;

/// <summary>
/// The factory that builds the client of a cluster: the one place the host's transport is used, and a server that
/// cannot be called is no client at all.
/// </summary>
public sealed class ProxmoxApiFactoryTests
{
    /// <summary>A usable server gets a client made by the transport for that very server.</summary>
    [Fact]
    public void Create_UsableServer_AsksTheTransportForAClientOfThatServer()
    {
        var transport = new FakePanelTransport(new FakeProxmox());
        var factory = new ProxmoxApiFactory(transport);
        var server = ProviderHarness.Server();

        var api = factory.Create(server);

        Assert.NotNull(api);
        Assert.Equal(1, transport.ClientsCreated);
        Assert.Equal(server, transport.LastServer);
    }

    /// <summary>A server with no token, or one that is not reached over HTTPS, is no client and asks for none.</summary>
    /// <param name="useSsl">Whether the saved server uses HTTPS.</param>
    /// <param name="secret">The saved token secret.</param>
    [Theory]
    [InlineData(false, "secret")]
    [InlineData(true, null)]
    [InlineData(true, "")]
    public void Create_ServerThatCannotBeCalled_IsNullAndCreatesNoClient(bool useSsl, string? secret)
    {
        var transport = new FakePanelTransport(new FakeProxmox());
        var factory = new ProxmoxApiFactory(transport);
        var server = ProviderHarness.Server() with { UseSsl = useSsl, ApiToken = secret };

        var api = factory.Create(server);

        Assert.Null(api);
        Assert.Equal(0, transport.ClientsCreated);
    }
}
