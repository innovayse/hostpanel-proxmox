using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Domain;

/// <summary>The printed form of a configuration change.</summary>
public sealed class ProxmoxConfigChangeTests
{
    /// <summary>The printed form shows what is set and never the password.</summary>
    [Fact]
    public void ToString_HidesThePassword()
    {
        var text = new ProxmoxConfigChange(2, 2048, null, "root", "Secret-pass-1", null).ToString();

        Assert.DoesNotContain("Secret-pass-1", text, StringComparison.Ordinal);
        Assert.Contains("Cores = 2", text, StringComparison.Ordinal);
        Assert.Contains("***", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The printed form lists every member in order, with the password masked and a missing value empty.
    /// </summary>
    [Fact]
    public void ToString_ListsEveryMemberInOrder()
    {
        var text = new ProxmoxConfigChange(2, 2048, null, "root", "Secret-pass-1", null).ToString();

        Assert.Equal(
            "ProxmoxConfigChange { Cores = 2, MemoryMiB = 2048, Tags = , CloudInitUser = root, "
            + "CloudInitPassword = ***, SshPublicKey = , Net0 = , CpuLimit = , CpuUnits = , DiskKey = , DiskSpec = , "
            + "IpConfig = , Nameserver = , SearchDomain =  }",
            text);
    }
}
