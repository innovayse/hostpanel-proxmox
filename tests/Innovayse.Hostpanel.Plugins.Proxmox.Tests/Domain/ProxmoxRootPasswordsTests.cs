using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The rule for a root password.</summary>
public sealed class ProxmoxRootPasswordsTests
{
    /// <summary>Passwords that are empty, blank or hold a control character are not acceptable.</summary>
    /// <param name="password">The password.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a\nb")]
    [InlineData("a\tb")]
    public void IsAcceptable_Bad_IsFalse(string? password)
    {
        Assert.False(ProxmoxRootPasswords.IsAcceptable(password));
    }

    /// <summary>A password with spaces and symbols is acceptable.</summary>
    [Fact]
    public void IsAcceptable_Plain_IsTrue()
    {
        Assert.True(ProxmoxRootPasswords.IsAcceptable("pa ss&w0rd!"));
    }
}
