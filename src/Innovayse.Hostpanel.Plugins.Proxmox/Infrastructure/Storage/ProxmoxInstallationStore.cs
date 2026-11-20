using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Storage;

/// <summary>
/// Keeps the identity of the installation in the host's plugin store. The identity is made the first time it is asked
/// for and stays for the life of the plugin's data.
/// </summary>
internal sealed class ProxmoxInstallationStore : IProxmoxInstallation
{
    /// <summary>The plugin-wide store the host provides, scoped to this plugin alone.</summary>
    private readonly IPluginStore _store;

    /// <summary>Initializes the store of the identity.</summary>
    /// <param name="store">The plugin-wide store the host provides.</param>
    public ProxmoxInstallationStore(IPluginStore store)
    {
        _store = store;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The identity is read back after it is written, so two first calls at the same moment settle on the one the store
    /// kept last. The store has no write that fails when a value exists, so a call that read its own identity before
    /// the other one wrote could still use a different one; that needs two first operations of a new installation in
    /// the same instant.
    /// </remarks>
    public async Task<string> IdAsync(CancellationToken ct)
    {
        var stored = await _store.GetAsync(ProxmoxMarkKeys.Installation, ct);
        if (stored is not null)
        {
            return stored;
        }

        var made = ProxmoxInstallationIds.Create();
        await _store.SetAsync(ProxmoxMarkKeys.Installation, made, ct);
        return await _store.GetAsync(ProxmoxMarkKeys.Installation, ct) ?? made;
    }
}
