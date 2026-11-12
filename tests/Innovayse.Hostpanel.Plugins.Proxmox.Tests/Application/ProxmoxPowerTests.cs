using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>The power operations and the suspension that Proxmox VE does not have of its own.</summary>
public sealed class ProxmoxPowerTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>A stopped server is started, and the answer is a success.</summary>
    [Fact]
    public async Task Start_StoppedServer_StartsIt()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);

        var result = await Harness.Provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.True(machine.Running);
    }

    /// <summary>
    /// The reference is the machine id only when the machine was made for this service: a machine another service owns
    /// is not found.
    /// </summary>
    [Fact]
    public async Task Start_MachineOfAnotherService_IsNotFoundAndNotTouched()
    {
        Harness.Cluster.AddServer(100, "web-01", 99, running: false);

        var result = await Harness.Provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>A reference that is not a machine id is not found, without a call to the cluster.</summary>
    [Fact]
    public async Task Start_ReferenceThatIsNotAnId_IsNotFound()
    {
        var context = ProviderHarness.Account(100) with { Service = new(ProviderHarness.ServiceId, "web-01") };

        var result = await Harness.Provider.StartServerAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
        Assert.Empty(Harness.Cluster.Requests);
    }

    /// <summary>Restarting a running server restarts it every time, as the contract says.</summary>
    [Fact]
    public async Task Reboot_RunningServer_RestartsEachTime()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var first = await Harness.Provider.RebootServerAsync(ProviderHarness.Account(100), CancellationToken.None);
        var second = await Harness.Provider.RebootServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(PanelOperationOutcome.Succeeded, second.Outcome);
        Assert.Equal(2, Harness.Cluster.Count(HttpMethod.Post, "/status/reboot"));
    }

    /// <summary>
    /// A server that is not running is refused a restart, and a suspended one is refused with the access reason.
    /// </summary>
    [Fact]
    public async Task Reboot_StoppedAndSuspendedServers_AreRefused()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        Harness.Cluster.AddServer(101, "web-02", 42, running: false, tags: "hostpanel;hostpanel-suspended");

        var stopped = await Harness.Provider.RebootServerAsync(ProviderHarness.Account(100), CancellationToken.None);
        var suspended = await Harness.Provider.RebootServerAsync(
            new(ProviderHarness.Server(), new(42, "101")),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, stopped.Reason);
        Assert.Equal(PanelRefusalReason.AccessDenied, suspended.Reason);
    }

    /// <summary>Suspending a running server tags it and powers it off; the client then cannot start it.</summary>
    [Fact]
    public async Task Suspend_RunningServer_TagsAndStopsIt_AndStartIsRefused()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var suspended = await Harness.Provider.SuspendServerAsync(ProviderHarness.Suspend(100), CancellationToken.None);
        var start = await Harness.Provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, suspended.Outcome);
        Assert.False(machine.Running);
        Assert.Equal("hostpanel;hostpanel-suspended", machine.Tags);
        Assert.Equal(PanelRefusalReason.AccessDenied, start.Reason);
    }

    /// <summary>A suspend that stopped after the tag but before the power off is finished by its retry.</summary>
    [Fact]
    public async Task Suspend_TaggedButStillRunning_PowersOff()
    {
        var machine = Harness.Cluster.AddServer(
            100,
            "web-01",
            ProviderHarness.ServiceId,
            tags: "hostpanel;hostpanel-suspended");

        var result = await Harness.Provider.SuspendServerAsync(ProviderHarness.Suspend(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.False(machine.Running);
        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Put, "/config"));
    }

    /// <summary>
    /// A stop of a server that a half done change left stopped and marked is final: the mark is removed, other tags are
    /// kept, and the answer is still that the server was stopped already.
    /// </summary>
    [Fact]
    public async Task Stop_StoppedServerWithRestartTag_RemovesTheTag()
    {
        var machine = Harness.Cluster.AddServer(
            100,
            "web-01",
            ProviderHarness.ServiceId,
            running: false,
            tags: "prod;hostpanel;hostpanel-restart");

        var result = await Harness.Provider.StopServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.False(machine.Running);
        Assert.Equal("prod;hostpanel", machine.Tags);
    }

    /// <summary>A stopped server with no restart tag is stopped again without a write to its configuration.</summary>
    [Fact]
    public async Task Stop_StoppedServerWithoutRestartTag_ChangesNothing()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);

        var result = await Harness.Provider.StopServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>A server that runs and still carries the restart mark is stopped and loses the mark.</summary>
    [Fact]
    public async Task Stop_RunningServerWithRestartTag_StopsItAndRemovesTheTag()
    {
        var machine = Harness.Cluster.AddServer(
            100,
            "web-01",
            ProviderHarness.ServiceId,
            tags: "hostpanel;hostpanel-restart");

        var result = await Harness.Provider.StopServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.False(machine.Running);
        Assert.Equal("hostpanel", machine.Tags);
    }

    /// <summary>A suspension of a server marked for a restart swaps the mark for the suspension in one write.</summary>
    [Fact]
    public async Task Suspend_ServerWithRestartTag_ReplacesTheTagInOneWrite()
    {
        var machine = Harness.Cluster.AddServer(
            100,
            "web-01",
            ProviderHarness.ServiceId,
            running: false,
            tags: "hostpanel;hostpanel-restart");

        var result = await Harness.Provider.SuspendServerAsync(ProviderHarness.Suspend(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.False(machine.Running);
        Assert.Equal("hostpanel;hostpanel-suspended", machine.Tags);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Put, "/config"));
    }

    /// <summary>A server that is suspended and stopped but still marked for a restart loses the restart mark.</summary>
    [Fact]
    public async Task Suspend_SuspendedStoppedServerWithRestartTag_RemovesTheRestartTag()
    {
        var machine = Harness.Cluster.AddServer(
            100,
            "web-01",
            ProviderHarness.ServiceId,
            running: false,
            tags: "hostpanel;hostpanel-suspended;hostpanel-restart");

        var result = await Harness.Provider.SuspendServerAsync(ProviderHarness.Suspend(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal("hostpanel;hostpanel-suspended", machine.Tags);
    }

    /// <summary>Unsuspending lifts the tag and does not power the server on; other tags are kept.</summary>
    [Fact]
    public async Task Unsuspend_KeepsOtherTagsAndDoesNotStart()
    {
        var machine = Harness.Cluster.AddServer(
            100,
            "web-01",
            ProviderHarness.ServiceId,
            running: false,
            tags: "prod;hostpanel;hostpanel-suspended");

        var result = await Harness.Provider.UnsuspendServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal("prod;hostpanel", machine.Tags);
        Assert.False(machine.Running);
    }

    /// <summary>
    /// When the only tag is removed the platform is told to delete the setting, since it takes no empty tag text.
    /// </summary>
    [Fact]
    public async Task Unsuspend_LastTag_DeletesTheSetting()
    {
        var machine = Harness.Cluster.AddServer(
            100,
            "web-01",
            ProviderHarness.ServiceId,
            running: false,
            tags: "hostpanel-suspended");

        await Harness.Provider.UnsuspendServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Null(machine.Tags);
        Assert.Equal("tags", Harness.Cluster.Changes.Single().Form["delete"]);
    }

    /// <summary>
    /// A server in a state other than running or stopped is refused with the other reason by start, stop and suspend.
    /// </summary>
    [Fact]
    public async Task PausedServer_IsRefusedByStartStopAndSuspend()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId).Paused = true;

        var start = await Harness.Provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None);
        var stop = await Harness.Provider.StopServerAsync(ProviderHarness.Account(100), CancellationToken.None);
        var reboot = await Harness.Provider.RebootServerAsync(ProviderHarness.Account(100), CancellationToken.None);
        var suspend = await Harness.Provider.SuspendServerAsync(ProviderHarness.Suspend(100), CancellationToken.None);

        Assert.All(
            new[] { start, stop, reboot, suspend },
            result => Assert.Equal(PanelRefusalReason.Other, result.Reason));
        Assert.Empty(Harness.Cluster.Changes);
    }
}
