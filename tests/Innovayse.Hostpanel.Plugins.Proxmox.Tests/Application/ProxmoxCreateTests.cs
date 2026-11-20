using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>
/// The create operation: what it sends and in which order, how it finds an earlier attempt, and what it refuses.
/// </summary>
public sealed class ProxmoxCreateTests
{
    /// <summary>
    /// A valid name the failed task of the fake echoes in its sentence, so the test can see whether the plugin
    /// repeats it.
    /// </summary>
    private const string DistinctiveName = "secret-looking-name";

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>
    /// A fresh name is cloned from the template, sized, given its credentials, started and tagged last, in that order.
    /// </summary>
    [Fact]
    public async Task Create_FreshName_ClonesSizesStartsAndTagsLast()
    {
        var result = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal("100", result.Value?.ProvisioningRef);
        var machine = Harness.Cluster.Find(100);
        Assert.NotNull(machine);
        Assert.Equal("web-01", machine.Name);
        Assert.Equal(1, machine.Cores);
        Assert.Equal(1024, machine.MemoryMiB);
        Assert.Equal(20, machine.DiskGiB);
        Assert.True(machine.Running);
        Assert.Equal(ProviderHarness.ManagedTag, machine.Tags);
        Assert.Equal(
            ProxmoxMarkers.Description(ProviderHarness.Installation, ProviderHarness.ServiceId),
            machine.Description);
        Assert.Equal("root", machine.CloudInitUser);
        Assert.Equal(ProviderHarness.RootPassword, machine.CloudInitPassword);
        Assert.Equal(
            new[]
            {
                "POST nodes/pve1/qemu/9000/clone",
                "PUT nodes/pve1/qemu/100/resize",
                "PUT nodes/pve1/qemu/100/config",
                "POST nodes/pve1/qemu/100/status/start",
                "PUT nodes/pve1/qemu/100/config",
            },
            Harness.Cluster.ChangeLines);
    }

    /// <summary>A public key is sent URL encoded, as the platform reads it.</summary>
    [Fact]
    public async Task Create_WithPublicKey_SendsItUrlEncoded()
    {
        const string key = "ssh-ed25519 AAAAC3Nza test@example.test";

        await Harness.Provider.CreateServerAsync(ProviderHarness.Create(sshPublicKey: key), CancellationToken.None);

        Assert.Equal(Uri.EscapeDataString(key), Harness.Cluster.Find(100)?.SshKeys);
    }

    /// <summary>
    /// A plan whose disk is smaller than the template's leaves the disk alone, because a disk only grows.
    /// </summary>
    [Fact]
    public async Task Create_PlanSmallerThanTemplateDisk_DoesNotResize()
    {
        Harness.Cluster.Find(ProviderHarness.TemplateVmid)!.DiskGiB = 30;

        var result = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Put, "/resize"));
        Assert.Equal(30, Harness.Cluster.Find(100)?.DiskGiB);
    }

    /// <summary>A server the plugin already made and finished is answered as it was, and nothing is changed.</summary>
    [Fact]
    public async Task Create_ExistingFinishedServer_AnswersAlreadyAppliedAndChangesNothing()
    {
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var result = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal("100", result.Value?.ProvisioningRef);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>
    /// A machine an earlier attempt left unfinished is carried on to the end, without a second clone.
    /// </summary>
    [Fact]
    public async Task Create_ExistingUnfinishedServer_FinishesIt()
    {
        var machine = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId, running: false, tags: null);
        machine.DiskGiB = 10;

        var result = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal(0, Harness.Cluster.Count(HttpMethod.Post, "/clone"));
        Assert.Equal(20, machine.DiskGiB);
        Assert.True(machine.Running);
        Assert.Equal(ProviderHarness.ManagedTag, machine.Tags);
    }

    /// <summary>
    /// When the answer of the clone is lost, the retry finds the machine by its name, waits for the clone's lock
    /// and finishes.
    /// </summary>
    [Fact]
    public async Task Create_AnswerLostAfterTheClone_RetryContinues()
    {
        Harness.Cluster.LockReads = 2;
        Harness.Cluster.LoseAnswerWhen = request => request.Path.EndsWith("/clone", StringComparison.Ordinal);
        await Assert.ThrowsAsync<ProxmoxUnreachableException>(
            () => Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None));
        Harness.Cluster.LoseAnswerWhen = null;

        var retry = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, retry.Outcome);
        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/clone"));
        Assert.Equal(ProviderHarness.ManagedTag, Harness.Cluster.Find(100)?.Tags);
    }

    /// <summary>
    /// A lock that outlasts the bounded wait ends in a timeout, so the host retries; nothing is changed meanwhile.
    /// </summary>
    [Fact]
    public async Task Create_LockOutlastsTheWait_Throws()
    {
        Harness.Cluster.LockReads = 1000;

        await Assert.ThrowsAsync<ProxmoxTimeoutException>(
            () => Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None));

        Assert.Single(Harness.Cluster.Changes);
    }

    /// <summary>
    /// A machine of another party under the same name is a refusal, and nothing is created or changed.
    /// </summary>
    [Fact]
    public async Task Create_NameHeldByAStranger_IsRefusedAsNameInvalid()
    {
        Harness.Cluster.AddStranger(100, "web-01");

        var result = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.NameInvalid, result.Reason);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>
    /// Two machines hold the name, a stranger listed first and the one made for the service second: the create finds
    /// its own machine instead of refusing because the stranger came first.
    /// </summary>
    [Fact]
    public async Task Create_StrangerAndOwnMachineShareTheName_ResumesTheOwnMachine()
    {
        Harness.Cluster.AddStranger(99, "web-01");
        Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var result = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal("100", result.Value?.ProvisioningRef);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>A machine made for another service of the host under the same name is refused too.</summary>
    [Fact]
    public async Task Create_NameHeldByAnotherService_IsRefusedAsNameInvalid()
    {
        Harness.Cluster.AddServer(100, "web-01", 99);

        var result = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelRefusalReason.NameInvalid, result.Reason);
    }

    /// <summary>A name that cannot be a machine name is refused without any call to the cluster.</summary>
    /// <param name="name">The name.</param>
    [Theory]
    [InlineData("")]
    [InlineData("-web")]
    [InlineData("web-")]
    [InlineData("we b")]
    [InlineData("web.example")]
    public async Task Create_InvalidName_NeverCallsTheCluster(string name)
    {
        var result = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(name), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.NameInvalid, result.Reason);
        Assert.Empty(Harness.Cluster.Requests);
    }

    /// <summary>
    /// A plan or an image the settings and the cluster do not hold is refused before anything is changed.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="image">The image id.</param>
    /// <param name="reason">The expected reason.</param>
    [Theory]
    [InlineData("gold", "9000", PanelRefusalReason.PackageUnknown)]
    [InlineData("starter", "abc", PanelRefusalReason.ImageUnknown)]
    [InlineData("starter", "5", PanelRefusalReason.ImageUnknown)]
    public async Task Create_UnknownPlanOrImage_IsRefusedBeforeAnyChange(
        string plan,
        string image,
        PanelRefusalReason reason)
    {
        var result = await Harness.Provider.CreateServerAsync(
            ProviderHarness.Create("web-01", plan, image),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(reason, result.Reason);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>
    /// A retry is answered as one even when the plan has gone from the settings since the first call, because the
    /// machine under the name is looked for before the plan is judged.
    /// </summary>
    [Fact]
    public async Task Create_RetryAfterThePlanWasRemoved_IsAlreadyApplied()
    {
        var harness = new ProviderHarness("business, 2, 4096, 80");
        harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);

        var result = await harness.Provider.CreateServerAsync(
            ProviderHarness.Create(plan: "starter"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Empty(harness.Cluster.Changes);
    }

    /// <summary>
    /// A token that is refused after the clone was made is not a refusal: part of the work is done, so the call throws
    /// the rejection and the host retries.
    /// </summary>
    /// <param name="status">The status of the refusal.</param>
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task Create_TokenRefusedAfterTheClone_Throws(int status)
    {
        Harness.Cluster.StatusWhen = request => request.Method == HttpMethod.Put ? status : null;

        await Assert.ThrowsAsync<ProxmoxAccessDeniedException>(
            () => Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None));

        Assert.Equal(1, Harness.Cluster.Count(HttpMethod.Post, "/clone"));
    }

    /// <summary>A name longer than one host name label is refused.</summary>
    [Fact]
    public async Task Create_NameLongerThan63_IsRefused()
    {
        var result = await Harness.Provider.CreateServerAsync(
            ProviderHarness.Create(new string('a', 64)),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.NameInvalid, result.Reason);
    }

    /// <summary>An empty root password is refused before anything is sent.</summary>
    [Fact]
    public async Task Create_EmptyPassword_IsRefusedAsPasswordRejected()
    {
        var context = ProviderHarness.Create() with { RootPassword = " " };

        var result = await Harness.Provider.CreateServerAsync(context, CancellationToken.None);

        Assert.Equal(PanelRefusalReason.PasswordRejected, result.Reason);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>
    /// An image id that is a number but not a template the cluster holds is refused, and so is a machine that is not
    /// a template.
    /// </summary>
    /// <param name="image">The image id.</param>
    [Theory]
    [InlineData("9999")]
    [InlineData("300")]
    public async Task Create_ImageThatIsNotATemplate_IsRefusedAsImageUnknown(string image)
    {
        Harness.Cluster.AddServer(300, "other", 7);

        var result = await Harness.Provider.CreateServerAsync(
            ProviderHarness.Create(imageId: image),
            CancellationToken.None);

        Assert.Equal(PanelRefusalReason.ImageUnknown, result.Reason);
        Assert.Empty(Harness.Cluster.Changes);
    }

    /// <summary>
    /// A task that ends without success is an unfinished create: it throws, and the exception repeats nothing of
    /// the task.
    /// </summary>
    [Fact]
    public async Task Create_TaskFails_ThrowsWithoutThePlatformsSentence()
    {
        Harness.Cluster.FailTasks = true;

        var exception = await Assert.ThrowsAsync<ProxmoxTaskFailedException>(
            () => Harness.Provider.CreateServerAsync(ProviderHarness.Create(DistinctiveName), CancellationToken.None));

        Assert.DoesNotContain(DistinctiveName, exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(DistinctiveName, string.Join('\n', Harness.Log.Lines), StringComparison.Ordinal);
    }

    /// <summary>A task that never ends is waited for a bounded time and then throws.</summary>
    [Fact]
    public async Task Create_TaskNeverEnds_ThrowsAfterTheBoundedWait()
    {
        Harness.Cluster.TasksNeverEnd = true;

        await Assert.ThrowsAsync<ProxmoxTimeoutException>(
            () => Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None));

        Assert.InRange(Harness.Time.Waited.TotalSeconds, 10, 11);
    }

    /// <summary>
    /// A machine under the name that another installation of Hostpanel made for a service with the same id is not this
    /// create's earlier attempt: the name is refused.
    /// </summary>
    [Fact]
    public async Task Create_NameHeldByAnotherInstallation_IsRefusedAsNameInvalid()
    {
        var other = Harness.Cluster.AddServer(100, "web-01", ProviderHarness.ServiceId);
        other.Description = ProxmoxMarkers.Description("0f1e2d3c4b5a6978", ProviderHarness.ServiceId);
        other.Tags = ProxmoxMarkers.ManagedTag("0f1e2d3c4b5a6978");

        var result = await Harness.Provider.CreateServerAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelRefusalReason.NameInvalid, result.Reason);
    }
}
