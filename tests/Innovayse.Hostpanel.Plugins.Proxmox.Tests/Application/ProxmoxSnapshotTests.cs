using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>The snapshots of a server: list, take, delete and return to one.</summary>
public sealed class ProxmoxSnapshotTests
{
    /// <summary>The name every test snapshot has.</summary>
    private const string Snapshot = "before_upgrade";

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>
    /// The listing holds the snapshots with their name as id, and not the live state the platform lists.
    /// </summary>
    [Fact]
    public async Task List_SkipsTheLiveStateAndIsWellFormed()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.Snapshots.Add(new FakeSnapshot(Snapshot, ProviderHarness.Now));

        var snapshots = await VirtualServerContract.AssertSnapshotsAreWellFormedAsync(
            Harness.Provider,
            ProviderHarness.Account(100),
            CancellationToken.None);

        var point = Assert.Single(snapshots);
        Assert.Equal(Snapshot, point.Id);
        Assert.Equal(Snapshot, point.Name);
        Assert.NotNull(point.CreatedAt);
        Assert.Null(point.SizeBytes);
    }

    /// <summary>A server the cluster does not hold has no snapshots to list: it is not found.</summary>
    [Fact]
    public async Task List_UnknownServer_IsNotFound()
    {
        var result = await Harness.Provider.ListSnapshotsAsync(ProviderHarness.Account(555), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
    }

    /// <summary>A repeated create takes one snapshot and answers that the repeats are already applied.</summary>
    [Fact]
    public async Task Create_Repeated_TakesOneSnapshot()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var first = await VirtualServerContract.AssertCreateSnapshotIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.RestorePointCreate(100, Snapshot),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/snapshot"));
        Assert.Equal(Snapshot, Assert.Single(machine.Snapshots).Name);
    }

    /// <summary>A name the platform would not accept is refused before any call.</summary>
    /// <param name="name">The name.</param>
    [Theory]
    [InlineData("bad name")]
    [InlineData("1st")]
    [InlineData("a")]
    [InlineData("with-hyphen")]
    public async Task Create_InvalidName_IsRefusedWithoutACall(string name)
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var result = await Harness.Provider.CreateSnapshotAsync(
            ProviderHarness.RestorePointCreate(100, name),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.NameInvalid, result.Reason);
        Assert.Empty(Harness.Cluster.Requests);
    }

    /// <summary>A machine another party holds a lock on is not snapshotted: the host is told to ask again.</summary>
    [Fact]
    public async Task Create_LockedMachine_IsPendingAndTakesNothing()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.Lock = "backup";
        machine.LockReadsLeft = 5;

        var result = await Harness.Provider.CreateSnapshotAsync(
            ProviderHarness.RestorePointCreate(100, Snapshot),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, result.Outcome);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>A suspended server is not snapshotted, and an unknown one is not found.</summary>
    [Fact]
    public async Task Create_SuspendedAndUnknownServers_AreRefusedAndNotFound()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        await Harness.Marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);

        var suspended = await Harness.Provider.CreateSnapshotAsync(
            ProviderHarness.RestorePointCreate(100, Snapshot),
            CancellationToken.None);
        var unknown = await Harness.Provider.CreateSnapshotAsync(
            ProviderHarness.RestorePointCreate(555, Snapshot),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.AccessDenied, suspended.Reason);
        Assert.Equal(PanelOperationOutcome.NotFound, unknown.Outcome);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>A snapshot that takes longer than the wait is pending, not an exception.</summary>
    [Fact]
    public async Task Create_TaskStillRunning_IsPending()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.HangingTaskKind = "qmsnapshot";

        var result = await Harness.Provider.CreateSnapshotAsync(
            ProviderHarness.RestorePointCreate(100, Snapshot),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, result.Outcome);
    }

    /// <summary>A repeated delete removes the snapshot once.</summary>
    [Fact]
    public async Task Delete_Repeated_DeletesOnce()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.Snapshots.Add(new FakeSnapshot(Snapshot, ProviderHarness.Now));

        var first = await VirtualServerContract.AssertDeleteSnapshotIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.RestorePoint(100, Snapshot),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Empty(machine.Snapshots);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Delete, "/snapshot/" + Snapshot));
    }

    /// <summary>A snapshot that is gone is already deleted, and a server that is gone is not found.</summary>
    [Fact]
    public async Task Delete_MissingSnapshotAndUnknownServer_AreAlreadyAppliedAndNotFound()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var gone = await Harness.Provider.DeleteSnapshotAsync(
            ProviderHarness.RestorePoint(100, Snapshot),
            CancellationToken.None);
        var unknown = await Harness.Provider.DeleteSnapshotAsync(
            ProviderHarness.RestorePoint(555, Snapshot),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, gone.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, unknown.Outcome);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>
    /// A snapshot of a machine that another operation holds is not deleted yet: the answer is pending.
    /// </summary>
    [Fact]
    public async Task Delete_LockedMachine_IsPending()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.Snapshots.Add(new FakeSnapshot(Snapshot, ProviderHarness.Now));
        machine.Lock = "backup";
        machine.LockReadsLeft = 5;

        var result = await Harness.Provider.DeleteSnapshotAsync(
            ProviderHarness.RestorePoint(100, Snapshot),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, result.Outcome);
        Assert.Single(machine.Snapshots);
    }

    /// <summary>
    /// A restore of a running server shuts it down, rolls it back and starts it again, and a repeat rolls back again
    /// because the wanted state is the same each time.
    /// </summary>
    [Fact]
    public async Task Restore_RunningServer_ShutsDownRollsBackAndStartsAgain()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.Snapshots.Add(new FakeSnapshot(Snapshot, ProviderHarness.Now));

        var result = await Harness.Provider.RestoreSnapshotAsync(
            ProviderHarness.RestorePoint(100, Snapshot),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(Snapshot, machine.RolledBackTo);
        Assert.True(machine.Running);
        Assert.Equal(
            new[]
            {
                "POST nodes/pve1/qemu/100/status/shutdown",
                "POST nodes/pve1/qemu/100/snapshot/before_upgrade/rollback",
                "POST nodes/pve1/qemu/100/status/start",
            },
            Harness.Cluster.ChangeLines);
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
        Assert.Null(await Harness.Marks.ReadPendingAsync(100, ProxmoxPendingKind.Restore, CancellationToken.None));
    }

    /// <summary>A stopped server stays stopped after a restore.</summary>
    [Fact]
    public async Task Restore_StoppedServer_StaysStopped()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        machine.Snapshots.Add(new FakeSnapshot(Snapshot, ProviderHarness.Now));

        var result = await Harness.Provider.RestoreSnapshotAsync(
            ProviderHarness.RestorePoint(100, Snapshot),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.False(machine.Running);
        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Post, "/status/start"));
    }

    /// <summary>A snapshot the machine does not hold, and a server that is not there, are not found.</summary>
    [Fact]
    public async Task Restore_UnknownSnapshotAndServer_AreNotFound()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var snapshot = await Harness.Provider.RestoreSnapshotAsync(
            ProviderHarness.RestorePoint(100, Snapshot),
            CancellationToken.None);
        var server = await Harness.Provider.RestoreSnapshotAsync(
            ProviderHarness.RestorePoint(555, Snapshot),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, snapshot.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, server.Outcome);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>A suspended server is not rolled back.</summary>
    [Fact]
    public async Task Restore_SuspendedServer_IsRefused()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        machine.Snapshots.Add(new FakeSnapshot(Snapshot, ProviderHarness.Now));
        await Harness.Marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);

        var result = await Harness.Provider.RestoreSnapshotAsync(
            ProviderHarness.RestorePoint(100, Snapshot),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
        Assert.Null(machine.RolledBackTo);
    }

    /// <summary>
    /// A restore that runs longer than the wait is pending, and every repeat while it runs asks the platform and starts
    /// no second rollback. When the task ends, the next repeat finishes the work: the server is started again and the
    /// record of the task is gone.
    /// </summary>
    [Fact]
    public async Task Restore_RunsLongerThanTheWait_IsPendingThenFinishesWithOneRollback()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.Snapshots.Add(new FakeSnapshot(Snapshot, ProviderHarness.Now));
        Harness.Cluster.HangingTaskKind = "qmrollback";

        var first = await Harness.Provider.RestoreSnapshotAsync(
            ProviderHarness.RestorePoint(100, Snapshot),
            CancellationToken.None);
        var second = await Harness.Provider.RestoreSnapshotAsync(
            ProviderHarness.RestorePoint(100, Snapshot),
            CancellationToken.None);
        var third = await Harness.Provider.RestoreSnapshotAsync(
            ProviderHarness.RestorePoint(100, Snapshot),
            CancellationToken.None);
        Harness.Cluster.HangingTaskKind = null;
        var last = await Harness.Provider.RestoreSnapshotAsync(
            ProviderHarness.RestorePoint(100, Snapshot),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Equal(PanelOperationOutcome.Pending, second.Outcome);
        Assert.Equal(PanelOperationOutcome.Pending, third.Outcome);
        Assert.Equal(PanelOperationOutcome.Succeeded, last.Outcome);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/rollback"));
        Assert.True(machine.Running);
        Assert.Null(await Harness.Marks.ReadPendingAsync(100, ProxmoxPendingKind.Restore, CancellationToken.None));
        Assert.False(await Harness.Marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
    }

    /// <summary>A restore of another snapshot while one runs is refused, not started on top of the first.</summary>
    [Fact]
    public async Task Restore_AnotherSnapshotWhileOneRuns_IsRefused()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.Snapshots.Add(new FakeSnapshot(Snapshot, ProviderHarness.Now));
        machine.Snapshots.Add(new FakeSnapshot("other_one", ProviderHarness.Now));
        Harness.Cluster.HangingTaskKind = "qmrollback";
        await Harness.Provider.RestoreSnapshotAsync(
            ProviderHarness.RestorePoint(100, Snapshot),
            CancellationToken.None);

        var result = await Harness.Provider.RestoreSnapshotAsync(
            ProviderHarness.RestorePoint(100, "other_one"),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/rollback"));
    }

    /// <summary>
    /// A terminate clears the record of a restore that was still running, with the other keys of the machine.
    /// </summary>
    [Fact]
    public async Task Terminate_ClearsThePendingRestore()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.Snapshots.Add(new FakeSnapshot(Snapshot, ProviderHarness.Now));
        Harness.Cluster.HangingTaskKind = "qmrollback";
        await Harness.Provider.RestoreSnapshotAsync(
            ProviderHarness.RestorePoint(100, Snapshot),
            CancellationToken.None);
        Harness.Cluster.HangingTaskKind = null;

        await Harness.Provider.TerminateServerAsync(ProviderHarness.Terminate(100), CancellationToken.None);

        Assert.Null(await Harness.Marks.ReadPendingAsync(100, ProxmoxPendingKind.Restore, CancellationToken.None));
    }

    /// <summary>A snapshot never puts a secret in a result, a log line or a request address.</summary>
    [Fact]
    public async Task Snapshots_NeverRevealTheTokenSecret()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.Snapshots.Add(new FakeSnapshot(Snapshot, ProviderHarness.Now));

        var list = await Harness.Provider.ListSnapshotsAsync(ProviderHarness.Account(100), CancellationToken.None);
        var restore = await Harness.Provider.RestoreSnapshotAsync(
            ProviderHarness.RestorePoint(100, Snapshot),
            CancellationToken.None);

        VirtualServerContract.AssertHidesSecrets(list, ProviderHarness.TokenSecret);
        VirtualServerContract.AssertHidesSecrets(restore, ProviderHarness.TokenSecret);
        Assert.DoesNotContain(
            Harness.Cluster.Requests,
            request => request.Address.Contains(ProviderHarness.TokenSecret, StringComparison.Ordinal));
        Assert.DoesNotContain(
            Harness.Log.Lines,
            line => line.Contains(ProviderHarness.TokenSecret, StringComparison.Ordinal));
    }
}
