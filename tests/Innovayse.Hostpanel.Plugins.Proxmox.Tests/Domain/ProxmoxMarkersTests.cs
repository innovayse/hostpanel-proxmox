using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The marks that tell the plugin machines from other ones.</summary>
public sealed class ProxmoxMarkersTests
{
    /// <summary>
    /// A description is the plugin's own only for exactly the same service, with surrounding white space ignored.
    /// </summary>
    [Fact]
    public void IsOwnedBy_MatchesTheServiceOnly()
    {
        var description = ProxmoxMarkers.Description(41);

        Assert.True(ProxmoxMarkers.IsOwnedBy(description + "\n", 41));
        Assert.False(ProxmoxMarkers.IsOwnedBy(description, 4));
        Assert.False(ProxmoxMarkers.IsOwnedBy(description + "1", 41));
        Assert.False(ProxmoxMarkers.IsOwnedBy("another machine", 41));
        Assert.False(ProxmoxMarkers.IsOwnedBy(null, 41));
    }
}
