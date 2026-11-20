using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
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
        Harness.Cluster.AddServer(101, "web-02", 42, running: false);
        await Harness.Marks.SetAsync(101, ProxmoxMark.Suspended, CancellationToken.None);

        var stopped = await Harness.Provider.RebootServerAsync(ProviderHarness.Account(100), CancellationToken.None);
        var suspended = await Harness.Provider.RebootServerAsync(
            new(ProviderHarness.Server(), new(42, "101")),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, stopped.Reason);
        Assert.Equal(PanelRefusalReason.AccessDenied, suspended.Reason);
    }

    /// <summary>Suspending a running server marks it in the plugin store and powers it off; the client then cannot start it.</summary>
    [Fact]
    public async Task Suspend_RunningServer_MarksAndStopsIt_AndStartIsRefused()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var suspended = await Harness.Provider.SuspendServerAsync(ProviderHarness.Suspend(100), CancellationToken.None);
        var start = await Harness.Provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, suspended.Outcome);
        Assert.False(machine.Running);
        Assert.True(await Harness.Marks.IsSetAsync(100, ProxmoxMark.Suspended, CancellationToken.None));
        Assert.Equal(ProviderHarness.ManagedTag, machine.Tags);
        Assert.DoesNotContain(Harness.Cluster.Changes, change => change.Path.EndsWith("/config", StringComparison.Ordinal));
        Assert.Equal(PanelRefusalReason.AccessDenied, start.Reason);
    }

    /// <summary>A suspend that stopped after the mark but before the power off is finished by its retry.</summary>
    [Fact]
    public async Task Suspend_MarkedButStillRunning_PowersOff()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        await Harness.Marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);

        var result = await Harness.Provider.SuspendServerAsync(ProviderHarness.Suspend(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.False(machine.Running);
        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Put, "/config"));
    }

    /// <summary>
    /// A stop of a server that a half done change left stopped and marked is final: the restart mark is cleared, no
    /// tag is written, and the answer is still that the server was stopped already.
    /// </summary>
    [Fact]
    public async Task Stop_StoppedServerWithRestartMark_ClearsTheMark()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        await Harness.Marks.SetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None);

        var result = await Harness.Provider.StopServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.False(machine.Running);
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>A stopped server with no restart mark is stopped again without a write to the platform.</summary>
    [Fact]
    public async Task Stop_StoppedServerWithoutRestartMark_ChangesNothing()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);

        var result = await Harness.Provider.StopServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>A server that runs and still carries the restart mark is stopped and loses the mark.</summary>
    [Fact]
    public async Task Stop_RunningServerWithRestartMark_StopsItAndClearsTheMark()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        await Harness.Marks.SetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None);

        var result = await Harness.Provider.StopServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.False(machine.Running);
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
    }

    /// <summary>A suspension of a server marked for a restart sets the suspension and clears the restart mark.</summary>
    [Fact]
    public async Task Suspend_ServerWithRestartMark_ReplacesTheMark()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        await Harness.Marks.SetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None);

        var result = await Harness.Provider.SuspendServerAsync(ProviderHarness.Suspend(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.False(machine.Running);
        Assert.True(await Harness.Marks.IsSetAsync(100, ProxmoxMark.Suspended, CancellationToken.None));
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>A server that is suspended and stopped but still marked for a restart loses the restart mark.</summary>
    [Fact]
    public async Task Suspend_SuspendedStoppedServerWithRestartMark_ClearsTheRestartMark()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        await Harness.Marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);
        await Harness.Marks.SetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None);

        var result = await Harness.Provider.SuspendServerAsync(ProviderHarness.Suspend(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.True(await Harness.Marks.IsSetAsync(100, ProxmoxMark.Suspended, CancellationToken.None));
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
    }

    /// <summary>
    /// Unsuspending clears the mark, leaves the tags of the machine as they are and does not power the server on.
    /// </summary>
    [Fact]
    public async Task Unsuspend_ClearsTheMarkLeavesTagsAndDoesNotStart()
    {
        var machine = Harness.Cluster.AddServer(
            100,
            "web-01",
            ProviderHarness.ServiceId,
            running: false,
            tags: "prod;" + ProviderHarness.ManagedTag);
        await Harness.Marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);

        var result = await Harness.Provider.UnsuspendServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.Suspended, CancellationToken.None));
        Assert.Equal("prod;" + ProviderHarness.ManagedTag, machine.Tags);
        Assert.False(machine.Running);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>
    /// Two servers saved for different clusters that have a machine with the same id keep their suspensions apart.
    /// </summary>
    [Fact]
    public async Task Suspend_MarkOfAnotherServer_DoesNotSuspendThisOne()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        await new Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Storage.ProxmoxMarkStore(
            Harness.Store,
            ProviderHarness.ServerId + 1).SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);

        var start = await Harness.Provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, start.Outcome);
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
