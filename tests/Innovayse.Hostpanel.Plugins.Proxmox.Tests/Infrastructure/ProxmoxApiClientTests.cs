using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Infrastructure;

/// <summary>The client: what it sends for each call and how it reads what the platform answers.</summary>
public sealed class ProxmoxApiClientTests
{
    /// <summary>The task every task status test asks about.</summary>
    private static readonly ProxmoxTask SampleTask = new("pve1", "UPID:pve1:1:2:3:qmstart:100:u@pam!t:");

    /// <summary>Gets the fake cluster behind the client.</summary>
    private FakeProxmox Cluster { get; } = new();

    /// <summary>Containers are left out of the machine list, templates are marked, and the figures are read.</summary>
    [Fact]
    public async Task ListMachines_SkipsContainersAndMarksTemplates()
    {
        Cluster.AddTemplate(9000, "debian-12");
        Cluster.AddServer(100, "web-01", 1);

        var machines = await Clients.Over(Cluster).ListMachinesAsync(CancellationToken.None);

        Assert.Equal(new[] { 9000, 100 }, machines.Select(machine => machine.Vmid).ToArray());
        Assert.True(machines[0].IsTemplate);
        Assert.Equal(ProxmoxPower.Running, machines[1].Power);
        Assert.Equal(1024L * 1024 * 1024, machines[1].MemoryBytes);
    }

    /// <summary>
    /// A clone is a full clone that carries the id, the description and the name in a form body, never in the address.
    /// </summary>
    [Fact]
    public async Task Clone_SendsAFullCloneInTheBody()
    {
        Cluster.AddTemplate(9000, "debian-12");

        var client = Clients.Over(Cluster);

        var task = await client.CloneAsync(
            "pve1",
            9000,
            new ProxmoxCloneOrder(100, "web-01", "Managed"),
            CancellationToken.None);

        var request = Cluster.Requests.Single();
        Assert.Equal("pve1", task.Node);
        Assert.Equal("nodes/pve1/qemu/9000/clone", request.Path);
        Assert.Equal("100", request.Form["newid"]);
        Assert.Equal("1", request.Form["full"]);
        Assert.Equal("Managed", request.Form["description"]);
        Assert.Equal("web-01", request.Form["name"]);
        Assert.DoesNotContain('?', request.Address);
    }

    /// <summary>
    /// A delete carries its switches in the address, since a delete has no body, and removes the disks.
    /// </summary>
    [Fact]
    public async Task Delete_SendsPurgeInTheAddress()
    {
        Cluster.AddServer(100, "web-01", 1, running: false);

        await Clients.Over(Cluster).DeleteAsync("pve1", 100, CancellationToken.None);

        var request = Cluster.Requests.Single();
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("1", request.Query["purge"]);
        Assert.Equal("1", request.Query["destroy-unreferenced-disks"]);
        Assert.Empty(request.Form);
    }

    /// <summary>
    /// A task is running, succeeded, or failed; an exit status of warnings after success is a success.
    /// </summary>
    /// <param name="body">The answer.</param>
    /// <param name="expected">The name of the state.</param>
    [Theory]
    [InlineData("{\"data\":{\"status\":\"running\"}}", "Running")]
    [InlineData("{\"data\":{\"status\":\"stopped\",\"exitstatus\":\"OK\"}}", "Succeeded")]
    [InlineData("{\"data\":{\"status\":\"stopped\",\"exitstatus\":\"WARNINGS: 2\"}}", "Succeeded")]
    [InlineData("{\"data\":{\"status\":\"stopped\",\"exitstatus\":\"unable to start\"}}", "Failed")]
    [InlineData("{\"data\":{\"status\":\"stopped\"}}", "Failed")]
    public async Task GetTaskState_ReadsTheStatus(string body, string expected)
    {
        var state = await Clients.Over(new StubHandler(body)).GetTaskStateAsync(SampleTask, CancellationToken.None);

        Assert.Equal(Enum.Parse<ProxmoxTaskState>(expected), state);
    }

    /// <summary>A task status that is neither running nor stopped is not guessed at.</summary>
    [Fact]
    public async Task GetTaskState_UnknownStatus_Throws()
    {
        var client = Clients.Over(new StubHandler("{\"data\":{\"status\":\"weird\"}}"));

        await Assert.ThrowsAsync<ProxmoxApiException>(
            () => client.GetTaskStateAsync(SampleTask, CancellationToken.None));
    }

    /// <summary>The path of a task escapes the task id once, so its colons and signs cannot change the path.</summary>
    [Fact]
    public async Task GetTaskState_EscapesTheTaskId()
    {
        // The fake knows no such task and answers an error; only the request it recorded matters here.
        await Record.ExceptionAsync(() => Clients.Over(Cluster).GetTaskStateAsync(SampleTask, CancellationToken.None));

        Assert.Contains("%3A", Cluster.Requests.Single().Address, StringComparison.Ordinal);
        Assert.Equal("nodes/pve1/tasks/" + SampleTask.Upid + "/status", Cluster.Requests.Single().Path);
    }

    /// <summary>A start whose answer holds no task id is not guessed at.</summary>
    [Fact]
    public async Task Start_AnswerWithoutTaskId_Throws()
    {
        await Assert.ThrowsAsync<ProxmoxApiException>(
            () => Clients.Over(new StubHandler("{\"data\":null}")).StartAsync("pve1", 100, CancellationToken.None));
    }

    /// <summary>An answer that declares a length above the limit is refused before its body is read.</summary>
    [Fact]
    public async Task Read_DeclaredLengthAboveTheLimit_Throws()
    {
        var handler = new OversizedAnswerHandler(ProxmoxApiClient.MaxReplyBytes + 1, declareLength: true);
        var client = Clients.Over(handler);

        await Assert.ThrowsAsync<ProxmoxReplyTooLargeException>(() => client.ListMachinesAsync(CancellationToken.None));
    }

    /// <summary>An answer that declares no length is stopped by the count of the bytes read.</summary>
    [Fact]
    public async Task Read_UndeclaredLengthAboveTheLimit_Throws()
    {
        var handler = new OversizedAnswerHandler(ProxmoxApiClient.MaxReplyBytes + 1, declareLength: false);
        var client = Clients.Over(handler);

        await Assert.ThrowsAsync<ProxmoxReplyTooLargeException>(() => client.ListMachinesAsync(CancellationToken.None));
    }

    /// <summary>An answer of exactly the limit is read, and then fails only because it is not the API.</summary>
    [Fact]
    public async Task Read_AnswerOfExactlyTheLimit_IsReadNotRefusedAsTooLarge()
    {
        var handler = new OversizedAnswerHandler(ProxmoxApiClient.MaxReplyBytes, declareLength: false);
        var client = Clients.Over(handler);

        await Assert.ThrowsAsync<ProxmoxApiException>(() => client.ListMachinesAsync(CancellationToken.None));
    }

    /// <summary>
    /// A token the platform rejects is access denied every time: the client does not know what the caller has written,
    /// so it does not tell a rejection before a change from one after it.
    /// </summary>
    [Fact]
    public async Task Denied_BeforeAndAfterAChange_IsAlwaysAccessDenied()
    {
        Cluster.AddServer(100, "web-01", 1, running: false);
        var client = Clients.Over(Cluster);
        Cluster.StatusWhen = _ => 403;
        await Assert.ThrowsAsync<ProxmoxAccessDeniedException>(
            () => client.StartAsync("pve1", 100, CancellationToken.None));
        Cluster.StatusWhen = null;
        await client.StartAsync("pve1", 100, CancellationToken.None);
        Cluster.StatusWhen = _ => 403;

        await Assert.ThrowsAsync<ProxmoxAccessDeniedException>(
            () => client.GetStatusAsync("pve1", 100, CancellationToken.None));
    }

    /// <summary>
    /// A cluster that gives no answer is an unreachable cluster whose message names the call and nothing the transport
    /// said, and the exception keeps no inner exception that could.
    /// </summary>
    [Fact]
    public async Task Send_NoAnswer_IsUnreachableWithoutTheTransportText()
    {
        Cluster.Unreachable = true;

        var exception = await Assert.ThrowsAsync<ProxmoxUnreachableException>(
            () => Clients.Over(Cluster).GetVersionAsync(CancellationToken.None));

        Assert.Equal("Proxmox VE GetVersion could not reach the cluster.", exception.Message);
        Assert.Null(exception.InnerException);
    }

    /// <summary>
    /// A connection that breaks while the body is read is an unreachable cluster, like one that breaks while the
    /// request is sent: the message names the call and nothing the transport said.
    /// </summary>
    /// <param name="failureName">The kind of failure the transport raises: an IO failure or a request failure.</param>
    [Theory]
    [InlineData("io")]
    [InlineData("request")]
    public async Task Read_ConnectionBreaksInTheBody_IsUnreachableWithoutTheTransportText(string failureName)
    {
        Exception failure = failureName == "io"
            ? new IOException("host pve.example.test reset the connection")
            : new HttpRequestException("host pve.example.test reset the connection");
        var client = Clients.Over(new BrokenBodyHandler(failure));

        var exception = await Assert.ThrowsAsync<ProxmoxUnreachableException>(
            () => client.GetVersionAsync(CancellationToken.None));

        Assert.Equal("Proxmox VE GetVersion could not reach the cluster.", exception.Message);
        Assert.Null(exception.InnerException);
    }

    /// <summary>A status that is not a success names the call and the status and nothing the platform wrote.</summary>
    [Fact]
    public async Task Send_UnexpectedStatus_NamesTheCallAndTheStatusOnly()
    {
        Cluster.ForcedStatus = 500;

        var exception = await Assert.ThrowsAsync<ProxmoxApiException>(
            () => Clients.Over(Cluster).GetVersionAsync(CancellationToken.None));

        Assert.Equal("Proxmox VE GetVersion failed with HTTP 500: unexpected status.", exception.Message);
    }

    /// <summary>
    /// The live state the platform lists beside the snapshots is not a snapshot, and the time is read.
    /// </summary>
    [Fact]
    public async Task ListSnapshots_SkipsTheLiveState()
    {
        var machine = Cluster.AddServer(100, "web-01", 1);
        machine.Snapshots.Add(new FakeSnapshot("before_upgrade", ProviderHarness.Now));

        var snapshots = await Clients.Over(Cluster).ListSnapshotsAsync("pve1", 100, CancellationToken.None);

        var snapshot = Assert.Single(snapshots);
        Assert.Equal("before_upgrade", snapshot.Name);
        Assert.Equal(ProviderHarness.Now, snapshot.CreatedAt);
    }

    /// <summary>
    /// A snapshot is made with its name in the body, and a delete and a rollback name it in the address.
    /// </summary>
    [Fact]
    public async Task Snapshot_NameTravelsInTheBodyOrTheAddress()
    {
        var machine = Cluster.AddServer(100, "web-01", 1, running: false);
        var client = Clients.Over(Cluster);

        await client.CreateSnapshotAsync("pve1", 100, "snap_one", CancellationToken.None);
        await client.RollbackSnapshotAsync("pve1", 100, "snap_one", CancellationToken.None);
        await client.DeleteSnapshotAsync("pve1", 100, "snap_one", CancellationToken.None);

        Assert.Equal("snap_one", Cluster.Changes.First().Form["snapname"]);
        Assert.Equal(
            new[]
            {
                "POST nodes/pve1/qemu/100/snapshot",
                "POST nodes/pve1/qemu/100/snapshot/snap_one/rollback",
                "DELETE nodes/pve1/qemu/100/snapshot/snap_one",
            },
            Cluster.ChangeLines);
        Assert.Empty(machine.Snapshots);
    }

    /// <summary>
    /// The backups of one machine are asked for by content and machine id, and read with their notes.
    /// </summary>
    [Fact]
    public async Task ListBackups_AsksByContentAndMachineAndReadsNotes()
    {
        Cluster.AddServer(100, "web-01", 1);
        Cluster.AddBackup(100, "backups", "nightly_1");

        var backups = await Clients.Over(Cluster).ListBackupsAsync("pve1", "backups", 100, CancellationToken.None);

        var request = Assert.Single(Cluster.Requests);
        Assert.Equal("nodes/pve1/storage/backups/content", request.Path);
        Assert.Equal("backup", request.Query["content"]);
        Assert.Equal("100", request.Query["vmid"]);
        var backup = Assert.Single(backups);
        Assert.Equal("nightly_1", backup.Notes);
        Assert.Equal(1073741824L, backup.SizeBytes);
        Assert.Equal(new DateTimeOffset(2026, 11, 12, 9, 0, 0, TimeSpan.Zero), backup.CreatedAt);
    }

    /// <summary>
    /// A backup volume id holds a colon and slashes, so it is escaped as one segment of the address; a storage that
    /// answers no task for the delete gives none.
    /// </summary>
    [Fact]
    public async Task DeleteBackup_VolumeIsOneSegmentAndNoTaskIsNull()
    {
        Cluster.AddServer(100, "web-01", 1);
        var backup = Cluster.AddBackup(100, "backups", "nightly_1");

        var client = Clients.Over(Cluster);

        var task = await client.DeleteBackupAsync("pve1", "backups", backup.Volid, CancellationToken.None);

        Assert.Null(task);
        var request = Assert.Single(Cluster.Requests);
        Assert.Contains("%2F", request.Address, StringComparison.Ordinal);
        Assert.Empty(Cluster.Backups);
    }
}
