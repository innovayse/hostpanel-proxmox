using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;

/// <summary>
/// What the plugin remembers about the machines of one cluster: whether a server is suspended, whether a restart is
/// due, and the intent of a rebuild that is running. Proxmox VE has no field for any of it, so the plugin keeps it in
/// the plugin store, keyed by the machine id. A fact is set or absent, and setting or clearing one twice does the same
/// as once, so every operation that uses them stays safe to repeat.
/// </summary>
internal interface IProxmoxMarks
{
    /// <summary>Tells whether a mark is set on a machine.</summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="mark">The mark.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="true"/> when the mark is set.</returns>
    Task<bool> IsSetAsync(int vmid, ProxmoxMark mark, CancellationToken ct);

    /// <summary>Sets a mark on a machine.</summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="mark">The mark.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the mark is stored.</returns>
    Task SetAsync(int vmid, ProxmoxMark mark, CancellationToken ct);

    /// <summary>Clears a mark of a machine.</summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="mark">The mark.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the mark is gone.</returns>
    Task ClearAsync(int vmid, ProxmoxMark mark, CancellationToken ct);

    /// <summary>Reads the intent of a rebuild of a machine.</summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// What the rebuilt machine gets, or <see langword="null"/> when no rebuild of the machine is running.
    /// </returns>
    Task<ProxmoxRebuildIntent?> ReadRebuildAsync(int vmid, CancellationToken ct);

    /// <summary>Records that a rebuild is about to delete a machine, and what the new machine gets after.</summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="intent">The size and the name the rebuilt machine gets.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the intent is stored.</returns>
    Task RecordRebuildAsync(int vmid, ProxmoxRebuildIntent intent, CancellationToken ct);

    /// <summary>Clears the intent of a rebuild, because the new machine is finished.</summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the intent is gone.</returns>
    Task ClearRebuildAsync(int vmid, CancellationToken ct);

    /// <summary>
    /// Clears every mark and the rebuild intent of a machine that is gone, so the keys of a deleted machine do not pile
    /// up in the store and a machine that later gets the same id starts clean.
    /// </summary>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when nothing is left of the machine.</returns>
    Task ClearAllAsync(int vmid, CancellationToken ct);
}
