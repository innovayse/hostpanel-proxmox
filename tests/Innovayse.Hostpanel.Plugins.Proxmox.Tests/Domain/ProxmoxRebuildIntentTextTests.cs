using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The text a rebuild intent is kept as in the plugin store.</summary>
public sealed class ProxmoxRebuildIntentTextTests
{
    /// <summary>An intent is written in a fixed form and read back exactly.</summary>
    [Fact]
    public void WriteAndRead_RoundTrip()
    {
        var intent = new ProxmoxRebuildIntent(new ProxmoxSizing(2, 4096, 85899345920), "web-01");

        var text = ProxmoxRebuildIntentText.Write(intent);

        Assert.Equal("cores=2 memory=4096 disk=85899345920 name=web-01", text);
        Assert.Equal(intent, ProxmoxRebuildIntentText.Read(text));
    }

    /// <summary>A machine without a name is written without the name part and read back without one.</summary>
    [Fact]
    public void WriteAndRead_NoName_LeavesTheNamePartOut()
    {
        var intent = new ProxmoxRebuildIntent(new ProxmoxSizing(1, 1024, 1073741824), null);

        var text = ProxmoxRebuildIntentText.Write(intent);

        Assert.Equal("cores=1 memory=1024 disk=1073741824", text);
        Assert.Equal(intent, ProxmoxRebuildIntentText.Read(text));
    }

    /// <summary>A name that is not a machine name is not written and not read.</summary>
    [Fact]
    public void WriteAndRead_NameThatIsNotAMachineName_IsLeftOut()
    {
        var written = ProxmoxRebuildIntentText.Write(
            new ProxmoxRebuildIntent(new ProxmoxSizing(1, 1024, 1073741824), "my machine"));
        var read = ProxmoxRebuildIntentText.Read("cores=1 memory=1024 disk=1073741824 name=-bad-");

        Assert.DoesNotContain("name", written, StringComparison.Ordinal);
        Assert.Null(read?.Name);
    }

    /// <summary>
    /// Text that is not a complete size the plugin wrote records no intent: no text, a missing member, a member that
    /// is not a number, a size of zero and a number that does not fit.
    /// </summary>
    /// <param name="text">The stored text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("cores=2 memory=4096")]
    [InlineData("cores=x memory=4096 disk=1024")]
    [InlineData("cores=0 memory=4096 disk=1024")]
    [InlineData("cores=2 memory=4096 disk=0")]
    [InlineData("cores=2147483648 memory=4096 disk=1024")]
    [InlineData("cores=-2 memory=4096 disk=1024")]
    public void Read_NotACompleteSize_IsNull(string? text)
    {
        Assert.Null(ProxmoxRebuildIntentText.Read(text));
    }
}
