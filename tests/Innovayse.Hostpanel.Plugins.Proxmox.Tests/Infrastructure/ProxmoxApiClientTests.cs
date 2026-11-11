using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Infrastructure;

/// <summary>The client: what it sends for each call and how it reads what the platform answers.</summary>
public sealed class ProxmoxApiClientTests
{
    /// <summary>The task every task status test asks about.</summary>
    private static readonly ProxmoxTask SampleTask = new("pve1", "UPID:pve1:1:2:3:qmstart:100:u@pam!t:");

    /// <summary>Gets the fake cluster behind the client.</summary>
    private FakeProxmox Cluster { get; } = new();

    /// <summary>Builds a client for the sample server over a handler.</summary>
    /// <param name="handler">The handler the client talks to.</param>
    /// <returns>The client.</returns>
    private static ProxmoxApiClient ClientOver(HttpMessageHandler handler)
    {
        var endpoint = ProxmoxEndpoint.TryCreate(ProviderHarness.Server());
        return new ProxmoxApiClient(
            new HttpClient(handler, disposeHandler: false),
            endpoint ?? throw new InvalidOperationException("The sample server is usable."));
    }

    /// <summary>Containers are left out of the machine list, templates are marked, and the figures are read.</summary>
    [Fact]
    public async Task ListMachines_SkipsContainersAndMarksTemplates()
    {
        Cluster.AddTemplate(9000, "debian-12");
        Cluster.AddServer(100, "web-01", 1);

        var machines = await ClientOver(Cluster).ListMachinesAsync(CancellationToken.None);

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

        var client = ClientOver(Cluster);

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

        await ClientOver(Cluster).DeleteAsync("pve1", 100, CancellationToken.None);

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
    /// <param name="expected">The state.</param>
    [Theory]
    [InlineData("{\"data\":{\"status\":\"running\"}}", ProxmoxTaskState.Running)]
    [InlineData("{\"data\":{\"status\":\"stopped\",\"exitstatus\":\"OK\"}}", ProxmoxTaskState.Succeeded)]
    [InlineData("{\"data\":{\"status\":\"stopped\",\"exitstatus\":\"WARNINGS: 2\"}}", ProxmoxTaskState.Succeeded)]
    [InlineData("{\"data\":{\"status\":\"stopped\",\"exitstatus\":\"unable to start\"}}", ProxmoxTaskState.Failed)]
    [InlineData("{\"data\":{\"status\":\"stopped\"}}", ProxmoxTaskState.Failed)]
    public async Task GetTaskState_ReadsTheStatus(string body, ProxmoxTaskState expected)
    {
        var state = await ClientOver(new StubHandler(body)).GetTaskStateAsync(SampleTask, CancellationToken.None);

        Assert.Equal(expected, state);
    }

    /// <summary>A task status that is neither running nor stopped is not guessed at.</summary>
    [Fact]
    public async Task GetTaskState_UnknownStatus_Throws()
    {
        var client = ClientOver(new StubHandler("{\"data\":{\"status\":\"weird\"}}"));

        await Assert.ThrowsAsync<ProxmoxApiException>(
            () => client.GetTaskStateAsync(SampleTask, CancellationToken.None));
    }

    /// <summary>The path of a task escapes the task id once, so its colons and signs cannot change the path.</summary>
    [Fact]
    public async Task GetTaskState_EscapesTheTaskId()
    {
        // The fake knows no such task and answers an error; only the request it recorded matters here.
        await Record.ExceptionAsync(() => ClientOver(Cluster).GetTaskStateAsync(SampleTask, CancellationToken.None));

        Assert.Contains("%3A", Cluster.Requests.Single().Address, StringComparison.Ordinal);
        Assert.Equal("nodes/pve1/tasks/" + SampleTask.Upid + "/status", Cluster.Requests.Single().Path);
    }

    /// <summary>A start whose answer holds no task id is not guessed at.</summary>
    [Fact]
    public async Task Start_AnswerWithoutTaskId_Throws()
    {
        await Assert.ThrowsAsync<ProxmoxApiException>(
            () => ClientOver(new StubHandler("{\"data\":null}")).StartAsync("pve1", 100, CancellationToken.None));
    }
}
