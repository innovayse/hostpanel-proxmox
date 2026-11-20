using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>Reading the placement settings of a clone, and what the placement says about nodes.</summary>
public sealed class ProxmoxPlacementSettingsTests
{
    /// <summary>Missing and blank settings leave every choice to the platform.</summary>
    /// <param name="text">The text of every setting.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Read_MissingOrBlank_IsNoPlacement(string? text)
    {
        var placement = new ProxmoxPlacementSettings(text, text, text, text).Read();

        Assert.Equal(ProxmoxPlacement.None, placement);
    }

    /// <summary>Values are trimmed and kept.</summary>
    [Fact]
    public void Read_ValidValues_AreTrimmedAndKept()
    {
        var placement = new ProxmoxPlacementSettings(" local-lvm ", "pool_1.a", "pve2", " raw ").Read();

        Assert.Equal(new ProxmoxPlacement("local-lvm", "pool_1.a", "pve2", "raw"), placement);
    }

    /// <summary>Every format the platform makes on a file storage is accepted.</summary>
    /// <param name="format">The format.</param>
    [Theory]
    [InlineData("raw")]
    [InlineData("qcow2")]
    [InlineData("vmdk")]
    public void Read_KnownFormat_IsAccepted(string format)
    {
        Assert.Equal(format, new ProxmoxPlacementSettings(null, null, null, format).Read().Format);
    }

    /// <summary>A value that is not an id of its kind is a mistake in the settings, named without the value.</summary>
    /// <param name="storage">The storage setting.</param>
    /// <param name="pool">The pool setting.</param>
    /// <param name="node">The node setting.</param>
    /// <param name="format">The format setting.</param>
    [Theory]
    [InlineData("9x", null, null, null)]
    [InlineData("a b", null, null, null)]
    [InlineData("a;b", null, null, null)]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", null, null, null)]
    [InlineData(null, "_pool", null, null)]
    [InlineData(null, null, "pve.2", null)]
    [InlineData(null, null, null, "QCOW2")]
    public void Read_NotAnIdOfItsKind_Throws(string? storage, string? pool, string? node, string? format)
    {
        var thrown = Assert.Throws<ProxmoxSettingException>(
            () => new ProxmoxPlacementSettings(storage, pool, node, format).Read());

        var value = storage ?? pool ?? node ?? format ?? string.Empty;
        Assert.DoesNotContain(value, thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>The node of a clone is the target when set and the template's otherwise.</summary>
    [Fact]
    public void NodeOf_TargetOrTemplateNode()
    {
        Assert.Equal("pve2", new ProxmoxPlacement(null, null, "pve2", null).NodeOf("pve1"));
        Assert.Equal("pve1", ProxmoxPlacement.None.NodeOf("pve1"));
    }

    /// <summary>A clone moves only when the target differs from the template's node.</summary>
    [Fact]
    public void MovesFrom_OnlyForAnotherNode()
    {
        Assert.True(new ProxmoxPlacement(null, null, "pve2", null).MovesFrom("pve1"));
        Assert.False(new ProxmoxPlacement(null, null, "pve1", null).MovesFrom("pve1"));
        Assert.False(ProxmoxPlacement.None.MovesFrom("pve1"));
    }
}
