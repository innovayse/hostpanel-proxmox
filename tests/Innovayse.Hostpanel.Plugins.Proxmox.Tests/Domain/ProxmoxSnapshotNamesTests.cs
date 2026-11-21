using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The rule for the name of a snapshot.</summary>
public sealed class ProxmoxSnapshotNamesTests
{
    /// <summary>A name that starts with a letter and holds letters, digits and underscores is accepted.</summary>
    /// <param name="name">The name.</param>
    [Theory]
    [InlineData("ab")]
    [InlineData("before_upgrade")]
    [InlineData("Snap2026_11")]
    public void IsValid_Acceptable_IsTrue(string name)
    {
        Assert.True(ProxmoxSnapshotNames.IsValid(name));
    }

    /// <summary>The longest name is 40 characters, and the shortest is 2.</summary>
    [Fact]
    public void IsValid_LengthLimits_AreHeld()
    {
        Assert.True(ProxmoxSnapshotNames.IsValid(new string('a', ProxmoxSnapshotNames.MaxLength)));
        Assert.False(ProxmoxSnapshotNames.IsValid(new string('a', ProxmoxSnapshotNames.MaxLength + 1)));
        Assert.False(ProxmoxSnapshotNames.IsValid(new string('a', ProxmoxSnapshotNames.MinLength - 1)));
    }

    /// <summary>A name that is missing, starts with a digit or holds another character is refused.</summary>
    /// <param name="name">The name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1abc")]
    [InlineData("_abc")]
    [InlineData("with space")]
    [InlineData("with-hyphen")]
    [InlineData("dot.ted")]
    [InlineData("slash/ed")]
    public void IsValid_NotAcceptable_IsFalse(string? name)
    {
        Assert.False(ProxmoxSnapshotNames.IsValid(name));
    }
}
