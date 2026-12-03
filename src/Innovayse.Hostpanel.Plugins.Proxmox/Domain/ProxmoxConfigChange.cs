using System.Text;
using Hostpanel.Sdk.Plugins.Diagnostics;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// A change to a virtual machine's configuration; a member left <see langword="null"/> is not touched. The cloud-init
/// password is a secret, so the printed form of the record leaves it out.
/// </summary>
/// <param name="Cores">The number of virtual processors to set.</param>
/// <param name="MemoryMiB">The memory in MiB to set.</param>
/// <param name="Tags">The complete tag text to set.</param>
/// <param name="CloudInitUser">The user the cloud-init password belongs to.</param>
/// <param name="CloudInitPassword">The password to set for the cloud-init user. Secret.</param>
/// <param name="SshPublicKey">A public key to authorize for the cloud-init user, as written in a key file.</param>
/// <param name="Net0">The complete configuration text of the first network interface to set.</param>
/// <param name="CpuLimit">The processor time cap to set, in whole processors.</param>
/// <param name="CpuUnits">The processor weight to set.</param>
/// <param name="DiskKey">The key of the disk whose configuration text is set, such as <c>scsi0</c>.</param>
/// <param name="DiskSpec">The complete configuration text of that disk.</param>
/// <param name="IpConfig">The cloud-init setting <c>ipconfig0</c> to set.</param>
/// <param name="Nameserver">The cloud-init name servers to set.</param>
/// <param name="SearchDomain">The cloud-init search domain to set.</param>
internal sealed record ProxmoxConfigChange(
    int? Cores = null,
    int? MemoryMiB = null,
    string? Tags = null,
    string? CloudInitUser = null,
    string? CloudInitPassword = null,
    string? SshPublicKey = null,
    string? Net0 = null,
    int? CpuLimit = null,
    int? CpuUnits = null,
    string? DiskKey = null,
    string? DiskSpec = null,
    string? IpConfig = null,
    string? Nameserver = null,
    string? SearchDomain = null)
{
    /// <summary>
    /// Gets a value indicating whether the change sets nothing, so a call that would only repeat the machine's own
    /// configuration can be left out.
    /// </summary>
    public bool IsEmpty => this == new ProxmoxConfigChange();

    /// <summary>The text printed for a member that is not set.</summary>
    private const string NullText = "null";

    /// <summary>The text between the name of a member and its value.</summary>
    private const string Assign = " = ";

    /// <summary>The text between two members.</summary>
    private const string MemberSeparator = ", ";

    /// <summary>
    /// Prints the record without its secret member, so the generated <c>ToString</c> never reveals it.
    /// </summary>
    /// <param name="builder">The builder the generated <c>ToString</c> is assembling.</param>
    /// <returns>Always <see langword="true"/>: members are written.</returns>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Cores)).Append(Assign).Append(Cores);
        builder.Append(MemberSeparator).Append(nameof(MemoryMiB)).Append(Assign).Append(MemoryMiB);
        builder.Append(MemberSeparator).Append(nameof(Tags)).Append(Assign).Append(Tags);
        builder.Append(MemberSeparator).Append(nameof(CloudInitUser)).Append(Assign).Append(CloudInitUser);
        builder.Append(MemberSeparator).Append(nameof(CloudInitPassword)).Append(Assign);
        builder.Append(CloudInitPassword is null ? NullText : SecretMask.Text);
        builder.Append(MemberSeparator).Append(nameof(SshPublicKey)).Append(Assign).Append(SshPublicKey);
        builder.Append(MemberSeparator).Append(nameof(Net0)).Append(Assign).Append(Net0);
        builder.Append(MemberSeparator).Append(nameof(CpuLimit)).Append(Assign).Append(CpuLimit);
        builder.Append(MemberSeparator).Append(nameof(CpuUnits)).Append(Assign).Append(CpuUnits);
        builder.Append(MemberSeparator).Append(nameof(DiskKey)).Append(Assign).Append(DiskKey);
        builder.Append(MemberSeparator).Append(nameof(DiskSpec)).Append(Assign).Append(DiskSpec);
        builder.Append(MemberSeparator).Append(nameof(IpConfig)).Append(Assign).Append(IpConfig);
        builder.Append(MemberSeparator).Append(nameof(Nameserver)).Append(Assign).Append(Nameserver);
        builder.Append(MemberSeparator).Append(nameof(SearchDomain)).Append(Assign).Append(SearchDomain);
        return true;
    }
}
