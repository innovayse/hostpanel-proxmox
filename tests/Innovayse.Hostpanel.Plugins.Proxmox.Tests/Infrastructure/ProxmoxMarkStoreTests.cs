using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Storage;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Infrastructure;

/// <summary>The marks and the rebuild intents of the machines in the host's plugin store.</summary>
public sealed class ProxmoxMarkStoreTests
{
    /// <summary>The id of the server the marks are kept for.</summary>
    private const int ServerId = 7;

    /// <summary>Gets the store the marks are kept in.</summary>
    private InMemoryPluginStore Backing { get; } = new();

    /// <summary>A mark that was never set is not set.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task IsSet_NeverSet_IsFalse()
    {
        Assert.False(await Marks().IsSetAsync(100, ProxmoxMark.Suspended, CancellationToken.None));
    }

    /// <summary>Setting a mark writes the key the domain names, and setting it again changes nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Set_WritesTheKeyOnceHoweverOftenItIsRepeated()
    {
        var marks = Marks();

        await marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);
        await marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);

        Assert.True(await marks.IsSetAsync(100, ProxmoxMark.Suspended, CancellationToken.None));
        Assert.Equal(
            ProxmoxMarkKeys.SetValue,
            await Backing.GetAsync(ProxmoxMarkKeys.For(ServerId, 100, ProxmoxMark.Suspended), CancellationToken.None));
    }

    /// <summary>
    /// Clearing a mark removes it only, leaves the other mark and the other machine alone, and is safe to repeat.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Clear_RemovesOnlyThatMark()
    {
        var marks = Marks();
        await marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);
        await marks.SetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None);
        await marks.SetAsync(101, ProxmoxMark.Suspended, CancellationToken.None);

        await marks.ClearAsync(100, ProxmoxMark.Suspended, CancellationToken.None);
        await marks.ClearAsync(100, ProxmoxMark.Suspended, CancellationToken.None);

        Assert.False(await marks.IsSetAsync(100, ProxmoxMark.Suspended, CancellationToken.None));
        Assert.True(await marks.IsSetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None));
        Assert.True(await marks.IsSetAsync(101, ProxmoxMark.Suspended, CancellationToken.None));
    }

    /// <summary>Two servers that have a machine with the same id keep their marks apart.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Marks_OfTwoServers_AreSeparate()
    {
        await Marks().SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);

        var other = new ProxmoxMarkStore(Backing, ServerId + 1);

        Assert.False(await other.IsSetAsync(100, ProxmoxMark.Suspended, CancellationToken.None));
    }

    /// <summary>A rebuild intent is stored, read back, and gone after it is cleared.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Rebuild_RecordReadAndClear()
    {
        var marks = Marks();
        var intent = new ProxmoxRebuildIntent(new ProxmoxSizing(2, 4096, 85899345920), "web-01");
        Assert.Null(await marks.ReadRebuildAsync(100, CancellationToken.None));

        await marks.RecordRebuildAsync(100, intent, CancellationToken.None);

        Assert.Equal(intent, await marks.ReadRebuildAsync(100, CancellationToken.None));

        await marks.ClearRebuildAsync(100, CancellationToken.None);

        Assert.Null(await marks.ReadRebuildAsync(100, CancellationToken.None));
    }

    /// <summary>
    /// Clearing everything of a machine leaves no key of it in the store, and no key of another machine goes with it.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ClearAll_LeavesNoKeyOfTheMachine()
    {
        var marks = Marks();
        await marks.SetAsync(100, ProxmoxMark.Suspended, CancellationToken.None);
        await marks.SetAsync(100, ProxmoxMark.RestartPending, CancellationToken.None);
        await marks.RecordRebuildAsync(
            100,
            new ProxmoxRebuildIntent(new ProxmoxSizing(1, 1024, 1073741824), null),
            CancellationToken.None);
        await marks.SetAsync(101, ProxmoxMark.Suspended, CancellationToken.None);

        await marks.ClearAllAsync(100, CancellationToken.None);

        var left = await Backing.ListKeysAsync(string.Empty, PluginStoreLimits.MaxListLimit, CancellationToken.None);
        Assert.Equal(new[] { ProxmoxMarkKeys.For(ServerId, 101, ProxmoxMark.Suspended) }, left);
    }

    /// <summary>Builds the marks of the server over the backing store.</summary>
    /// <returns>The marks.</returns>
    private ProxmoxMarkStore Marks()
    {
        return new ProxmoxMarkStore(Backing, ServerId);
    }

    /// <summary>
    /// A pending task is stored under its own key and read back, and a kind has no effect on another kind.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Pending_IsRecordedReadAndClearedPerKind()
    {
        var marks = Marks();
        var task = new ProxmoxTask("pve1", "UPID:pve1:1:2:3:vzdump:100:u@pve!t:");
        var pending = new ProxmoxPendingTask("nightly_1", task);

        await marks.RecordPendingAsync(100, ProxmoxPendingKind.Backup, pending, CancellationToken.None);

        Assert.Equal(pending, await marks.ReadPendingAsync(100, ProxmoxPendingKind.Backup, CancellationToken.None));
        Assert.Null(await marks.ReadPendingAsync(100, ProxmoxPendingKind.Restore, CancellationToken.None));
        Assert.Null(await marks.ReadPendingAsync(101, ProxmoxPendingKind.Backup, CancellationToken.None));
        await marks.ClearPendingAsync(100, ProxmoxPendingKind.Backup, CancellationToken.None);
        await marks.ClearPendingAsync(100, ProxmoxPendingKind.Backup, CancellationToken.None);
        Assert.Null(await marks.ReadPendingAsync(100, ProxmoxPendingKind.Backup, CancellationToken.None));
    }

    /// <summary>Clearing everything of a machine removes its pending tasks too.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ClearAll_AlsoRemovesThePendingTasks()
    {
        var marks = Marks();
        var pending = new ProxmoxPendingTask("x", new ProxmoxTask("pve1", "UPID:y"));
        await marks.RecordPendingAsync(100, ProxmoxPendingKind.Restore, pending, CancellationToken.None);
        await marks.RecordPendingAsync(100, ProxmoxPendingKind.Backup, pending, CancellationToken.None);
        await marks.RecordPendingAsync(101, ProxmoxPendingKind.Restore, pending, CancellationToken.None);

        await marks.ClearAllAsync(100, CancellationToken.None);

        var left = await Backing.ListKeysAsync(string.Empty, PluginStoreLimits.MaxListLimit, CancellationToken.None);
        Assert.Equal(new[] { ProxmoxMarkKeys.ForPending(ServerId, 101, ProxmoxPendingKind.Restore) }, left);
    }
}
