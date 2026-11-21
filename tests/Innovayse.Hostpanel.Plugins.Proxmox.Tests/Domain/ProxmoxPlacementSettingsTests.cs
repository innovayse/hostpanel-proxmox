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

    /// <summary>An option replaces the setting of the same name and leaves the others.</summary>
    [Fact]
    public void WithOptions_ReplacesTheSettingsOfTheSameName()
    {
        var settings = new ProxmoxPlacementSettings("local-lvm", "customers", "pve1", "raw");
        var options = new Dictionary<string, string> { ["clone_storage"] = "fast", ["clone_format"] = "qcow2" };

        var merged = settings.WithOptions(options);

        Assert.Equal(new ProxmoxPlacementSettings("fast", "customers", "pve1", "qcow2"), merged);
    }

    /// <summary>No options, a blank option and a key the plugin does not know leave the settings as they are.</summary>
    [Fact]
    public void WithOptions_NoneBlankOrUnknown_ChangeNothing()
    {
        var settings = new ProxmoxPlacementSettings("local-lvm", null, null, null);

        Assert.Equal(settings, settings.WithOptions(null));
        Assert.Equal(settings, settings.WithOptions(new Dictionary<string, string> { ["clone_storage"] = " " }));
        Assert.Equal(settings, settings.WithOptions(new Dictionary<string, string> { ["region"] = "eu" }));
    }

    /// <summary>Options are judged on their own: only a value that is not an id of its kind is invalid.</summary>
    [Fact]
    public void OptionsAreValid_JudgesTheOptionsOnly()
    {
        Assert.True(ProxmoxPlacementSettings.OptionsAreValid(null));
        Assert.True(ProxmoxPlacementSettings.OptionsAreValid(new Dictionary<string, string> { ["clone_pool"] = "p1" }));
        Assert.True(ProxmoxPlacementSettings.OptionsAreValid(new Dictionary<string, string> { ["other"] = "!!" }));
        Assert.False(
            ProxmoxPlacementSettings.OptionsAreValid(new Dictionary<string, string> { ["clone_pool"] = "_p" }));
        Assert.False(ProxmoxPlacementSettings.OptionsAreValid(
            new Dictionary<string, string> { ["clone_format"] = "iso", ["clone_storage"] = "ok" }));
    }

    /// <summary>The settings are valid when reading them would not throw.</summary>
    [Fact]
    public void AreValid_MatchesWhetherReadThrows()
    {
        Assert.True(new ProxmoxPlacementSettings(null, " ", "pve1", "raw").AreValid());
        Assert.False(new ProxmoxPlacementSettings("bad storage", null, null, null).AreValid());
    }

    /// <summary>
    /// The backup storage is trimmed and kept, none for a blank one, and a value that is not an id throws.
    /// </summary>
    [Fact]
    public void ReadBackupStorage_TrimsBlankIsNoneAndBadThrows()
    {
        Assert.Equal("backups", ProxmoxPlacementSettings.ReadBackupStorage(" backups "));
        Assert.Null(ProxmoxPlacementSettings.ReadBackupStorage(null));
        Assert.Null(ProxmoxPlacementSettings.ReadBackupStorage("  "));
        var thrown = Assert.Throws<ProxmoxSettingException>(() => ProxmoxPlacementSettings.ReadBackupStorage("bad id"));
        Assert.DoesNotContain("bad id", thrown.Message, StringComparison.Ordinal);
    }
}
