using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Proxmox.Application;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Storage;
using Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Application;

/// <summary>
/// The tracker that tells the operation whether it has changed anything, which decides whether a rejected token is a
/// refusal or an unfinished operation.
/// </summary>
public sealed class ProxmoxChangeTrackerTests
{
    /// <summary>Gets the fake cluster behind the tracker.</summary>
    private FakeProxmox Cluster { get; } = new();

    /// <summary>Builds a tracker over a client of the fake cluster.</summary>
    /// <returns>The tracker.</returns>
    private ProxmoxChangeTracker Tracker()
    {
        return new ProxmoxChangeTracker(Clients.Over(Cluster));
    }

    /// <summary>Reads change nothing, so a tracker that only read has recorded no change.</summary>
    [Fact]
    public async Task Reads_AreNotChanges()
    {
        Cluster.AddServer(100, "web-01", 1);
        var tracker = Tracker();

        await tracker.GetVersionAsync(CancellationToken.None);
        await tracker.ListMachinesAsync(CancellationToken.None);
        await tracker.GetConfigAsync("pve1", 100, CancellationToken.None);

        Assert.False(tracker.HasChanged);
    }

    /// <summary>A write the platform accepted is a change.</summary>
    [Fact]
    public async Task AcceptedWrite_IsAChange()
    {
        Cluster.AddServer(100, "web-01", 1, running: false);
        var tracker = Tracker();

        await tracker.StartAsync("pve1", 100, CancellationToken.None);

        Assert.True(tracker.HasChanged);
    }

    /// <summary>
    /// A write rejected for its token did nothing, so it is not a change and the rejection is passed on.
    /// </summary>
    [Fact]
    public async Task WriteRejectedForItsToken_IsNotAChange()
    {
        Cluster.AddServer(100, "web-01", 1, running: false);
        Cluster.StatusWhen = _ => 403;
        var tracker = Tracker();

        await Assert.ThrowsAsync<ProxmoxAccessDeniedException>(
            () => tracker.StartAsync("pve1", 100, CancellationToken.None));

        Assert.False(tracker.HasChanged);
    }

    /// <summary>
    /// A write that failed in any other way may have been done before it failed, so it counts as a change.
    /// </summary>
    [Fact]
    public async Task WriteThatFailedOtherwise_IsAChange()
    {
        Cluster.AddServer(100, "web-01", 1, running: false);
        Cluster.StatusWhen = _ => 500;
        var tracker = Tracker();

        await Assert.ThrowsAsync<ProxmoxApiException>(() => tracker.StartAsync("pve1", 100, CancellationToken.None));

        Assert.True(tracker.HasChanged);
    }

    /// <summary>A write whose answer never arrived may have been done, so it counts as a change.</summary>
    [Fact]
    public async Task WriteWithoutAnAnswer_IsAChange()
    {
        Cluster.AddServer(100, "web-01", 1, running: false);
        Cluster.Unreachable = true;
        var tracker = Tracker();

        await Assert.ThrowsAsync<ProxmoxUnreachableException>(
            () => tracker.StartAsync("pve1", 100, CancellationToken.None));

        Assert.True(tracker.HasChanged);
    }

    /// <summary>A mark written to the plugin store is a change, and a mark that is only read is not.</summary>
    [Fact]
    public async Task TrackedMarks_WriteIsAChange_ReadIsNot()
    {
        var tracker = Tracker();
        var marks = new ProxmoxTrackedMarks(new ProxmoxMarkStore(new InMemoryPluginStore(), 7), tracker);

        _ = await marks.IsSetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);
        Assert.False(tracker.HasChanged);

        await marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);
        Assert.True(tracker.HasChanged);
    }
}
