using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>
/// The token secret and the root passwords never reach a log line, an exception message, a result or an address.
/// </summary>
public sealed class ProxmoxSecretsTests
{
    /// <summary>The password the reset test sends; synthetic.</summary>
    private const string NewPassword = "Another-secret-8841";

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>
    /// After a whole life of a server, no log line and no address holds a secret, and only the form bodies carry
    /// the passwords.
    /// </summary>
    [Fact]
    public async Task WholeLife_LeavesNoSecretInLogsOrAddresses()
    {
        var created = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);
        await Harness.Provider.ResetRootPasswordAsync(
            new PanelChangePasswordContext(ProviderHarness.Server(), ProviderHarness.Service(100), NewPassword),
            CancellationToken.None);
        await Harness.Provider.RebuildServerAsync(ProviderHarness.Rebuild(100), CancellationToken.None);
        Harness.Cluster.ForcedStatus = 403;
        await Harness.Provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        var text = string.Join('\n', Harness.Log.Lines) + created;
        foreach (var secret in new[] { ProviderHarness.TokenSecret, ProviderHarness.RootPassword, NewPassword })
        {
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
            Assert.All(
                Harness.Cluster.Requests,
                request => Assert.DoesNotContain(
                    Uri.EscapeDataString(secret),
                    request.Address,
                    StringComparison.Ordinal));
        }
    }

    /// <summary>Every request carries the token in the one header form Proxmox VE reads, and nowhere else.</summary>
    [Fact]
    public async Task EveryRequest_CarriesTheTokenHeader()
    {
        await Harness.Provider.ListImagesAsync(new(ProviderHarness.Server()), CancellationToken.None);

        var request = Assert.Single(Harness.Cluster.Requests);
        Assert.Equal($"PVEAPIToken={ProviderHarness.TokenId}={ProviderHarness.TokenSecret}", request.Authorization);
        Assert.Equal("https://pve.example.test:8006/api2/json/cluster/resources?type=vm", request.Address);
    }

    /// <summary>The exception of a failed call names the call and the status and nothing the caller sent.</summary>
    [Fact]
    public async Task FailedCall_ExceptionHoldsNoSecretAndNoAddress()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.StatusWhen = request => request.Form.ContainsKey("cipassword") ? 500 : null;
        var reset = new PanelChangePasswordContext(ProviderHarness.Server(), ProviderHarness.Service(100), NewPassword);

        var exception = await Record.ExceptionAsync(
            () => Harness.Provider.ResetRootPasswordAsync(reset, CancellationToken.None));

        var carrier = Assert.Single(Harness.Cluster.Requests, request => request.Form.ContainsKey("cipassword"));
        Assert.Equal(NewPassword, carrier.Form["cipassword"]);
        Assert.NotNull(exception);
        Assert.IsType<ProxmoxApiException>(exception);
        Assert.DoesNotContain(NewPassword, exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(ProviderHarness.TokenSecret, exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(ProviderHarness.Host, exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(NewPassword, string.Join('\n', Harness.Log.Lines), StringComparison.Ordinal);
    }
}
