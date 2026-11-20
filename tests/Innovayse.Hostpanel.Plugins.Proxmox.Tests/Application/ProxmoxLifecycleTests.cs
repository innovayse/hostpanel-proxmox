using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Store;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>Terminate, plan change, root password and rebuild.</summary>
public sealed class ProxmoxLifecycleTests
{
    /// <summary>The log line of a rebuild that stopped for machine 100 of service 41.</summary>
    private const string IncompleteLine =
        "Proxmox VE rebuild of machine 100 for service 41 stopped after the delete began.";

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>A running server is shut down and then deleted, and the answer is a success.</summary>
    [Fact]
    public async Task Terminate_RunningServer_ShutsDownThenDeletes()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var result = await Harness.Provider.TerminateServerAsync(
            ProviderHarness.Terminate(100),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Null(Harness.Cluster.Find(100));
        Assert.Equal(
            new[] { "POST nodes/pve1/qemu/100/status/shutdown", "DELETE nodes/pve1/qemu/100" },
            Harness.Cluster.ChangeLines);
    }

    /// <summary>
    /// A machine that has the id but was made for another service is not the server: nothing is deleted and the answer
    /// is already done.
    /// </summary>
    [Fact]
    public async Task Terminate_MachineOfAnotherService_IsNotDeleted()
    {
        Harness.Cluster.AddServer(100, "web-01", 99);

        var result = await Harness.Provider.TerminateServerAsync(
            ProviderHarness.Terminate(100),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.NotNull(Harness.Cluster.Find(100));
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>A delete that cannot end (a task that fails) throws and never claims the server is gone.</summary>
    [Fact]
    public async Task Terminate_DeleteTaskFails_Throws()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        Harness.Cluster.FailTasks = true;

        await Assert.ThrowsAsync<ProxmoxTaskFailedException>(
            () => Harness.Provider.TerminateServerAsync(ProviderHarness.Terminate(100), CancellationToken.None));
    }

    /// <summary>
    /// A server in a state other than running or stopped cannot be shut down for the delete: the terminate is refused
    /// with the other reason, as the contract asks when the platform refuses and the server exists, and nothing is
    /// changed, so the host does not retry for ever.
    /// </summary>
    [Fact]
    public async Task Terminate_PausedServer_IsRefusedAsOtherAndNothingIsChanged()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId).Paused = true;

        var result = await Harness.Provider.TerminateServerAsync(
            ProviderHarness.Terminate(100),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.NotNull(Harness.Cluster.Find(100));
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>
    /// A plan with more processors and memory restarts a running server around the change, marks it with the restart
    /// mark in the plugin store while it is down and clears the mark when it runs again, with no tag written.
    /// </summary>
    [Fact]
    public async Task ChangePlan_RunningServer_ResizesAndRestarts()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var result = await Harness.Provider.ChangePlanAsync(
            ProviderHarness.ChangePlan(100, "business"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(2, machine.Cores);
        Assert.Equal(4096, machine.MemoryMiB);
        Assert.Equal(80, machine.DiskGiB);
        Assert.True(machine.Running);
        Assert.Equal(ProviderHarness.ManagedTag, machine.Tags);
        Assert.Equal(
            new[]
            {
                "PUT nodes/pve1/qemu/100/resize",
                "POST nodes/pve1/qemu/100/status/shutdown",
                "PUT nodes/pve1/qemu/100/config",
                "POST nodes/pve1/qemu/100/status/start",
            },
            Harness.Cluster.ChangeLines);
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
    }

    /// <summary>A server that was stopped before a plan change stays stopped and is never marked.</summary>
    [Fact]
    public async Task ChangePlan_StoppedServer_StaysStopped()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);

        var result = await Harness.Provider.ChangePlanAsync(
            ProviderHarness.ChangePlan(100, "business"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.False(machine.Running);
        Assert.Equal(ProviderHarness.ManagedTag, machine.Tags);
        Assert.Equal(2, machine.Cores);
        Assert.Equal(
            new[] { "PUT nodes/pve1/qemu/100/resize", "PUT nodes/pve1/qemu/100/config" },
            Harness.Cluster.ChangeLines);
    }

    /// <summary>
    /// A plan change whose start failed after the size was set leaves the machine stopped and marked. The retry finds
    /// the size right and the mark, starts the machine and removes the mark, instead of answering that nothing is left
    /// to do.
    /// </summary>
    [Fact]
    public async Task ChangePlan_StartFailsOnce_RetryStartsTheMachine()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.StatusWhen = request =>
            request.Path.EndsWith("/status/start", StringComparison.Ordinal) ? 500 : null;
        var plan = ProviderHarness.ChangePlan(100, "business");
        await Assert.ThrowsAsync<ProxmoxApiException>(
            () => Harness.Provider.ChangePlanAsync(plan, CancellationToken.None));
        Assert.False(machine.Running);
        Assert.Equal(ProviderHarness.ManagedTag, machine.Tags);
        Assert.True(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
        Harness.Cluster.StatusWhen = null;
        Harness.Cluster.Requests.Clear();

        var retry = await Harness.Provider.ChangePlanAsync(
            ProviderHarness.ChangePlan(100, "business"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, retry.Outcome);
        Assert.True(machine.Running);
        Assert.Equal(ProviderHarness.ManagedTag, machine.Tags);
        Assert.Equal(new[] { "POST nodes/pve1/qemu/100/status/start" }, Harness.Cluster.ChangeLines);
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
    }

    /// <summary>
    /// A client who stops the server after a plan change that stopped half way has the last word: the retry of the
    /// change does not start the server again.
    /// </summary>
    [Fact]
    public async Task ChangePlan_ClientStoppedAfterAHalfDoneChange_RetryDoesNotStartTheMachine()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.StatusWhen = request =>
            request.Path.EndsWith("/status/start", StringComparison.Ordinal) ? 500 : null;
        var plan = ProviderHarness.ChangePlan(100, "business");
        await Assert.ThrowsAsync<ProxmoxApiException>(
            () => Harness.Provider.ChangePlanAsync(plan, CancellationToken.None));
        Harness.Cluster.StatusWhen = null;
        await Harness.Provider.StopServerAsync(ProviderHarness.Account(100), CancellationToken.None);
        Harness.Cluster.Requests.Clear();

        var retry = await Harness.Provider.ChangePlanAsync(
            ProviderHarness.ChangePlan(100, "business"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, retry.Outcome);
        Assert.False(machine.Running);
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>
    /// A plan with a smaller disk changes processors and memory and leaves the disk, and the server then counts as on
    /// the plan.
    /// </summary>
    [Fact]
    public async Task ChangePlan_SmallerDisk_KeepsTheDisk()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.DiskGiB = 100;
        machine.Cores = 4;

        var first = await Harness.Provider.ChangePlanAsync(
            ProviderHarness.ChangePlan(100, "starter"),
            CancellationToken.None);
        var second = await Harness.Provider.ChangePlanAsync(
            ProviderHarness.ChangePlan(100, "starter"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, second.Outcome);
        Assert.Equal(100, machine.DiskGiB);
        Assert.Equal(1, machine.Cores);
    }

    /// <summary>An unknown plan is refused, and a suspended server cannot be changed.</summary>
    [Fact]
    public async Task ChangePlan_UnknownPlanAndSuspendedServer_AreRefused()
    {
        Harness.Cluster.AddServer(
            100,
            "web-01",
            ProviderHarness.ServiceId,
            running: false);
        await Harness.Marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);

        var unknown = await Harness.Provider.ChangePlanAsync(
            ProviderHarness.ChangePlan(100, "gold"),
            CancellationToken.None);
        var suspended = await Harness.Provider.ChangePlanAsync(
            ProviderHarness.ChangePlan(100, "business"),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.PackageUnknown, unknown.Reason);
        Assert.Equal(PanelRefusalReason.AccessDenied, suspended.Reason);
    }

    /// <summary>
    /// A new root password is set for the root user and a running server is restarted so it applies, marked with the
    /// restart mark in the plugin store while it is down; no password comes back.
    /// </summary>
    [Fact]
    public async Task ResetRootPassword_RunningServer_SetsItAndRestarts()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var result = await Harness.Provider.ResetRootPasswordAsync(
            new PanelChangePasswordContext(ProviderHarness.Server(), ProviderHarness.Service(100), "New-pass-5521"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Null(result.Value?.GeneratedPassword);
        Assert.Equal("New-pass-5521", machine.CloudInitPassword);
        Assert.Equal("root", machine.CloudInitUser);
        Assert.True(machine.Running);
        Assert.Equal(ProviderHarness.ManagedTag, machine.Tags);
        Assert.Equal(
            new[]
            {
                "POST nodes/pve1/qemu/100/status/shutdown",
                "PUT nodes/pve1/qemu/100/config",
                "POST nodes/pve1/qemu/100/status/start",
            },
            Harness.Cluster.ChangeLines);
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
    }

    /// <summary>
    /// A password reset whose start failed leaves the machine stopped and marked. The retry sets the password again,
    /// starts the machine and removes the mark.
    /// </summary>
    [Fact]
    public async Task ResetRootPassword_StartFailsOnce_RetryStartsTheMachine()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        var context = new PanelChangePasswordContext(
            ProviderHarness.Server(),
            ProviderHarness.Service(100),
            "New-pass-5521");
        Harness.Cluster.StatusWhen = request =>
            request.Path.EndsWith("/status/start", StringComparison.Ordinal) ? 500 : null;
        await Assert.ThrowsAsync<ProxmoxApiException>(
            () => Harness.Provider.ResetRootPasswordAsync(context, CancellationToken.None));
        Assert.False(machine.Running);
        Assert.True(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
        Harness.Cluster.StatusWhen = null;
        Harness.Cluster.Requests.Clear();

        var retry = await Harness.Provider.ResetRootPasswordAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, retry.Outcome);
        Assert.True(machine.Running);
        Assert.Equal(ProviderHarness.ManagedTag, machine.Tags);
        Assert.Equal("New-pass-5521", machine.CloudInitPassword);
        Assert.Equal(
            new[] { "PUT nodes/pve1/qemu/100/config", "POST nodes/pve1/qemu/100/status/start" },
            Harness.Cluster.ChangeLines);
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
    }

    /// <summary>A password with a line break is refused as rejected.</summary>
    [Fact]
    public async Task ResetRootPassword_WithLineBreak_IsRefusedAsPasswordRejected()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var result = await Harness.Provider.ResetRootPasswordAsync(
            new PanelChangePasswordContext(ProviderHarness.Server(), ProviderHarness.Service(100), "a\nb"),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.PasswordRejected, result.Reason);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>
    /// A rebuild deletes the machine and clones the template again under the same id and name, with the size it had,
    /// records the size and the name in the plugin store before the delete, and clears the record at the end.
    /// </summary>
    [Fact]
    public async Task Rebuild_RecreatesTheMachineWithTheSameIdNameAndSize()
    {
        Harness.Cluster.AddTemplate(9001, "ubuntu-24", diskGiB: 8);
        var old = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        old.Cores = 2;
        old.MemoryMiB = 2048;
        old.DiskGiB = 40;

        var result = await Harness.Provider.RebuildServerAsync(
            ProviderHarness.Rebuild(100, "9001"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Null(result.Value?.GeneratedPassword);
        var machine = Harness.Cluster.Find(100);
        Assert.NotNull(machine);
        Assert.NotSame(old, machine);
        Assert.Equal("web-01", machine.Name);
        Assert.Equal(2, machine.Cores);
        Assert.Equal(2048, machine.MemoryMiB);
        Assert.Equal(40, machine.DiskGiB);
        Assert.True(machine.Running);
        Assert.Equal(ProviderHarness.ManagedTag, machine.Tags);
        Assert.Equal(
            ProxmoxMarkers.Description(ProviderHarness.Installation, ProviderHarness.ServiceId),
            machine.Description);
        Assert.Null(await Harness.Marks.ReadRebuildAsync(100, CancellationToken.None));
    }

    /// <summary>
    /// A finished machine whose store still holds the intent of an earlier rebuild is deleted and cloned again, and the
    /// new machine gets the size it has now, not the size the old intent records.
    /// </summary>
    [Fact]
    public async Task Rebuild_FinishedMachineWithAStaleIntent_KeepsItsCurrentSize()
    {
        var old = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        old.Cores = 2;
        old.MemoryMiB = 2048;
        old.DiskGiB = 40;
        await Harness.Marks.RecordRebuildAsync(
            100,
            new ProxmoxRebuildIntent(new ProxmoxSizing(1, 512, ProxmoxSizes.BytesPerGiB), "stale-name"),
            CancellationToken.None);

        var result = await Harness.Provider.RebuildServerAsync(ProviderHarness.Rebuild(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var machine = Harness.Cluster.Find(100);
        Assert.NotNull(machine);
        Assert.NotSame(old, machine);
        Assert.Equal(2, machine.Cores);
        Assert.Equal(2048, machine.MemoryMiB);
        Assert.Equal(40, machine.DiskGiB);
        Assert.Equal("web-01", machine.Name);
        Assert.Null(await Harness.Marks.ReadRebuildAsync(100, CancellationToken.None));
    }

    /// <summary>
    /// An image the cluster does not hold is refused before anything is deleted, and a suspended server is refused too.
    /// </summary>
    [Fact]
    public async Task Rebuild_UnknownImageOrSuspendedServer_DeletesNothing()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.AddServer(101, "web-02", 42, running: false);
        await Harness.Marks.SetAsync(101, ProxmoxMark.Suspended, CancellationToken.None);

        var unknown = await Harness.Provider.RebuildServerAsync(
            ProviderHarness.Rebuild(100, "9999"),
            CancellationToken.None);
        var suspended = await Harness.Provider.RebuildServerAsync(
            new VirtualServerRebuildContext(
                ProviderHarness.Server(),
                new PanelService(42, "101"),
                "9000",
                ProviderHarness.RootPassword),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.ImageUnknown, unknown.Reason);
        Assert.Equal(PanelRefusalReason.AccessDenied, suspended.Reason);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>
    /// A rebuild whose clone fails after the delete ends as the typed incomplete exception, which is logged with the
    /// machine id and the service id. The old machine is gone, which is the window the README names as a limit.
    /// </summary>
    [Fact]
    public async Task Rebuild_CloneFailsAfterTheDelete_ThrowsIncompleteAndLogsIt()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.StatusWhen = request => request.Path.EndsWith("/clone", StringComparison.Ordinal) ? 500 : null;

        var exception = await Assert.ThrowsAsync<ProxmoxRebuildIncompleteException>(
            () => Harness.Provider.RebuildServerAsync(ProviderHarness.Rebuild(100), CancellationToken.None));

        Assert.IsType<ProxmoxApiException>(exception.InnerException);
        Assert.Equal(
            "The rebuild of machine 100 for service 41 stopped after the delete of the old machine began.",
            exception.Message);
        Assert.Contains(IncompleteLine, Harness.Log.Lines);
        Assert.Null(Harness.Cluster.Find(100));
    }

    /// <summary>
    /// A token that is refused in the middle of a rebuild, after the delete, is not a refusal: it throws as incomplete
    /// and keeps the rejection as the cause.
    /// </summary>
    /// <param name="status">The status of the refusal.</param>
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task Rebuild_TokenRefusedAfterTheDelete_ThrowsIncomplete(int status)
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.StatusWhen = request =>
            request.Path.EndsWith("/clone", StringComparison.Ordinal) ? status : null;

        var exception = await Assert.ThrowsAsync<ProxmoxRebuildIncompleteException>(
            () => Harness.Provider.RebuildServerAsync(ProviderHarness.Rebuild(100), CancellationToken.None));

        Assert.IsType<ProxmoxAccessDeniedException>(exception.InnerException);
    }

    /// <summary>
    /// A clone that is still running when the wait ends is the unfinished machine of the rebuild: the call throws as
    /// incomplete, the plugin store records the size and the name of the old one, and the retry carries that machine
    /// on to the end with that size, without a second delete or a second clone, and clears the record.
    /// </summary>
    [Fact]
    public async Task Rebuild_CloneTimesOut_RetryCarriesTheCloneOnWithTheRecordedSize()
    {
        Harness.Cluster.AddTemplate(9001, "ubuntu-24", diskGiB: 8);
        var old = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        old.Cores = 2;
        old.MemoryMiB = 2048;
        old.DiskGiB = 40;
        Harness.Cluster.HangingTaskKind = "qmclone";
        var exception = await Assert.ThrowsAsync<ProxmoxRebuildIncompleteException>(
            () => Harness.Provider.RebuildServerAsync(ProviderHarness.Rebuild(100, "9001"), CancellationToken.None));
        var unfinished = Harness.Cluster.Find(100);
        var recorded = await Harness.Marks.ReadRebuildAsync(100, CancellationToken.None);
        Harness.Cluster.HangingTaskKind = null;

        var retry = await Harness.Provider.RebuildServerAsync(
            ProviderHarness.Rebuild(100, "9001"),
            CancellationToken.None);

        Assert.IsType<ProxmoxTimeoutException>(exception.InnerException);
        Assert.NotNull(unfinished);
        Assert.Equal(
            new ProxmoxRebuildIntent(new ProxmoxSizing(2, 2048, 40 * ProxmoxSizes.BytesPerGiB), "web-01"),
            recorded);
        Assert.Null(await Harness.Marks.ReadRebuildAsync(100, CancellationToken.None));
        Assert.Equal(PanelOperationOutcome.Succeeded, retry.Outcome);
        Assert.Same(unfinished, Harness.Cluster.Find(100));
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/clone"));
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Delete, "/100"));
        Assert.Equal(2, unfinished.Cores);
        Assert.Equal(2048, unfinished.MemoryMiB);
        Assert.Equal(40, unfinished.DiskGiB);
        Assert.True(unfinished.Running);
        Assert.Equal(ProviderHarness.ManagedTag, unfinished.Tags);
    }

    /// <summary>
    /// A delete that is still running when the wait ends is inside the same protection as the clone: it throws as
    /// incomplete and is logged, and nothing is cloned.
    /// </summary>
    [Fact]
    public async Task Rebuild_DeleteTaskTimesOut_ThrowsIncompleteAndClonesNothing()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.HangingTaskKind = "qmdestroy";

        var exception = await Assert.ThrowsAsync<ProxmoxRebuildIncompleteException>(
            () => Harness.Provider.RebuildServerAsync(ProviderHarness.Rebuild(100), CancellationToken.None));

        Assert.IsType<ProxmoxTimeoutException>(exception.InnerException);
        Assert.Contains(IncompleteLine, Harness.Log.Lines);
        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Post, "/clone"));
    }

    /// <summary>
    /// A shutdown that does not end in time is not part of the protected work, because nothing has been deleted: the
    /// call throws the timeout and the machine is still there.
    /// </summary>
    [Fact]
    public async Task Rebuild_ShutdownTimesOut_ThrowsTheTimeoutAndDeletesNothing()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.HangingTaskKind = "qmshutdown";

        await Assert.ThrowsAsync<ProxmoxTimeoutException>(
            () => Harness.Provider.RebuildServerAsync(ProviderHarness.Rebuild(100), CancellationToken.None));

        Assert.NotNull(Harness.Cluster.Find(100));
        Assert.Equal(new[] { "POST nodes/pve1/qemu/100/status/shutdown" }, Harness.Cluster.ChangeLines);
    }

    /// <summary>
    /// A terminate clears every mark and the rebuild intent of the machine it deleted, so the keys do not pile up in
    /// the store, and leaves the keys of another machine alone.
    /// </summary>
    [Fact]
    public async Task Terminate_ClearsEveryKeyOfTheDeletedMachine()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        await Harness.Marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);
        await Harness.Marks.SetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None);
        await Harness.Marks.RecordRebuildAsync(
            100,
            new ProxmoxRebuildIntent(new ProxmoxSizing(1, 1024, ProxmoxSizes.BytesPerGiB), null),
            CancellationToken.None);
        await Harness.Marks.SetAsync(101, ProxmoxMark.Suspended, CancellationToken.None);

        var result = await Harness.Provider.TerminateServerAsync(
            ProviderHarness.Terminate(100),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.Suspended, CancellationToken.None));
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
        Assert.Null(await Harness.Marks.ReadRebuildAsync(100, CancellationToken.None));
        Assert.True(await Harness.Marks.IsSetAsync(101, ProxmoxMark.Suspended, CancellationToken.None));
    }

    /// <summary>
    /// A terminate of a machine that is gone already answers that it is done and clears the keys the plugin kept for
    /// the id, because the machine may have been removed on the platform by hand.
    /// </summary>
    [Fact]
    public async Task Terminate_MachineAlreadyGone_ClearsItsKeys()
    {
        await Harness.Marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);
        await Harness.Marks.RecordRebuildAsync(
            100,
            new ProxmoxRebuildIntent(new ProxmoxSizing(1, 1024, ProxmoxSizes.BytesPerGiB), null),
            CancellationToken.None);

        var result = await Harness.Provider.TerminateServerAsync(
            ProviderHarness.Terminate(100),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        var left = await Harness.Store.ListKeysAsync(string.Empty, PluginStoreLimits.MaxListLimit, CancellationToken.None);
        Assert.Equal(new[] { ProxmoxMarkKeys.Installation }, left);
    }

    /// <summary>
    /// A machine that has the id but belongs to another installation of Hostpanel on the same cluster is not the
    /// server, even for a service with the same id: nothing is deleted.
    /// </summary>
    [Fact]
    public async Task Terminate_MachineOfAnotherInstallation_IsNotDeleted()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.Description = ProxmoxMarkers.Description("0f1e2d3c4b5a6978", ProviderHarness.ServiceId);
        machine.Tags = ProxmoxMarkers.ManagedTag("0f1e2d3c4b5a6978");

        var result = await Harness.Provider.TerminateServerAsync(
            ProviderHarness.Terminate(100),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.NotNull(Harness.Cluster.Find(100));
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>
    /// The size and the name are in the plugin store before the old machine is deleted: a delete that fails leaves the
    /// record, so a retry has what it needs whatever the delete did.
    /// </summary>
    [Fact]
    public async Task Rebuild_DeleteFails_TheIntentIsAlreadyRecorded()
    {
        var old = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        old.Cores = 2;
        old.MemoryMiB = 2048;
        old.DiskGiB = 40;
        Harness.Cluster.StatusWhen = request => request.Method == HttpMethod.Delete ? 500 : null;

        await Assert.ThrowsAsync<ProxmoxRebuildIncompleteException>(
            () => Harness.Provider.RebuildServerAsync(ProviderHarness.Rebuild(100), CancellationToken.None));

        Assert.Equal(
            new ProxmoxRebuildIntent(new ProxmoxSizing(2, 2048, 40 * ProxmoxSizes.BytesPerGiB), "web-01"),
            await Harness.Marks.ReadRebuildAsync(100, CancellationToken.None));
    }

    /// <summary>
    /// A rebuild whose clone failed after the delete leaves nothing on the platform, and its retry still continues: it
    /// clones the template again with the size and the name the plugin store recorded, and clears the record.
    /// </summary>
    [Fact]
    public async Task Rebuild_CloneFailedAfterTheDelete_RetryClonesAgainFromTheStore()
    {
        var old = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        old.Cores = 2;
        old.MemoryMiB = 2048;
        old.DiskGiB = 40;
        Harness.Cluster.StatusWhen = request => request.Path.EndsWith("/clone", StringComparison.Ordinal) ? 500 : null;
        await Assert.ThrowsAsync<ProxmoxRebuildIncompleteException>(
            () => Harness.Provider.RebuildServerAsync(ProviderHarness.Rebuild(100), CancellationToken.None));
        Assert.Null(Harness.Cluster.Find(100));
        Harness.Cluster.StatusWhen = null;
        Harness.Cluster.Requests.Clear();

        var retry = await Harness.Provider.RebuildServerAsync(ProviderHarness.Rebuild(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, retry.Outcome);
        var machine = Harness.Cluster.Find(100);
        Assert.NotNull(machine);
        Assert.Equal("web-01", machine.Name);
        Assert.Equal(2, machine.Cores);
        Assert.Equal(2048, machine.MemoryMiB);
        Assert.Equal(40, machine.DiskGiB);
        Assert.True(machine.Running);
        Assert.Equal(ProviderHarness.ManagedTag, machine.Tags);
        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Delete, "/100"));
        Assert.Null(await Harness.Marks.ReadRebuildAsync(100, CancellationToken.None));
    }

    /// <summary>
    /// A retry that finds the machine gone and the image missing is refused as an unknown image and keeps the record,
    /// so a retry with a valid image still continues.
    /// </summary>
    [Fact]
    public async Task Rebuild_MachineGoneAndImageUnknown_RefusesAndKeepsTheIntent()
    {
        await Harness.Marks.RecordRebuildAsync(
            100,
            new ProxmoxRebuildIntent(new ProxmoxSizing(1, 1024, ProxmoxSizes.BytesPerGiB), "web-01"),
            CancellationToken.None);

        var result = await Harness.Provider.RebuildServerAsync(
            ProviderHarness.Rebuild(100, "9999"),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.ImageUnknown, result.Reason);
        Assert.NotNull(await Harness.Marks.ReadRebuildAsync(100, CancellationToken.None));
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>A machine that is gone with no record of a rebuild is not found, as before.</summary>
    [Fact]
    public async Task Rebuild_MachineGoneAndNoIntent_IsNotFound()
    {
        var result = await Harness.Provider.RebuildServerAsync(ProviderHarness.Rebuild(100), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
    }

    /// <summary>The cluster is listed once by a rebuild, not once for the machine and again for the image.</summary>
    [Fact]
    public async Task Rebuild_ListsTheClusterOnce()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        await Harness.Provider.RebuildServerAsync(ProviderHarness.Rebuild(100), CancellationToken.None);

        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Get, "cluster/resources"));
    }
}
