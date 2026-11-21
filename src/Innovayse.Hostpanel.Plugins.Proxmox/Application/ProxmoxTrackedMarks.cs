using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// Hands every read and write of the marks to the plugin store and tells the <see cref="ProxmoxChangeTracker"/> about
/// each write. A mark is set before the cluster is called (a suspension, a restart that is due, a rebuild that is about
/// to delete), so a token the platform rejects after it leaves the operation half done, which the host retries, and
/// is not a final refusal. A write counts even when it fails, because the store may have kept it.
/// </summary>
internal sealed class ProxmoxTrackedMarks : IProxmoxMarks
{
    /// <summary>The marks of the cluster in the plugin store.</summary>
    private readonly IProxmoxMarks _marks;

    /// <summary>Remembers that the operation changed something.</summary>
    private readonly ProxmoxChangeTracker _changes;

    /// <summary>Initializes the tracked marks.</summary>
    /// <param name="marks">The marks of the cluster in the plugin store.</param>
    /// <param name="changes">Remembers that the operation changed something.</param>
    public ProxmoxTrackedMarks(IProxmoxMarks marks, ProxmoxChangeTracker changes)
    {
        _marks = marks;
        _changes = changes;
    }

    /// <inheritdoc/>
    public Task<bool> IsSetAsync(int vmid, ProxmoxMark mark, CancellationToken ct)
    {
        return _marks.IsSetAsync(vmid, mark, ct);
    }

    /// <inheritdoc/>
    public Task SetAsync(int vmid, ProxmoxMark mark, CancellationToken ct)
    {
        _changes.RecordChange();
        return _marks.SetAsync(vmid, mark, ct);
    }

    /// <inheritdoc/>
    public Task ClearAsync(int vmid, ProxmoxMark mark, CancellationToken ct)
    {
        _changes.RecordChange();
        return _marks.ClearAsync(vmid, mark, ct);
    }

    /// <inheritdoc/>
    public Task<ProxmoxRebuildIntent?> ReadRebuildAsync(int vmid, CancellationToken ct)
    {
        return _marks.ReadRebuildAsync(vmid, ct);
    }

    /// <inheritdoc/>
    public Task RecordRebuildAsync(int vmid, ProxmoxRebuildIntent intent, CancellationToken ct)
    {
        _changes.RecordChange();
        return _marks.RecordRebuildAsync(vmid, intent, ct);
    }

    /// <inheritdoc/>
    public Task ClearRebuildAsync(int vmid, CancellationToken ct)
    {
        _changes.RecordChange();
        return _marks.ClearRebuildAsync(vmid, ct);
    }

    /// <inheritdoc/>
    public Task<string?> ReadRestoreIntentAsync(int vmid, CancellationToken ct)
    {
        return _marks.ReadRestoreIntentAsync(vmid, ct);
    }

    /// <inheritdoc/>
    public Task RecordRestoreIntentAsync(int vmid, string name, CancellationToken ct)
    {
        _changes.RecordChange();
        return _marks.RecordRestoreIntentAsync(vmid, name, ct);
    }

    /// <inheritdoc/>
    public Task ClearRestoreIntentAsync(int vmid, CancellationToken ct)
    {
        _changes.RecordChange();
        return _marks.ClearRestoreIntentAsync(vmid, ct);
    }

    /// <inheritdoc/>
    public Task<ProxmoxPendingTask?> ReadPendingAsync(int vmid, ProxmoxPendingKind kind, CancellationToken ct)
    {
        return _marks.ReadPendingAsync(vmid, kind, ct);
    }

    /// <inheritdoc/>
    public Task RecordPendingAsync(int vmid, ProxmoxPendingKind kind, ProxmoxPendingTask pending, CancellationToken ct)
    {
        _changes.RecordChange();
        return _marks.RecordPendingAsync(vmid, kind, pending, ct);
    }

    /// <inheritdoc/>
    public Task ClearPendingAsync(int vmid, ProxmoxPendingKind kind, CancellationToken ct)
    {
        _changes.RecordChange();
        return _marks.ClearPendingAsync(vmid, kind, ct);
    }

    /// <inheritdoc/>
    public Task ClearAllAsync(int vmid, CancellationToken ct)
    {
        _changes.RecordChange();
        return _marks.ClearAllAsync(vmid, ct);
    }
}
