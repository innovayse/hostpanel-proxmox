using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>The read only operations: images, plans, usage, console, listing and the connection test.</summary>
public sealed class ProxmoxReportsTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Gets the catalogue context of the sample server.</summary>
    private static VirtualServerCatalogContext Catalogue => new(ProviderHarness.Server());

    /// <summary>
    /// The images are the templates, in id order, named by their name; machines and containers are not images.
    /// </summary>
    [Fact]
    public async Task ListImages_ListsTemplatesOnly()
    {
        Harness.Cluster.AddTemplate(8000, "ubuntu-24");
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var result = await Harness.Provider.ListImagesAsync(Catalogue, CancellationToken.None);

        Assert.Equal(
            new[] { new VirtualServerImage("8000", "ubuntu-24"), new VirtualServerImage("9000", "debian-12") },
            result.Value?.ToArray());
    }

    /// <summary>
    /// The plans are the operator's setting, in order, with sizes in bytes, and no call is made to the cluster.
    /// </summary>
    [Fact]
    public async Task ListPlans_ReadsTheSettingWithoutCallingTheCluster()
    {
        var result = await Harness.Provider.ListPlansAsync(Catalogue, CancellationToken.None);

        Assert.Equal(
            new[]
            {
                new VirtualServerPlan("starter", 1, 1024L * 1024 * 1024, 20L * 1024 * 1024 * 1024),
                new VirtualServerPlan("business", 2, 4096L * 1024 * 1024, 80L * 1024 * 1024 * 1024),
            },
            result.Value?.ToArray());
        Assert.Empty(Harness.Cluster.Requests);
    }

    /// <summary>A plans setting with a bad line throws instead of listing half a catalogue.</summary>
    [Fact]
    public async Task ListPlans_MalformedSetting_Throws()
    {
        var harness = new ProviderHarness("starter, 1, 1024");

        await Assert.ThrowsAsync<FormatException>(
            () => harness.Provider.ListPlansAsync(Catalogue, CancellationToken.None));
    }

    /// <summary>The console is not offered, and no call is made to the cluster.</summary>
    [Fact]
    public async Task CreateConsoleSession_IsNotSupported()
    {
        var result = await Harness.Provider.CreateConsoleSessionAsync(
            ProviderHarness.Account(100),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotSupported, result.Outcome);
        Assert.Empty(Harness.Cluster.Requests);
    }

    /// <summary>
    /// The usage reports the state, the load as a percentage and the memory and disk limits, and leaves out what the
    /// platform does not keep.
    /// </summary>
    [Fact]
    public async Task Usage_RunningServer_ReportsTheFigures()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var result = await Harness.Provider.GetServerUsageAsync(ProviderHarness.Account(100), CancellationToken.None);

        var usage = result.Value;
        Assert.NotNull(usage);
        Assert.Equal(VirtualServerPowerState.Running, usage.State);
        Assert.Equal(25.0, usage.CpuPercent);
        Assert.Equal(512L * 1024 * 1024, usage.MemoryUsedBytes);
        Assert.Equal(1024L * 1024 * 1024, usage.MemoryLimitBytes);
        Assert.Equal(20L * 1024 * 1024 * 1024, usage.DiskLimitBytes);
        Assert.Null(usage.DiskUsedBytes);
        Assert.Null(usage.BandwidthUsedBytes);
        Assert.Equal(ProviderHarness.Now, usage.ReadAt);
    }

    /// <summary>A suspended server reports as suspended and a locked one as being provisioned.</summary>
    [Fact]
    public async Task Usage_SuspendedAndLockedServers_ReportTheirState()
    {
        Harness.Cluster.AddServer(
            100,
            "web-01",
            ProviderHarness.ServiceId,
            running: false,
            tags: "hostpanel;hostpanel-suspended");
        Harness.Cluster.AddServer(101, "web-02", 42).Lock = "clone";
        Harness.Cluster.Find(101)!.LockReadsLeft = 100;

        var suspended = await Harness.Provider.GetServerUsageAsync(
            ProviderHarness.Account(100),
            CancellationToken.None);
        var locked = await Harness.Provider.GetServerUsageAsync(
            new(ProviderHarness.Server(), new(42, "101")),
            CancellationToken.None);

        Assert.Equal(VirtualServerPowerState.Suspended, suspended.Value?.State);
        Assert.Equal(VirtualServerPowerState.Provisioning, locked.Value?.State);
    }

    /// <summary>
    /// The listing names the plan a server is on when exactly one plan fits it, shows suspension, and skips templates
    /// and containers.
    /// </summary>
    [Fact]
    public async Task ListServers_ReportsStatusAndPlan()
    {
        Harness.Cluster.AddServer(100, "web-01", 1);
        Harness.Cluster.AddServer(101, "web-02", 2, running: false, tags: "hostpanel;hostpanel-suspended").Cores = 3;

        var page = await Harness.Provider.ListServersAsync(
            new PanelListAccountsContext(ProviderHarness.Server(), null),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, page.Outcome);
        Assert.Null(page.NextCursor);
        Assert.Equal(
            new[]
            {
                new PanelAccount("100", "web-01", PanelAccountStatus.Active, "starter", null),
                new PanelAccount("101", "web-02", PanelAccountStatus.Suspended, null, null),
            },
            page.Accounts.ToArray());
    }

    /// <summary>A cursor that is not a machine id is refused.</summary>
    [Fact]
    public async Task ListServers_BadCursor_IsRefused()
    {
        var page = await Harness.Provider.ListServersAsync(
            new PanelListAccountsContext(ProviderHarness.Server(), "x"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, page.Outcome);
    }

    /// <summary>The connection test reports the version and the number of servers, and counts no template.</summary>
    [Fact]
    public async Task TestConnection_Connected_ReportsVersionAndServerCount()
    {
        Harness.Cluster.AddServer(100, "web-01", 1);

        var result = await Harness.Provider.TestServerConnectionAsync(
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Connected, result.Outcome);
        Assert.Equal("8.2.4", result.Version);
        Assert.Equal(1, result.AccountCount);
    }

    /// <summary>A server saved without a token is reported as not configured, and nothing is sent.</summary>
    [Fact]
    public async Task TestConnection_NoToken_IsNotConfigured()
    {
        var server = ProviderHarness.Server() with { ApiToken = null };

        var result = await Harness.Provider.TestServerConnectionAsync(
            new PanelTestConnectionContext(server),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.NotConfigured, result.Outcome);
        Assert.Equal(0, Harness.Transport.ClientsCreated);
    }

    /// <summary>An answer that is not the platform's JSON is reported as unreachable, not as connected.</summary>
    [Fact]
    public async Task TestConnection_AnswerThatIsNotTheApi_IsUnreachable()
    {
        Harness.Cluster.ForcedBody = "<html>login</html>";

        var result = await Harness.Provider.TestServerConnectionAsync(
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
    }
}
