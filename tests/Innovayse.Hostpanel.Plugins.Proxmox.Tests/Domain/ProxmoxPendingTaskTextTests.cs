using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The text a pending task is kept as in the plugin store.</summary>
public sealed class ProxmoxPendingTaskTextTests
{
    /// <summary>A pending task is written in a fixed form and read back exactly.</summary>
    [Fact]
    public void WriteAndRead_RoundTrip()
    {
        var task = new ProxmoxTask("pve1", "UPID:pve1:0001:0002:0003:vzdump:100:u@pve!t:");
        var pending = new ProxmoxPendingTask("nightly_1", task);

        var text = ProxmoxPendingTaskText.Write(pending);

        Assert.Equal("pve1\nUPID:pve1:0001:0002:0003:vzdump:100:u@pve!t:\nnightly_1", text);
        Assert.Equal(pending, ProxmoxPendingTaskText.Read(text));
    }

    /// <summary>The name comes last and is read as the rest of the text, so it may hold a line break.</summary>
    [Fact]
    public void WriteAndRead_NameWithALineBreak_RoundTrips()
    {
        var pending = new ProxmoxPendingTask("two\nlines", new ProxmoxTask("pve1", "UPID:x"));

        Assert.Equal(pending, ProxmoxPendingTaskText.Read(ProxmoxPendingTaskText.Write(pending)));
    }

    /// <summary>Text that does not hold a node, a task id and a name records no task.</summary>
    /// <param name="text">The stored text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pve1")]
    [InlineData("pve1\nUPID:x")]
    [InlineData("\nUPID:x\nname")]
    [InlineData("pve1\n\nname")]
    [InlineData("pve1\nUPID:x\n")]
    public void Read_NotACompleteTask_IsNull(string? text)
    {
        Assert.Null(ProxmoxPendingTaskText.Read(text));
    }
}
