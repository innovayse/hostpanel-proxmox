using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>
/// An operation whose task is still running when the wait runs out answers pending, because the platform accepted the
/// work, and the repeat finds the machine in the wanted state or locked; a task that failed still throws.
/// </summary>
public sealed class ProxmoxPendingTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>A start whose task outlives the wait is pending, and the repeat finds the server running.</summary>
    [Fact]
    public async Task Start_TaskOutlivesTheWait_IsPendingThenAlreadyApplied()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        Harness.Cluster.HangingTaskKind = "qmstart";

        var first = await Harness.Provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None);
        Harness.Cluster.HangingTaskKind = null;
        var repeat = await Harness.Provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, repeat.Outcome);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/status/start"));
    }

    /// <summary>A stop whose task outlives the wait is pending, and the repeat finds the server stopped.</summary>
    [Fact]
    public async Task Stop_TaskOutlivesTheWait_IsPendingThenAlreadyApplied()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.HangingTaskKind = "qmshutdown";

        var first = await Harness.Provider.StopServerAsync(ProviderHarness.Account(100), CancellationToken.None);
        Harness.Cluster.HangingTaskKind = null;
        var repeat = await Harness.Provider.StopServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, repeat.Outcome);
    }

    /// <summary>A restart whose task outlives the wait is pending.</summary>
    [Fact]
    public async Task Reboot_TaskOutlivesTheWait_IsPending()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.HangingTaskKind = "qmreboot";

        var result = await Harness.Provider.RebootServerAsync(ProviderHarness.Account(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, result.Outcome);
    }

    /// <summary>
    /// A suspend whose shutdown outlives the wait is pending with the mark set, and the repeat finds the server marked
    /// and stopped.
    /// </summary>
    [Fact]
    public async Task Suspend_ShutdownOutlivesTheWait_IsPendingThenAlreadyApplied()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.HangingTaskKind = "qmshutdown";

        var first = await Harness.Provider.SuspendServerAsync(ProviderHarness.Suspend(100), CancellationToken.None);
        Harness.Cluster.HangingTaskKind = null;
        var repeat = await Harness.Provider.SuspendServerAsync(ProviderHarness.Suspend(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, repeat.Outcome);
        Assert.True(await Harness.Marks.IsSetAsync(100, ProxmoxMark.Suspended, CancellationToken.None));
    }

    /// <summary>A terminate whose delete outlives the wait is pending, and the repeat finds the machine gone.</summary>
    [Fact]
    public async Task Terminate_DeleteOutlivesTheWait_IsPendingThenAlreadyApplied()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        Harness.Cluster.HangingTaskKind = "qmdestroy";

        var first = await Harness.Provider.TerminateServerAsync(ProviderHarness.Terminate(100), CancellationToken.None);
        Harness.Cluster.HangingTaskKind = null;
        var repeat = await Harness.Provider.TerminateServerAsync(
            ProviderHarness.Terminate(100),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, repeat.Outcome);
        Assert.Null(Harness.Cluster.Find(100));
    }

    /// <summary>
    /// A plan change whose shutdown outlives the wait is pending with the restart mark set, and the repeat makes the
    /// change and starts the server again.
    /// </summary>
    [Fact]
    public async Task ChangePlan_ShutdownOutlivesTheWait_IsPendingThenFinishes()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.HangingTaskKind = "qmshutdown";

        var first = await Harness.Provider.ChangePlanAsync(
            ProviderHarness.ChangePlan(100, "business"),
            CancellationToken.None);
        Harness.Cluster.HangingTaskKind = null;
        var repeat = await Harness.Provider.ChangePlanAsync(
            ProviderHarness.ChangePlan(100, "business"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Equal(PanelOperationOutcome.Succeeded, repeat.Outcome);
        Assert.Equal(2, machine.Cores);
        Assert.True(machine.Running);
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
    }

    /// <summary>A task that ends without success is not pending: the call throws and the host retries.</summary>
    [Fact]
    public async Task Start_TaskFailed_StillThrows()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        Harness.Cluster.FailTasks = true;

        await Assert.ThrowsAsync<ProxmoxTaskFailedException>(
            () => Harness.Provider.StartServerAsync(ProviderHarness.Account(100), CancellationToken.None));
    }
}
