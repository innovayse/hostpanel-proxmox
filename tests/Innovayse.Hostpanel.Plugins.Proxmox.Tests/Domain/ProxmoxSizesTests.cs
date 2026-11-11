using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The reading of disk size text and the rounding to whole GiB.</summary>
public sealed class ProxmoxSizesTests
{
    /// <summary>A whole number with a unit, or without one, is read in bytes.</summary>
    /// <param name="text">The size text.</param>
    /// <param name="expected">The bytes.</param>
    [Theory]
    [InlineData("32G", 32L * 1024 * 1024 * 1024)]
    [InlineData("512M", 512L * 1024 * 1024)]
    [InlineData("1T", 1024L * 1024 * 1024 * 1024)]
    [InlineData("4K", 4096L)]
    [InlineData("100", 100L)]
    public void ParseDiskSize_ValidText_ReadsBytes(string text, long expected)
    {
        Assert.Equal(expected, ProxmoxSizes.ParseDiskSize(text));
    }

    /// <summary>Text that is not a whole number with an optional unit, or that does not fit, is not a size.</summary>
    /// <param name="text">The size text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("G")]
    [InlineData("1.5T")]
    [InlineData("-5G")]
    [InlineData("12X")]
    [InlineData("99999999999999999T")]
    public void ParseDiskSize_InvalidText_IsNull(string? text)
    {
        Assert.Null(ProxmoxSizes.ParseDiskSize(text));
    }

    /// <summary>A size is rounded up to whole GiB.</summary>
    [Fact]
    public void ToGiBCeiling_RoundsUp()
    {
        Assert.Equal(20, ProxmoxSizes.ToGiBCeiling(20L * ProxmoxSizes.BytesPerGiB));
        Assert.Equal(21, ProxmoxSizes.ToGiBCeiling((20L * ProxmoxSizes.BytesPerGiB) + 1));
    }
}
