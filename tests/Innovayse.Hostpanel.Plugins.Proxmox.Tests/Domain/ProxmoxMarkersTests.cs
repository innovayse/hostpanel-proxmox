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

    /// <summary>The managed and suspended rules read the tag text without regard to case, and nothing else.</summary>
    [Fact]
    public void IsManagedAndIsSuspended_ReadTheTags()
    {
        Assert.True(ProxmoxMarkers.IsManaged("prod;HostPanel"));
        Assert.False(ProxmoxMarkers.IsManaged("prod;hostpanel-suspended"));
        Assert.True(ProxmoxMarkers.IsSuspended("hostpanel;hostpanel-suspended"));
        Assert.False(ProxmoxMarkers.IsSuspended("hostpanel"));
        Assert.False(ProxmoxMarkers.IsSuspended(null));
    }
}
