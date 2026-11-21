using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>The backups of a server: list, start, delete and restore, on the storage the operator named.</summary>
public sealed class ProxmoxBackupTests
{
    /// <summary>The name every test backup has.</summary>
    private const string Backup = "nightly_1";

    /// <summary>Gets the harness the test runs on, with a backup storage set.</summary>
    private ProviderHarness Harness { get; } = new(settings: ProviderHarness.WithBackupStorage());

    /// <summary>
    /// The listing holds the backups of this server on the backup storage, named by their notes, or by their volume id
    /// when they have none; a backup of another server or on another storage is not listed.
    /// </summary>
    [Fact]
    public async Task List_HoldsTheBackupsOfTheServerOnTheStorage()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        var named = Harness.Cluster.AddBackup(100, ProviderHarness.BackupStorage, Backup);
        var unnamed = Harness.Cluster.AddBackup(100, ProviderHarness.BackupStorage, null);
        Harness.Cluster.AddBackup(101, ProviderHarness.BackupStorage, "other_server");
        Harness.Cluster.AddBackup(100, "elsewhere", "other_storage");

        var backups = await VirtualServerContract.AssertBackupsAreWellFormedAsync(
            Harness.Provider,
            ProviderHarness.Account(100),
            CancellationToken.None);

        Assert.Equal(new[] { named.Volid, unnamed.Volid }, backups.Select(point => point.Id).ToArray());
        Assert.Equal(new[] { Backup, unnamed.Volid }, backups.Select(point => point.Name).ToArray());
        Assert.All(backups, point => Assert.Equal(1073741824L, point.SizeBytes));
        Assert.All(backups, point => Assert.NotNull(point.CreatedAt));
    }

    /// <summary>Without a backup storage every operation is refused, and the platform is not called.</summary>
    [Fact]
    public async Task EveryOperation_WithoutABackupStorage_IsRefusedWithoutACall()
    {
        var harness = new ProviderHarness();
        harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var list = await harness.Provider.ListBackupsAsync(ProviderHarness.Account(100), CancellationToken.None);
        var create = await harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);
        var restore = await harness.Provider.RestoreBackupAsync(
            ProviderHarness.RestorePoint(100, "backups:backup/x"),
            CancellationToken.None);
        var delete = await harness.Provider.DeleteBackupAsync(
            ProviderHarness.RestorePoint(100, "backups:backup/x"),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, list.Reason);
        Assert.Equal(PanelRefusalReason.Other, create.Reason);
        Assert.Equal(PanelRefusalReason.Other, restore.Reason);
        Assert.Equal(PanelRefusalReason.Other, delete.Reason);
        Assert.Empty(harness.Cluster.Requests);
    }

    /// <summary>
    /// A backup storage that is not an id is a mistake in the settings: the operation throws and calls nothing.
    /// </summary>
    [Fact]
    public async Task List_WithABadBackupStorage_Throws()
    {
        var settings = new Dictionary<string, string?> { ["backup_storage"] = "bad storage" };
        var harness = new ProviderHarness(settings: settings);
        harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        await Assert.ThrowsAsync<ProxmoxSettingException>(
            () => harness.Provider.ListBackupsAsync(ProviderHarness.Account(100), CancellationToken.None));
        Assert.Empty(harness.Cluster.Requests);
    }

    /// <summary>
    /// A repeated create starts one backup: the first call answers pending, the repeats ask the task, and once the task
    /// has ended and the backup is listed under the name they answer that it is already applied.
    /// </summary>
    [Fact]
    public async Task Create_Repeated_StartsOneBackup()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var first = await VirtualServerContract.AssertCreateBackupIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.RestorePointCreate(100, Backup),
            3,
            CancellationToken.None);
        var later = await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, later.Outcome);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/vzdump"));
        Assert.Equal(Backup, Assert.Single(Harness.Cluster.Backups).Notes);
        Assert.Null(await Harness.Marks.ReadPendingAsync(100, ProxmoxPendingKind.Backup, CancellationToken.None));
    }

    /// <summary>The backup is made on the storage, in the snapshot mode, and the name goes into its notes.</summary>
    [Fact]
    public async Task Create_SendsTheStorageTheModeAndTheNameAsNotes()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);

        var request = Assert.Single(Harness.Cluster.Changes);
        Assert.Equal("nodes/pve1/vzdump", request.Path);
        Assert.Equal("100", request.Form["vmid"]);
        Assert.Equal(ProviderHarness.BackupStorage, request.Form["storage"]);
        Assert.Equal("snapshot", request.Form["mode"]);
        Assert.Equal(Backup, request.Form["notes-template"]);
    }

    /// <summary>A name the notes cannot hold and read back unchanged is refused before any call.</summary>
    /// <param name="name">The name.</param>
    [Theory]
    [InlineData("")]
    [InlineData(" padded ")]
    [InlineData("has {{guestname}} in it")]
    [InlineData("two\nlines")]
    public async Task Create_InvalidName_IsRefusedWithoutACall(string name)
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var result = await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, name),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.NameInvalid, result.Reason);
        Assert.Empty(Harness.Cluster.Requests);
    }

    /// <summary>
    /// A machine that other work holds is not backed up yet: the answer is pending and nothing is started.
    /// </summary>
    [Fact]
    public async Task Create_LockedMachine_IsPendingAndStartsNothing()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        machine.Lock = "snapshot";
        machine.LockReadsLeft = 5;

        var result = await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, result.Outcome);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>An unknown server is not found.</summary>
    [Fact]
    public async Task Create_UnknownServer_IsNotFound()
    {
        var result = await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(555, Backup),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
    }

    /// <summary>
    /// A backup of another name is refused while one runs, so two backups are never started on one server.
    /// </summary>
    [Fact]
    public async Task Create_AnotherNameWhileOneRuns_IsRefused()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);

        var result = await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, "nightly_2"),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/vzdump"));
    }

    /// <summary>A backup whose task failed is refused, and its record is gone.</summary>
    [Fact]
    public async Task Create_TaskFailed_IsRefusedAndTheRecordIsCleared()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.TaskPolls = 0;
        await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);
        Harness.Cluster.FailTasks = true;

        var result = await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Null(await Harness.Marks.ReadPendingAsync(100, ProxmoxPendingKind.Backup, CancellationToken.None));
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/vzdump"));
    }

    /// <summary>
    /// A backup whose notes hold the name on the first line and more after it is the backup of that name, so a repeat
    /// of the create finds it and starts nothing.
    /// </summary>
    [Fact]
    public async Task Create_NotesWithMoreLines_AreFoundByTheirFirstLine()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.AddBackup(100, ProviderHarness.BackupStorage, Backup + "\nmade by the plugin");

        var result = await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Post, "/vzdump"));
    }

    /// <summary>
    /// After the task of a backup ended well, a listing that does not hold the backup never starts a second one: the
    /// first repeat answers pending once more, and every repeat after answers that it is already applied.
    /// </summary>
    [Fact]
    public async Task Create_TaskSucceededButNotListed_NeverStartsAnotherBackup()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.TaskPolls = 0;
        var first = await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);
        Harness.Cluster.HidesBackups = true;

        var once = await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);
        var twice = await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);
        var thrice = await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Equal(PanelOperationOutcome.Pending, once.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, twice.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, thrice.Outcome);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/vzdump"));
    }

    /// <summary>
    /// Once the listing holds the backup, the record that the task ended is gone, and a backup of another name can
    /// start.
    /// </summary>
    [Fact]
    public async Task Create_ListedAfterTheTaskEnded_ClearsTheRecordAndAllowsAnotherName()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.TaskPolls = 0;
        await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);
        Harness.Cluster.HidesBackups = true;
        await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);
        Harness.Cluster.HidesBackups = false;

        var listed = await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);
        var other = await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, "nightly_2"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, listed.Outcome);
        var settled = await Harness.Marks.ReadPendingAsync(
            100,
            ProxmoxPendingKind.BackupSettled,
            CancellationToken.None);
        Assert.Null(settled);
        Assert.Equal(PanelOperationOutcome.Pending, other.Outcome);
        Assert.Equal(2, Harness.Cluster.Count(HttpMethod.Post, "/vzdump"));
    }

    /// <summary>
    /// A listing that ignores the machine filter and holds a backup of another server never hands it out: the list
    /// leaves it out, a create does not take it for its own, a delete and a restore leave it alone.
    /// </summary>
    [Fact]
    public async Task ForeignBackupInTheListing_IsNeverListedDeletedOrRestored()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        Harness.Cluster.AddServer(101, "web-02", ProviderHarness.ServiceId + 1);
        var own = Harness.Cluster.AddBackup(100, ProviderHarness.BackupStorage, "own");
        var foreign = Harness.Cluster.AddBackup(101, ProviderHarness.BackupStorage, Backup);
        Harness.Cluster.IgnoresVmidFilter = true;

        var points = await VirtualServerContract.AssertBackupsAreWellFormedAsync(
            Harness.Provider,
            ProviderHarness.Account(100),
            CancellationToken.None);
        var delete = await Harness.Provider.DeleteBackupAsync(
            ProviderHarness.RestorePoint(100, foreign.Volid),
            CancellationToken.None);
        var restore = await Harness.Provider.RestoreBackupAsync(
            ProviderHarness.RestorePoint(100, foreign.Volid),
            CancellationToken.None);
        var create = await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);

        Assert.Equal(new[] { own.Volid }, points.Select(point => point.Id).ToArray());
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, delete.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, restore.Outcome);
        Assert.Equal(PanelOperationOutcome.Pending, create.Outcome);
        Assert.Contains(foreign, Harness.Cluster.Backups);
        Assert.Null(machine.RestoredFrom);
        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Delete, foreign.Volid));
        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Post, "/qemu"));
    }

    /// <summary>A repeated delete removes the backup once, for a storage that answers no task.</summary>
    [Fact]
    public async Task Delete_Repeated_DeletesOnce()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        var backup = Harness.Cluster.AddBackup(100, ProviderHarness.BackupStorage, Backup);

        var first = await VirtualServerContract.AssertDeleteBackupIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.RestorePoint(100, backup.Volid),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Empty(Harness.Cluster.Backups);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Delete, backup.Volid));
    }

    /// <summary>A delete that the platform answers with a task waits for the task.</summary>
    [Fact]
    public async Task Delete_StorageAnswersATask_WaitsForIt()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        var backup = Harness.Cluster.AddBackup(100, ProviderHarness.BackupStorage, Backup);
        Harness.Cluster.DeleteBackupAnswersTask = true;

        var result = await Harness.Provider.DeleteBackupAsync(
            ProviderHarness.RestorePoint(100, backup.Volid),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Empty(Harness.Cluster.Backups);
        Assert.Contains(
            Harness.Cluster.Requests,
            request => request.Path.Contains("/tasks/", StringComparison.Ordinal));
    }

    /// <summary>
    /// A backup of another server is never deleted through this one: only a volume the listing holds is.
    /// </summary>
    [Fact]
    public async Task Delete_VolumeOfAnotherServer_IsNotDeleted()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        var foreign = Harness.Cluster.AddBackup(101, ProviderHarness.BackupStorage, "foreign");

        var result = await Harness.Provider.DeleteBackupAsync(
            ProviderHarness.RestorePoint(100, foreign.Volid),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Single(Harness.Cluster.Backups);
        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Delete, foreign.Volid));
    }

    /// <summary>An unknown server is not found by a delete, a restore and a listing.</summary>
    [Fact]
    public async Task UnknownServer_IsNotFound()
    {
        var delete = await Harness.Provider.DeleteBackupAsync(
            ProviderHarness.RestorePoint(555, "backups:backup/x"),
            CancellationToken.None);
        var restore = await Harness.Provider.RestoreBackupAsync(
            ProviderHarness.RestorePoint(555, "backups:backup/x"),
            CancellationToken.None);
        var list = await Harness.Provider.ListBackupsAsync(ProviderHarness.Account(555), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, delete.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, restore.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, list.Outcome);
    }

    /// <summary>
    /// A restore of a running server shuts it down, restores it from the backup and starts it again.
    /// </summary>
    [Fact]
    public async Task Restore_RunningServer_ShutsDownRestoresAndStartsAgain()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        var backup = Harness.Cluster.AddBackup(100, ProviderHarness.BackupStorage, Backup);

        var result = await Harness.Provider.RestoreBackupAsync(
            ProviderHarness.RestorePoint(100, backup.Volid),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(backup.Volid, machine.RestoredFrom);
        Assert.True(machine.Running);
        Assert.Equal(
            new[]
            {
                "POST nodes/pve1/qemu/100/status/shutdown",
                "POST nodes/pve1/qemu",
                "POST nodes/pve1/qemu/100/status/start",
            },
            Harness.Cluster.ChangeLines);
    }

    /// <summary>
    /// A restore that outlives the wait is pending and is asked about, never started twice; when the task ends the next
    /// repeat finishes the work with one restore in all.
    /// </summary>
    [Fact]
    public async Task Restore_RunsLongerThanTheWait_IsPendingThenFinishesWithOneRestore()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        var backup = Harness.Cluster.AddBackup(100, ProviderHarness.BackupStorage, Backup);
        Harness.Cluster.HangingTaskKind = "qmrestore";

        var first = await Harness.Provider.RestoreBackupAsync(
            ProviderHarness.RestorePoint(100, backup.Volid),
            CancellationToken.None);
        var second = await Harness.Provider.RestoreBackupAsync(
            ProviderHarness.RestorePoint(100, backup.Volid),
            CancellationToken.None);
        Harness.Cluster.HangingTaskKind = null;
        var last = await Harness.Provider.RestoreBackupAsync(
            ProviderHarness.RestorePoint(100, backup.Volid),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Equal(PanelOperationOutcome.Pending, second.Outcome);
        Assert.Equal(PanelOperationOutcome.Succeeded, last.Outcome);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/qemu"));
        Assert.True(machine.Running);
    }

    /// <summary>
    /// When the answer of the restore is lost, the repeat finds the intent without a task and refuses once instead of
    /// restoring again, starts the server the first call shut down, and clears the intent; a new request after that
    /// restores.
    /// </summary>
    [Fact]
    public async Task Restore_AnswerLost_TheRepeatNeverRestoresAgain()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        var backup = Harness.Cluster.AddBackup(100, ProviderHarness.BackupStorage, Backup);
        Harness.Cluster.LoseAnswerWhen = IsRestoreCall;
        await Assert.ThrowsAsync<ProxmoxUnreachableException>(
            () => Harness.Provider.RestoreBackupAsync(
                ProviderHarness.RestorePoint(100, backup.Volid),
                CancellationToken.None));
        Harness.Cluster.LoseAnswerWhen = null;
        var intent = await Harness.Marks.ReadRestoreIntentAsync(100, CancellationToken.None);

        var repeat = await Harness.Provider.RestoreBackupAsync(
            ProviderHarness.RestorePoint(100, backup.Volid),
            CancellationToken.None);

        Assert.Equal(backup.Volid, intent);
        Assert.Equal(PanelRefusalReason.Other, repeat.Reason);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/qemu"));
        Assert.Null(await Harness.Marks.ReadRestoreIntentAsync(100, CancellationToken.None));
        Assert.True(machine.Running);

        var again = await Harness.Provider.RestoreBackupAsync(
            ProviderHarness.RestorePoint(100, backup.Volid),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, again.Outcome);
        Assert.Equal(2, Harness.Cluster.Count(HttpMethod.Post, "/qemu"));
    }

    /// <summary>
    /// While the machine is still locked after a lost answer, the repeat is pending and asks for nothing, and the
    /// intent stays for the repeat that follows the lock.
    /// </summary>
    [Fact]
    public async Task Restore_AnswerLostAndMachineLocked_IsPendingWithTheIntentKept()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        var backup = Harness.Cluster.AddBackup(100, ProviderHarness.BackupStorage, Backup);
        Harness.Cluster.LoseAnswerWhen = IsRestoreCall;
        await Assert.ThrowsAsync<ProxmoxUnreachableException>(
            () => Harness.Provider.RestoreBackupAsync(
                ProviderHarness.RestorePoint(100, backup.Volid),
                CancellationToken.None));
        Harness.Cluster.LoseAnswerWhen = null;
        machine.Lock = "create";
        machine.LockReadsLeft = 5;

        var repeat = await Harness.Provider.RestoreBackupAsync(
            ProviderHarness.RestorePoint(100, backup.Volid),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, repeat.Outcome);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/qemu"));
        Assert.Equal(backup.Volid, await Harness.Marks.ReadRestoreIntentAsync(100, CancellationToken.None));
    }

    /// <summary>
    /// A token the platform does not accept for the restore proves that nothing started, so the intent is taken back
    /// and the next request restores.
    /// </summary>
    [Fact]
    public async Task Restore_TokenRejected_TakesTheIntentBack()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        var backup = Harness.Cluster.AddBackup(100, ProviderHarness.BackupStorage, Backup);
        Harness.Cluster.StatusWhen = request => IsRestoreCall(request) ? 403 : null;

        await Assert.ThrowsAsync<ProxmoxAccessDeniedException>(
            () => Harness.Provider.RestoreBackupAsync(
                ProviderHarness.RestorePoint(100, backup.Volid),
                CancellationToken.None));
        Harness.Cluster.StatusWhen = null;
        var retry = await Harness.Provider.RestoreBackupAsync(
            ProviderHarness.RestorePoint(100, backup.Volid),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, retry.Outcome);
        Assert.Null(await Harness.Marks.ReadRestoreIntentAsync(100, CancellationToken.None));
    }

    /// <summary>A backup the listing does not hold is not found, and a suspended server is not restored.</summary>
    [Fact]
    public async Task Restore_UnknownBackupAndSuspendedServer_AreNotFoundAndRefused()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false);
        var backup = Harness.Cluster.AddBackup(100, ProviderHarness.BackupStorage, Backup);

        var unknown = await Harness.Provider.RestoreBackupAsync(
            ProviderHarness.RestorePoint(100, "backups:backup/missing"),
            CancellationToken.None);
        await Harness.Marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);
        var suspended = await Harness.Provider.RestoreBackupAsync(
            ProviderHarness.RestorePoint(100, backup.Volid),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, unknown.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, suspended.Reason);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>A terminate clears the record of a backup that was still running.</summary>
    [Fact]
    public async Task Terminate_ClearsThePendingBackup()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        await Harness.Provider.CreateBackupAsync(
            ProviderHarness.RestorePointCreate(100, Backup),
            CancellationToken.None);

        await Harness.Provider.TerminateServerAsync(ProviderHarness.Terminate(100), CancellationToken.None);

        Assert.Null(await Harness.Marks.ReadPendingAsync(100, ProxmoxPendingKind.Backup, CancellationToken.None));
    }

    /// <summary>Tells whether a request is the call that restores a machine from a backup.</summary>
    /// <param name="request">The request the plugin sent.</param>
    /// <returns><see langword="true"/> for the POST to the machines of the node.</returns>
    private static bool IsRestoreCall(RecordedRequest request)
    {
        return request.Method == HttpMethod.Post && request.Path.EndsWith("/qemu", StringComparison.Ordinal);
    }
}
