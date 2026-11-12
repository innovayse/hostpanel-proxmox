using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// Adds and removes the plugin's tags on a machine. Proxmox VE replaces the whole tag text on a write, so every other
/// tag is carried over.
/// </summary>
internal sealed class ProxmoxTagWriter
{
    /// <summary>The platform the tags are written to.</summary>
    private readonly IProxmoxApi _api;

    /// <summary>Initializes the writer.</summary>
    /// <param name="api">The platform the tags are written to.</param>
    public ProxmoxTagWriter(IProxmoxApi api)
    {
        _api = api;
    }

    /// <summary>Adds a tag; nothing is sent when the machine has it already.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="currentTags">The tag text the machine has now, or <see langword="null"/> for none.</param>
    /// <param name="tag">The tag to add.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the machine carries the tag.</returns>
    public async Task AddAsync(string node, int vmid, string? currentTags, string tag, CancellationToken ct)
    {
        if (ProxmoxTags.Contains(currentTags, tag))
        {
            return;
        }

        await _api.ChangeConfigAsync(node, vmid, new ProxmoxConfigChange(Tags: ProxmoxTags.Add(currentTags, tag)), ct);
    }

    /// <summary>Removes a tag; nothing is sent when the machine does not have it.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="currentTags">The tag text the machine has now, or <see langword="null"/> for none.</param>
    /// <param name="tag">The tag to remove.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the machine no longer carries the tag.</returns>
    public async Task RemoveAsync(string node, int vmid, string? currentTags, string tag, CancellationToken ct)
    {
        if (!ProxmoxTags.Contains(currentTags, tag))
        {
            return;
        }

        await _api.ChangeConfigAsync(
            node,
            vmid,
            new ProxmoxConfigChange(Tags: ProxmoxTags.Remove(currentTags, tag)),
            ct);
    }
}
