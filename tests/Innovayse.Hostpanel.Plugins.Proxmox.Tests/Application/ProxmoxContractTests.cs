using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>
/// The promises of <see cref="IVirtualServerPlugin"/> that the compiler cannot see, checked with the SDK's own
/// <see cref="VirtualServerContract"/> against a fake cluster that is strict about machine state.
/// </summary>
public sealed class ProxmoxContractTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>A repeated create makes one machine and answers the same reference every time.</summary>
    [Fact]
    public async Task Create_Repeated_CreatesOnceAndKeepsTheReference()
    {
        var first = await VirtualServerContract.AssertCreateIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.Create(),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal("100", first.Value?.ProvisioningRef);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/clone"));
    }

    /// <summary>A repeated start starts the machine once.</summary>
    [Fact]
    public async Task Start_Repeated_StartsOnce()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);

        var first = await VirtualServerContract.AssertStartIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.Account(100),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/status/start"));
    }

    /// <summary>A repeated stop stops the machine once.</summary>
    [Fact]
    public async Task Stop_Repeated_StopsOnce()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var first = await VirtualServerContract.AssertStopIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.Account(100),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/status/shutdown"));
    }

    /// <summary>
    /// A repeated suspend suspends once: the mark is kept in the plugin store and never written to the machine, and
    /// the machine is stopped once.
    /// </summary>
    [Fact]
    public async Task Suspend_Repeated_SuspendsOnce()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var first = await VirtualServerContract.AssertSuspendIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.Suspend(100),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/status/shutdown"));
        Assert.True(await Harness.Marks.IsSetAsync(100, ProxmoxMark.Suspended, CancellationToken.None));
        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Put, "/config"));
    }

    /// <summary>A repeated unsuspend lifts the suspension once.</summary>
    [Fact]
    public async Task Unsuspend_Repeated_UnsuspendsOnce()
    {
        Harness.Cluster.AddServer(
            100,
            "web-01",
            ProviderHarness.ServiceId,
            running: false);
        await Harness.Marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);

        var first = await VirtualServerContract.AssertUnsuspendIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.Account(100),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.Suspended, CancellationToken.None));
        Assert.Equal(ProviderHarness.ManagedTag, Harness.Cluster.Find(100)?.Tags);
        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Put, "/config"));
    }

    /// <summary>A repeated terminate deletes the machine once and then answers that it is already gone.</summary>
    [Fact]
    public async Task Terminate_Repeated_DeletesOnce()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var first = await VirtualServerContract.AssertTerminateIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.Terminate(100),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Null(Harness.Cluster.Find(100));
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Delete, "/100"));
    }

    /// <summary>A repeated plan change moves the machine once.</summary>
    [Fact]
    public async Task ChangePlan_Repeated_MovesOnce()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var first = await VirtualServerContract.AssertChangePlanIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.ChangePlan(100, "business"),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Put, "/resize"));
    }

    /// <summary>
    /// A machine the cluster does not hold is not found by every operation that can say so, and a terminate of it is
    /// already done.
    /// </summary>
    [Fact]
    public async Task UnknownServer_IsNotFoundEverywhere()
    {
        await VirtualServerContract.AssertUnknownServerIsNotFoundAsync(
            Harness.Provider,
            ProviderHarness.Account(555),
            new PanelPackage("starter"),
            "9000",
            CancellationToken.None);
    }

    /// <summary>The image and plan lists are well formed: every entry named, none twice.</summary>
    [Fact]
    public async Task Catalogue_IsWellFormed()
    {
        Harness.Cluster.AddTemplate(9001, "ubuntu-24");

        await VirtualServerContract.AssertCatalogIsWellFormedAsync(
            Harness.Provider,
            new VirtualServerCatalogContext(ProviderHarness.Server()),
            CancellationToken.None);
    }

    /// <summary>A suspended server is not started: the answer is a refusal with the access reason.</summary>
    [Fact]
    public async Task SuspendedServer_IsNotStarted()
    {
        Harness.Cluster.AddServer(
            100,
            "web-01",
            ProviderHarness.ServiceId,
            running: false);
        await Harness.Marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);

        await VirtualServerContract.AssertSuspendedServerIsNotStartedAsync(
            Harness.Provider,
            ProviderHarness.Account(100),
            CancellationToken.None);

        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Post, "/status/start"));
    }

    /// <summary>The usage of a known server is a value, and the console is not offered.</summary>
    [Fact]
    public async Task Reads_AnswerValues()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        await VirtualServerContract.AssertReadsAnswerValuesAsync(
            Harness.Provider,
            ProviderHarness.Account(100),
            CancellationToken.None);
    }

    /// <summary>Following the cursor lists every server exactly once, over several pages.</summary>
    [Fact]
    public async Task ListServers_FollowedToTheEnd_ListsEveryServerOnce()
    {
        for (var index = 0; index < 120; index++)
        {
            Harness.Cluster.AddServer(100 + index, $"web-{index:D3}", 1000 + index);
        }

        var servers = await VirtualServerContract.AssertListServersIsCompleteAsync(
            Harness.Provider,
            ProviderHarness.Server(),
            10,
            CancellationToken.None);

        Assert.Equal(120, servers.Count);
        Assert.Equal("100", servers[0].ProvisioningRef);
        Assert.Equal("219", servers[^1].ProvisioningRef);
    }

    /// <summary>
    /// The connection test answers for a reachable cluster, a refused token and a cluster nothing listens on.
    /// </summary>
    [Fact]
    public async Task TestConnection_AnswersForEveryKindOfCluster()
    {
        var reachable = await VirtualServerContract.AssertTestConnectionAnswersAsync(
            Harness.Provider,
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);
        Harness.Cluster.ForcedStatus = 401;
        var refused = await VirtualServerContract.AssertTestConnectionAnswersAsync(
            Harness.Provider,
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);
        Harness.Cluster.ForcedStatus = null;
        Harness.Cluster.Unreachable = true;
        var unreachable = await VirtualServerContract.AssertTestConnectionAnswersAsync(
            Harness.Provider,
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Connected, reachable.Outcome);
        Assert.Equal("8.2.4", reachable.Version);
        Assert.Equal(PanelConnectionOutcome.AuthenticationFailed, refused.Outcome);
        Assert.Equal(PanelConnectionOutcome.Unreachable, unreachable.Outcome);
    }

    /// <summary>No result and no context the plugin handles prints the token secret or the root password.</summary>
    [Fact]
    public async Task Results_HideTheSecrets()
    {
        var created = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        VirtualServerContract.AssertHidesSecrets(created, ProviderHarness.TokenSecret, ProviderHarness.RootPassword);
        VirtualServerContract.AssertHidesSecrets(
            ProviderHarness.Create(),
            ProviderHarness.TokenSecret,
            ProviderHarness.RootPassword);
        VirtualServerContract.AssertHidesSecrets(
            new ProxmoxConfigChange(CloudInitPassword: ProviderHarness.RootPassword),
            ProviderHarness.RootPassword);
    }
}
