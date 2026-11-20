using Hostpanel.Sdk.Plugins.Store;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Storage;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Infrastructure;

/// <summary>The identity of the installation in the host's plugin store.</summary>
public sealed class ProxmoxInstallationStoreTests
{
    /// <summary>Gets the store the identity is kept in.</summary>
    private InMemoryPluginStore Backing { get; } = new();

    /// <summary>The first call makes an identity and keeps it, and every later call answers the same one.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Id_FirstCall_MakesAndKeepsOne()
    {
        var installation = new ProxmoxInstallationStore(Backing);

        var first = await installation.IdAsync(CancellationToken.None);
        var second = await installation.IdAsync(CancellationToken.None);

        Assert.Equal(16, first.Length);
        Assert.Equal(first, second);
        Assert.Equal(first, await Backing.GetAsync(ProxmoxMarkKeys.Installation, CancellationToken.None));
    }

    /// <summary>An identity that is stored already is the one answered, also by a store object made later.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Id_StoredAlready_IsKept()
    {
        await Backing.SetAsync(ProxmoxMarkKeys.Installation, "a1b2c3d4e5f60718", CancellationToken.None);

        var id = await new ProxmoxInstallationStore(Backing).IdAsync(CancellationToken.None);

        Assert.Equal("a1b2c3d4e5f60718", id);
    }
}
