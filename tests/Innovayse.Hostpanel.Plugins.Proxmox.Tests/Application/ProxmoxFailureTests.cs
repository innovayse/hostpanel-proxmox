using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>
/// Fail closed: only a refused token is a refusal; every unknown or transient answer throws so the host retries.
/// </summary>
public sealed class ProxmoxFailureTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>
    /// A token the platform does not accept (401 or 403) is a refusal with the access reason, for a write and for a
    /// read, as long as nothing has been changed.
    /// </summary>
    /// <param name="status">The HTTP status.</param>
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task RefusedToken_IsAccessDenied(int status)
    {
        Harness.Cluster.ForcedStatus = status;

        var write = await Harness.Provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None);
        var read = await Harness.Provider.ListImagesAsync(new(ProviderHarness.Server()), CancellationToken.None);

        Assert.Equal(PanelRefusalReason.AccessDenied, write.Reason);
        Assert.Equal(PanelRefusalReason.AccessDenied, read.Reason);
    }

    /// <summary>
    /// A token that is rejected on the first change, with nothing changed before it, is still a refusal: the rejected
    /// write is not counted as a change.
    /// </summary>
    [Fact]
    public async Task RefusedToken_OnTheFirstWrite_IsStillARefusal()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        Harness.Cluster.StatusWhen = request => request.Method == HttpMethod.Post ? 403 : null;

        var result = await Harness.Provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
    }

    /// <summary>A server saved without a token or with a bad token id is refused without any call.</summary>
    [Fact]
    public async Task ServerWithoutUsableToken_IsAccessDeniedWithoutACall()
    {
        var noToken = ProviderHarness.Server() with { ApiToken = null };
        var badId = ProviderHarness.Server() with { Username = "root@pam" };

        var first = await Harness.Provider.StartServerAsync(
            new(noToken, ProviderHarness.Service(100)),
            CancellationToken.None);
        var second = await Harness.Provider.StartServerAsync(
            new(badId, ProviderHarness.Service(100)),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.AccessDenied, first.Reason);
        Assert.Equal(PanelRefusalReason.AccessDenied, second.Reason);
        Assert.Equal(0, Harness.Transport.ClientsCreated);
    }

    /// <summary>
    /// A server saved without SSL is never called, so the token cannot travel in clear text: the connection test says
    /// it is not configured, and an operation, which has no such reason, is refused with the access reason.
    /// </summary>
    [Fact]
    public async Task ServerWithoutSsl_IsNotConfiguredForTheTestAndAccessDeniedForAnOperation()
    {
        var plain = ProviderHarness.Server() with { UseSsl = false };

        var test = await Harness.Provider.TestServerConnectionAsync(
            new PanelTestConnectionContext(plain),
            CancellationToken.None);
        var start = await Harness.Provider.StartServerAsync(
            new(plain, ProviderHarness.Service(100)),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.NotConfigured, test.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, start.Reason);
        Assert.Equal(0, Harness.Transport.ClientsCreated);
    }

    /// <summary>A server error, a missing path and an unreachable cluster all throw; none becomes an outcome.</summary>
    /// <param name="status">The HTTP status.</param>
    [Theory]
    [InlineData(500)]
    [InlineData(404)]
    [InlineData(596)]
    public async Task UnexpectedStatus_Throws(int status)
    {
        Harness.Cluster.ForcedStatus = status;

        var exception = await Assert.ThrowsAsync<ProxmoxApiException>(
            () => Harness.Provider.StopServerAsync(ProviderHarness.Account(100), CancellationToken.None));

        Assert.Equal($"Proxmox VE ListMachines failed with HTTP {status}: unexpected status.", exception.Message);
    }

    /// <summary>
    /// A cluster that cannot be reached throws, and what the transport said, which names the host, is not in the
    /// exception.
    /// </summary>
    [Fact]
    public async Task UnreachableCluster_ThrowsWithoutTheHostName()
    {
        Harness.Cluster.Unreachable = true;

        var exception = await Assert.ThrowsAsync<ProxmoxUnreachableException>(
            () => Harness.Provider.TerminateServerAsync(ProviderHarness.Terminate(100), CancellationToken.None));

        Assert.Equal("Proxmox VE ListMachines could not reach the cluster.", exception.Message);
        Assert.DoesNotContain(ProviderHarness.Host, exception.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// An answer that is not JSON, or has no data, throws and the exception holds no part of the body.
    /// </summary>
    /// <param name="body">The body.</param>
    [Theory]
    [InlineData("<html>secret page</html>")]
    [InlineData("[1,2]")]
    [InlineData("{\"x\":1}")]
    public async Task AnswerThatIsNotTheApi_Throws(string body)
    {
        Harness.Cluster.ForcedBody = body;

        var exception = await Assert.ThrowsAsync<ProxmoxApiException>(
            () => Harness.Provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None));

        Assert.DoesNotContain("secret page", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>An entry of the resource list without an id is not guessed at: the call throws.</summary>
    [Fact]
    public async Task ResourceWithoutId_Throws()
    {
        Harness.Cluster.ForcedBody = "{\"data\":[{\"type\":\"qemu\",\"node\":\"pve1\"}]}";

        await Assert.ThrowsAsync<ProxmoxApiException>(
            () => Harness.Provider.ListImagesAsync(new(ProviderHarness.Server()), CancellationToken.None));
    }

    /// <summary>A cancelled call throws the cancellation and is not turned into an outcome.</summary>
    [Fact]
    public async Task CancelledCall_ThrowsOperationCanceled()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Harness.Provider.StartServerAsync(ProviderHarness.Account(100), source.Token));
    }

    /// <summary>
    /// A token rejected after the plugin set a mark in its store is not a refusal: the operation is half done, so it
    /// throws and the host retries, which finishes the suspension.
    /// </summary>
    [Fact]
    public async Task RefusedToken_AfterAMarkWasSet_ThrowsInsteadOfRefusing()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.StatusWhen = request => request.Method == HttpMethod.Post ? 403 : null;

        await Assert.ThrowsAsync<ProxmoxAccessDeniedException>(
            () => Harness.Provider.SuspendServerAsync(ProviderHarness.Suspend(100), CancellationToken.None));

        Assert.True(await Harness.Marks.IsSetAsync(100, ProxmoxMark.Suspended, CancellationToken.None));
    }
}
