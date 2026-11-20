using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Storage;

/// <summary>
/// Keeps the marks and the rebuild intents of the machines of one cluster in the host's plugin store. A mark is a key
/// that is present or absent, and the intent is a key that holds the size and the name. The keys are named by
/// <see cref="ProxmoxMarkKeys"/>.
/// </summary>
internal sealed class ProxmoxMarkStore : IProxmoxMarks
{
    /// <summary>The plugin-wide store the host provides, scoped to this plugin alone.</summary>
    private readonly IPluginStore _store;

    /// <summary>The host's id of the server the cluster is saved as; it keeps two clusters apart.</summary>
    private readonly int _serverId;

    /// <summary>Initializes the store of marks of one cluster.</summary>
    /// <param name="store">The plugin-wide store the host provides.</param>
    /// <param name="serverId">The host's id of the server the cluster is saved as.</param>
    public ProxmoxMarkStore(IPluginStore store, int serverId)
    {
        _store = store;
        _serverId = serverId;
    }

    /// <inheritdoc/>
    public async Task<bool> IsSetAsync(int vmid, ProxmoxMark mark, CancellationToken ct)
    {
        return await _store.GetAsync(ProxmoxMarkKeys.For(_serverId, vmid, mark), ct) is not null;
    }

    /// <inheritdoc/>
    public Task SetAsync(int vmid, ProxmoxMark mark, CancellationToken ct)
    {
        return _store.SetAsync(ProxmoxMarkKeys.For(_serverId, vmid, mark), ProxmoxMarkKeys.SetValue, ct);
    }

    /// <inheritdoc/>
    public async Task ClearAsync(int vmid, ProxmoxMark mark, CancellationToken ct)
    {
        _ = await _store.RemoveAsync(ProxmoxMarkKeys.For(_serverId, vmid, mark), ct);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxRebuildIntent?> ReadRebuildAsync(int vmid, CancellationToken ct)
    {
        return ProxmoxRebuildIntentText.Read(await _store.GetAsync(ProxmoxMarkKeys.ForRebuild(_serverId, vmid), ct));
    }

    /// <inheritdoc/>
    public Task RecordRebuildAsync(int vmid, ProxmoxRebuildIntent intent, CancellationToken ct)
    {
        var key = ProxmoxMarkKeys.ForRebuild(_serverId, vmid);
        return _store.SetAsync(key, ProxmoxRebuildIntentText.Write(intent), ct);
    }

    /// <inheritdoc/>
    public async Task ClearRebuildAsync(int vmid, CancellationToken ct)
    {
        _ = await _store.RemoveAsync(ProxmoxMarkKeys.ForRebuild(_serverId, vmid), ct);
    }

    /// <inheritdoc/>
    public async Task ClearAllAsync(int vmid, CancellationToken ct)
    {
        foreach (var mark in Enum.GetValues<ProxmoxMark>())
        {
            await ClearAsync(vmid, mark, ct);
        }

        await ClearRebuildAsync(vmid, ct);
    }
}
