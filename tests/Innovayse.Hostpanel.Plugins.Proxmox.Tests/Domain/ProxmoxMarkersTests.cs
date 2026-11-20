using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The marks that tell one installation's machines from other ones.</summary>
public sealed class ProxmoxMarkersTests
{
    /// <summary>The identity of the installation the tests are written for.</summary>
    private const string Installation = "a1b2c3d4e5f60718";

    /// <summary>The identity of another installation that uses the same cluster.</summary>
    private const string Other = "0f1e2d3c4b5a6978";

    /// <summary>
    /// A description is the plugin's own only for exactly the same installation and service, with surrounding white
    /// space and lines below the first ignored.
    /// </summary>
    [Fact]
    public void IsOwnedBy_MatchesTheInstallationAndTheServiceOnly()
    {
        var description = ProxmoxMarkers.Description(Installation, 41);

        Assert.Equal("Managed by Hostpanel installation a1b2c3d4e5f60718, service 41", description);
        Assert.True(ProxmoxMarkers.IsOwnedBy(description + "\nnote of the operator", Installation, 41));
        Assert.True(ProxmoxMarkers.IsOwnedBy("\n  " + description + "  \n", Installation, 41));
        Assert.False(ProxmoxMarkers.IsOwnedBy(description, Installation, 4));
        Assert.False(ProxmoxMarkers.IsOwnedBy(description + "1", Installation, 41));
        Assert.False(ProxmoxMarkers.IsOwnedBy("another machine", Installation, 41));
        Assert.False(ProxmoxMarkers.IsOwnedBy(null, Installation, 41));
    }

    /// <summary>
    /// A machine another installation made for a service with the same id is not this installation's, and neither is
    /// one a 1.0.x version described without an installation.
    /// </summary>
    [Fact]
    public void IsOwnedBy_AnotherInstallationOrTheOldDescription_IsNotOwned()
    {
        Assert.False(ProxmoxMarkers.IsOwnedBy(ProxmoxMarkers.Description(Other, 41), Installation, 41));
        Assert.False(ProxmoxMarkers.IsOwnedBy("Managed by Hostpanel, service 41", Installation, 41));
    }

    /// <summary>
    /// The managed tag names the installation, is read without regard to case and is not any other tag.
    /// </summary>
    [Fact]
    public void IsManaged_ReadsTheTagOfTheInstallationOnly()
    {
        Assert.Equal("hostpanel-a1b2c3d4e5f60718", ProxmoxMarkers.ManagedTag(Installation));
        Assert.True(ProxmoxMarkers.IsManaged("prod;Hostpanel-A1B2C3D4E5F60718", Installation));
        Assert.False(ProxmoxMarkers.IsManaged("prod;" + ProxmoxMarkers.ManagedTag(Other), Installation));
        Assert.False(ProxmoxMarkers.IsManaged("hostpanel;hostpanel-suspended;hostpanel-restart", Installation));
        Assert.False(ProxmoxMarkers.IsManaged(null, Installation));
    }
}
