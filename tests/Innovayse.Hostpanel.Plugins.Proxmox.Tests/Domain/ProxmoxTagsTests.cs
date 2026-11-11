using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>Reading and editing the tag text.</summary>
public sealed class ProxmoxTagsTests
{
    /// <summary>Every separator Proxmox VE accepts splits tags, and empty entries are dropped.</summary>
    [Fact]
    public void Parse_SplitsOnEverySeparator()
    {
        Assert.Equal(new[] { "a", "b", "c", "d" }, ProxmoxTags.Parse("a;b, c  d;;").ToArray());
        Assert.Empty(ProxmoxTags.Parse(null));
        Assert.Empty(ProxmoxTags.Parse("  "));
    }

    /// <summary>A tag is found without regard to case.</summary>
    [Fact]
    public void Contains_IgnoresCase()
    {
        Assert.True(ProxmoxTags.Contains("Prod;HostPanel", "hostpanel"));
        Assert.False(ProxmoxTags.Contains("prod", "hostpanel"));
    }

    /// <summary>Adding keeps the other tags, and adding a tag that is there changes nothing.</summary>
    [Fact]
    public void Add_KeepsOthersAndIsIdempotent()
    {
        Assert.Equal("prod;hostpanel", ProxmoxTags.Add("prod", "hostpanel"));
        Assert.Equal("hostpanel", ProxmoxTags.Add(null, "hostpanel"));
        Assert.Equal("prod;hostpanel", ProxmoxTags.Add("prod;hostpanel", "HOSTPANEL"));
    }

    /// <summary>Removing keeps the other tags, and removing the last tag leaves an empty text.</summary>
    [Fact]
    public void Remove_KeepsOthers()
    {
        Assert.Equal("prod", ProxmoxTags.Remove("prod;hostpanel", "hostpanel"));
        Assert.Equal(string.Empty, ProxmoxTags.Remove("hostpanel", "hostpanel"));
    }
}
