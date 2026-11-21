using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Infrastructure;

/// <summary>Where a saved server is reached and how the token is presented.</summary>
public sealed class ProxmoxEndpointTests
{
    /// <summary>A server on the default port over HTTPS gets the 8006 address of the JSON API.</summary>
    [Fact]
    public void TryCreate_DefaultPort_BuildsTheApiAddress()
    {
        var endpoint = ProxmoxEndpoint.TryCreate(ProviderHarness.Server());

        Assert.NotNull(endpoint);
        Assert.Equal("https://pve.example.test:8006/api2/json/", endpoint.BaseAddress.ToString());
    }

    /// <summary>A saved port is honoured.</summary>
    [Fact]
    public void TryCreate_SavedPort_IsHonoured()
    {
        var endpoint = ProxmoxEndpoint.TryCreate(ProviderHarness.Server() with { Port = 8443 });

        Assert.Equal("https://pve.example.test:8443/api2/json/", endpoint?.BaseAddress.ToString());
    }

    /// <summary>An IPv6 literal, bracketed or not, is written in brackets in the address.</summary>
    /// <param name="host">The saved host name.</param>
    [Theory]
    [InlineData("2001:db8::1")]
    [InlineData("[2001:db8::1]")]
    public void TryCreate_Ipv6Literal_IsBracketed(string host)
    {
        var endpoint = ProxmoxEndpoint.TryCreate(ProviderHarness.Server() with { Hostname = host });

        Assert.Equal("https://[2001:db8::1]:8006/api2/json/", endpoint?.BaseAddress.ToString());
    }

    /// <summary>A server saved without SSL gets no endpoint, because the token would travel in clear text.</summary>
    [Fact]
    public void TryCreate_PlainHttp_GivesNoEndpoint()
    {
        Assert.Null(ProxmoxEndpoint.TryCreate(ProviderHarness.Server() with { UseSsl = false }));
    }

    /// <summary>
    /// A server that cannot be called gives no endpoint: no token, a token id that is not user, realm and name, a
    /// header-breaking secret, a bad host or a bad port.
    /// </summary>
    /// <param name="username">The saved user name.</param>
    /// <param name="secret">The saved secret.</param>
    /// <param name="host">The host name.</param>
    /// <param name="port">The port.</param>
    [Theory]
    [InlineData(null, "secret", "pve.example.test", null)]
    [InlineData("hostpanel@pve!panel", null, "pve.example.test", null)]
    [InlineData("hostpanel@pve!panel", "", "pve.example.test", null)]
    [InlineData("root@pam", "secret", "pve.example.test", null)]
    [InlineData("hostpanel!panel@pve", "secret", "pve.example.test", null)]
    [InlineData("hostpanel@pve!", "secret", "pve.example.test", null)]
    [InlineData("host panel@pve!panel", "secret", "pve.example.test", null)]
    [InlineData("hostpanel@pve!pa=nel", "secret", "pve.example.test", null)]
    [InlineData("hostpanel@pve!panel", "sec\r\nret", "pve.example.test", null)]
    [InlineData("hostpanel@pve!panel", "secret", "", null)]
    [InlineData("hostpanel@pve!panel", "secret", "bad host", null)]
    [InlineData("hostpanel@pve!panel", "secret", "pve.example.test/api", null)]
    [InlineData("hostpanel@pve!panel", "secret", "admin@pve.example.test", null)]
    [InlineData("hostpanel@pve!panel", "secret", "pve.example.test", 0)]
    [InlineData("hostpanel@pve!panel", "secret", "pve.example.test", 70000)]
    public void TryCreate_UnusableServer_GivesNoEndpoint(string? username, string? secret, string host, int? port)
    {
        var server = ProviderHarness.Server() with
        {
            Username = username,
            ApiToken = secret,
            Hostname = host,
            Port = port,
        };

        Assert.Null(ProxmoxEndpoint.TryCreate(server));
    }

    /// <summary>The printed form of the endpoint never shows the secret.</summary>
    [Fact]
    public void ToString_HidesTheSecret()
    {
        var endpoint = ProxmoxEndpoint.TryCreate(ProviderHarness.Server());

        Assert.NotNull(endpoint);
        Assert.DoesNotContain(ProviderHarness.TokenSecret, endpoint.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// The header is the scheme, the token id and the secret joined by equals signs, which is how Proxmox VE reads it.
    /// </summary>
    [Fact]
    public void Authorize_SetsTheTokenHeader()
    {
        var endpoint = ProxmoxEndpoint.TryCreate(ProviderHarness.Server());
        using var message = new HttpRequestMessage(HttpMethod.Get, "https://pve.example.test:8006/");

        endpoint?.Authorize(message);

        Assert.Equal(
            $"PVEAPIToken={ProviderHarness.TokenId}={ProviderHarness.TokenSecret}",
            Assert.Single(message.Headers.GetValues("Authorization")));
    }

    /// <summary>A query is escaped, and an empty query adds no question mark.</summary>
    [Fact]
    public void BuildUri_EscapesTheQuery()
    {
        var endpoint = ProxmoxEndpoint.TryCreate(ProviderHarness.Server());

        var with = endpoint?.BuildUri("cluster/resources", [new KeyValuePair<string, string>("type", "a b")]);
        var without = endpoint?.BuildUri("version", []);

        Assert.Equal("https://pve.example.test:8006/api2/json/cluster/resources?type=a%20b", with?.AbsoluteUri);
        Assert.Equal("https://pve.example.test:8006/api2/json/version", without?.AbsoluteUri);
    }
}
