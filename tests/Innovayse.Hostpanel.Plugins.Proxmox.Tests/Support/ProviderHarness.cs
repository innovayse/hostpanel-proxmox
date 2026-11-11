using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Application;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>
/// The provider wired the way the host wires it, with the real classes and only the outside faked: a fake cluster
/// behind a
/// fake transport, a recording logger and a clock that moves only when the plugin waits. It also builds the contexts
/// the
/// tests send.
/// </summary>
internal sealed class ProviderHarness
{
    /// <summary>The moment the clock starts at.</summary>
    public static readonly DateTimeOffset Now = new(2026, 11, 12, 9, 30, 0, TimeSpan.Zero);

    /// <summary>The token id every sample server uses; synthetic.</summary>
    public const string TokenId = "hostpanel@pve!panel";

    /// <summary>The token secret every sample server uses; synthetic.</summary>
    public const string TokenSecret = "3f9a-synthetic-token-secret";

    /// <summary>The root password every sample create uses; synthetic.</summary>
    public const string RootPassword = "Sample-root-pass-7312";

    /// <summary>The host's id of the service every sample context is for.</summary>
    public const int ServiceId = 41;

    /// <summary>The id of the template the fake cluster starts with.</summary>
    public const int TemplateVmid = 9000;

    /// <summary>The plans setting every harness starts with: two plans.</summary>
    public const string SamplePlans = "starter, 1, 1024, 20\nbusiness, 2, 4096, 80";

    /// <summary>Initializes the harness with a cluster that holds one template, <c>debian-12</c>.</summary>
    /// <param name="plans">The text of the plans setting, or <see langword="null"/> for none.</param>
    public ProviderHarness(string? plans = SamplePlans)
    {
        Cluster = new FakeProxmox();
        Cluster.AddTemplate(TemplateVmid, "debian-12");
        Transport = new FakePanelTransport(Cluster);
        Log = new RecordingLogger<ProxmoxVirtualServerProvider>();
        Time = new SteppingTimeProvider(Now);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["integration:proxmox:plans"] = plans })
            .Build();
        Provider = new ProxmoxVirtualServerProvider(configuration, Log, Transport, Time, Timing);
    }

    /// <summary>Gets the timing the harness runs with: a one second pause and a ten second wait.</summary>
    public static ProxmoxTiming Timing { get; } = new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10));

    /// <summary>Gets the fake cluster.</summary>
    public FakeProxmox Cluster { get; }

    /// <summary>Gets the fake transport.</summary>
    public FakePanelTransport Transport { get; }

    /// <summary>Gets the logger the provider writes to.</summary>
    public RecordingLogger<ProxmoxVirtualServerProvider> Log { get; }

    /// <summary>Gets the clock.</summary>
    public SteppingTimeProvider Time { get; }

    /// <summary>Gets the provider under test.</summary>
    public ProxmoxVirtualServerProvider Provider { get; }

    /// <summary>Builds the saved server of the fake cluster, reached over HTTPS on the default port.</summary>
    /// <returns>The server connection.</returns>
    public static PanelServerConnection Server()
    {
        return new PanelServerConnection(
            7,
            "pve-test",
            "pve.example.test",
            null,
            null,
            true,
            TokenId,
            null,
            TokenSecret);
    }

    /// <summary>Builds the service of a machine.</summary>
    /// <param name="vmid">The id of the machine, which is the reference.</param>
    /// <returns>The service.</returns>
    public static PanelService Service(int vmid)
    {
        return new PanelService(ServiceId, ProxmoxVmIds.Format(vmid));
    }

    /// <summary>Builds the context of an operation on a machine.</summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The context.</returns>
    public static PanelAccountContext Account(int vmid)
    {
        return new PanelAccountContext(Server(), Service(vmid));
    }

    /// <summary>Builds a create.</summary>
    /// <param name="name">The name of the server.</param>
    /// <param name="plan">The plan name.</param>
    /// <param name="imageId">The id of the template.</param>
    /// <param name="sshPublicKey">The public key to authorize, or <see langword="null"/> for none.</param>
    /// <returns>The create context, for a service that has no reference yet.</returns>
    public static VirtualServerCreateContext Create(
        string name = "web-01",
        string plan = "starter",
        string imageId = "9000",
        string? sshPublicKey = null)
    {
        return new VirtualServerCreateContext(
            Server(),
            new PanelService(ServiceId, null),
            new PanelClientRef("client-1", null, null),
            new PanelPackage(plan),
            imageId,
            name,
            RootPassword,
            sshPublicKey);
    }

    /// <summary>Builds a suspend.</summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The context.</returns>
    public static PanelSuspendContext Suspend(int vmid)
    {
        return new PanelSuspendContext(Server(), Service(vmid), "overdue");
    }

    /// <summary>Builds a terminate.</summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The context.</returns>
    public static PanelTerminateContext Terminate(int vmid)
    {
        return new PanelTerminateContext(Server(), Service(vmid), "cancelled");
    }

    /// <summary>Builds a plan change.</summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="plan">The plan name.</param>
    /// <returns>The context.</returns>
    public static PanelChangePackageContext ChangePlan(int vmid, string plan)
    {
        return new PanelChangePackageContext(Server(), Service(vmid), new PanelPackage(plan));
    }

    /// <summary>Builds a rebuild.</summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="imageId">The id of the template.</param>
    /// <returns>The context.</returns>
    public static VirtualServerRebuildContext Rebuild(int vmid, string imageId = "9000")
    {
        return new VirtualServerRebuildContext(Server(), Service(vmid), imageId, RootPassword);
    }
}
