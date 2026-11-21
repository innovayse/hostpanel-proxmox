using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The rule for the name of a backup, which is written into its notes.</summary>
public sealed class ProxmoxBackupNotesTests
{
    /// <summary>A plain name is accepted, and so is the longest one.</summary>
    [Fact]
    public void IsValid_PlainName_IsTrue()
    {
        Assert.True(ProxmoxBackupNotes.IsValid("nightly-2026-11-12 run 3"));
        Assert.True(ProxmoxBackupNotes.IsValid(new string('a', ProxmoxBackupNotes.MaxLength)));
    }

    /// <summary>
    /// A name that is missing, blank, padded, too long or holds a control character or a template variable is refused,
    /// because it would not come back from the notes as it went in.
    /// </summary>
    /// <param name="name">The name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" padded")]
    [InlineData("padded ")]
    [InlineData("two\nlines")]
    [InlineData("tab\there")]
    [InlineData("a {{guestname}} variable")]
    public void IsValid_NotAcceptable_IsFalse(string? name)
    {
        Assert.False(ProxmoxBackupNotes.IsValid(name));
    }

    /// <summary>A name longer than the limit is refused.</summary>
    [Fact]
    public void IsValid_TooLong_IsFalse()
    {
        Assert.False(ProxmoxBackupNotes.IsValid(new string('a', ProxmoxBackupNotes.MaxLength + 1)));
    }

    /// <summary>The name is the first line of the notes; no notes, or a blank first line, hold none.</summary>
    /// <param name="notes">The notes of the backup.</param>
    /// <param name="expected">The name, or <see langword="null"/> for none.</param>
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("nightly_1", "nightly_1")]
    [InlineData("nightly_1\nmore", "nightly_1")]
    [InlineData("nightly_1\r\nmore", "nightly_1")]
    [InlineData("\nnightly_1", null)]
    public void NameOf_IsTheFirstLine(string? notes, string? expected)
    {
        Assert.Equal(expected, ProxmoxBackupNotes.NameOf(notes));
    }
}
