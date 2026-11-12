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

    /// <summary>
    /// The managed, suspended and restart rules read the tag text without regard to case, each tag on its own.
    /// </summary>
    [Fact]
    public void IsManagedIsSuspendedAndIsRestartPending_ReadTheTags()
    {
        Assert.True(ProxmoxMarkers.IsManaged("prod;HostPanel"));
        Assert.False(ProxmoxMarkers.IsManaged("prod;hostpanel-suspended"));
        Assert.True(ProxmoxMarkers.IsSuspended("hostpanel;hostpanel-suspended"));
        Assert.False(ProxmoxMarkers.IsSuspended("hostpanel"));
        Assert.False(ProxmoxMarkers.IsSuspended(null));
        Assert.True(ProxmoxMarkers.IsRestartPending("hostpanel;Hostpanel-Restart"));
        Assert.False(ProxmoxMarkers.IsRestartPending("hostpanel;hostpanel-suspended"));
        Assert.False(ProxmoxMarkers.IsRestartPending(null));
    }

    /// <summary>
    /// The size a rebuild records is written in a fixed form on the second line, read back exactly, and the first line
    /// stays the line that says whose machine it is.
    /// </summary>
    [Fact]
    public void DescriptionWithSizing_RoundTripsAndStaysOwned()
    {
        var sizing = new ProxmoxSizing(2, 4096, 85899345920);

        var description = ProxmoxMarkers.Description(41, sizing);

        Assert.Equal(
            "Managed by Hostpanel, service 41\nSize at the last rebuild: cores=2 memory=4096 disk=85899345920",
            description);
        Assert.Equal(sizing, ProxmoxMarkers.RecordedSizing(description));
        Assert.True(ProxmoxMarkers.IsOwnedBy(description, 41));
        Assert.False(ProxmoxMarkers.IsOwnedBy(description, 4));
    }

    /// <summary>
    /// Text that is not a complete size line the plugin wrote records no size: no description, no size line, a missing
    /// member, a member that is not a number, a size of zero and a number that does not fit.
    /// </summary>
    /// <param name="description">The description.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Managed by Hostpanel, service 41")]
    [InlineData("Size at the last rebuild: cores=2 memory=4096")]
    [InlineData("Size at the last rebuild: cores=x memory=4096 disk=1024")]
    [InlineData("Size at the last rebuild: cores=0 memory=4096 disk=1024")]
    [InlineData("Size at the last rebuild: cores=2 memory=4096 disk=0")]
    [InlineData("Size at the last rebuild: cores=2147483648 memory=4096 disk=1024")]
    public void RecordedSizing_NotACompleteSizeLine_IsNull(string? description)
    {
        Assert.Null(ProxmoxMarkers.RecordedSizing(description));
    }
}
