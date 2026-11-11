using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The rule for a machine id.</summary>
public sealed class ProxmoxVmIdsTests
{
    /// <summary>Ids inside the range the platform uses are read.</summary>
    [Fact]
    public void TryParse_InRange_ReadsTheId()
    {
        Assert.True(ProxmoxVmIds.TryParse("100", out var low));
        Assert.True(ProxmoxVmIds.TryParse("999999999", out var high));
        Assert.Equal(100, low);
        Assert.Equal(999999999, high);
    }

    /// <summary>Text that is not a plain whole number in range is not an id.</summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("99")]
    [InlineData("1000000000")]
    [InlineData("-100")]
    [InlineData("+100")]
    [InlineData(" 100")]
    [InlineData("1e3")]
    [InlineData("web-01")]
    public void TryParse_Otherwise_IsFalse(string? text)
    {
        Assert.False(ProxmoxVmIds.TryParse(text, out _));
    }
}
