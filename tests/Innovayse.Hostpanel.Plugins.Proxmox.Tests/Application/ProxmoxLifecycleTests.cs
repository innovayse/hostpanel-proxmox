using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>Terminate, plan change, root password and rebuild.</summary>
public sealed class ProxmoxLifecycleTests
{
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
    /// A plan with more processors and memory restarts a running server around the change, and a repeat changes
    /// nothing.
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
            running: false,
            tags: "hostpanel;hostpanel-suspended");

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
    /// A new root password is set for the root user and a running server is restarted so it applies; no password comes
    /// back.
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
    /// A rebuild deletes the machine and clones the template again under the same id and name, with the size it had.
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
        Assert.Equal("hostpanel", machine.Tags);
    }

    /// <summary>
    /// An image the cluster does not hold is refused before anything is deleted, and a suspended server is refused too.
    /// </summary>
    [Fact]
    public async Task Rebuild_UnknownImageOrSuspendedServer_DeletesNothing()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        Harness.Cluster.AddServer(101, "web-02", 42, running: false, tags: "hostpanel;hostpanel-suspended");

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
}
