using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The identity of an installation.</summary>
public sealed class ProxmoxInstallationIdsTests
{
    /// <summary>An identity is 16 lower case hexadecimal characters, which a tag and a description carry as they are.</summary>
    [Fact]
    public void Create_IsSixteenLowerCaseHexCharacters()
    {
        var id = ProxmoxInstallationIds.Create();

        Assert.Equal(16, id.Length);
        Assert.All(id, character => Assert.True(char.IsAsciiHexDigitLower(character)));
    }

    /// <summary>Two identities made one after the other differ, so two installations do not share one.</summary>
    [Fact]
    public void Create_TwoCalls_Differ()
    {
        Assert.NotEqual(ProxmoxInstallationIds.Create(), ProxmoxInstallationIds.Create());
    }
}
