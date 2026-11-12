using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The rule for a machine name.</summary>
public sealed class ProxmoxNamesTests
{
    /// <summary>Names of letters, digits and inner hyphens are valid.</summary>
    /// <param name="name">The name.</param>
    [Theory]
    [InlineData("web")]
    [InlineData("Web-01")]
    [InlineData("a")]
    public void IsValid_GoodNames_AreAccepted(string name)
    {
        Assert.True(ProxmoxNames.IsValid(name));
    }

    /// <summary>Empty names, edge hyphens, dots, spaces and non ASCII letters are not valid.</summary>
    /// <param name="name">The name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-a")]
    [InlineData("a-")]
    [InlineData("a.b")]
    [InlineData("a b")]
    [InlineData("web-é")]
    public void IsValid_BadNames_AreRefused(string? name)
    {
        Assert.False(ProxmoxNames.IsValid(name));
    }

    /// <summary>The longest name is one host name label.</summary>
    [Fact]
    public void IsValid_Length_StopsAt63()
    {
        Assert.True(ProxmoxNames.IsValid(new string('a', 63)));
        Assert.False(ProxmoxNames.IsValid(new string('a', 64)));
    }
}
