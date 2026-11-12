using System.Text;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// A change to a virtual machine's configuration; a member left <see langword="null"/> is not touched. The cloud-init
/// password is a secret, so the printed form of the record leaves it out.
/// </summary>
/// <param name="Cores">The number of virtual processors to set.</param>
/// <param name="MemoryMiB">The memory in MiB to set.</param>
/// <param name="Tags">The complete tag text to set; an empty text removes every tag.</param>
/// <param name="CloudInitUser">The user the cloud-init password belongs to.</param>
/// <param name="CloudInitPassword">The password to set for the cloud-init user. Secret.</param>
/// <param name="SshPublicKey">A public key to authorize for the cloud-init user, as written in a key file.</param>
internal sealed record ProxmoxConfigChange(
    int? Cores = null,
    int? MemoryMiB = null,
    string? Tags = null,
    string? CloudInitUser = null,
    string? CloudInitPassword = null,
    string? SshPublicKey = null)
{
    /// <summary>The text printed in place of the password.</summary>
    private const string Masked = "***";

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
        builder.Append(CloudInitPassword is null ? NullText : Masked);
        builder.Append(MemberSeparator).Append(nameof(SshPublicKey)).Append(Assign).Append(SshPublicKey);
        return true;
    }
}
