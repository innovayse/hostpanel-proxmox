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

    /// <summary>
    /// Prints the record without its secret member, so the generated <c>ToString</c> never reveals it.
    /// </summary>
    /// <param name="builder">The builder the generated <c>ToString</c> is assembling.</param>
    /// <returns>Always <see langword="true"/>: members are written.</returns>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Cores = ").Append(Cores);
        builder.Append(", MemoryMiB = ").Append(MemoryMiB);
        builder.Append(", Tags = ").Append(Tags);
        builder.Append(", CloudInitUser = ").Append(CloudInitUser);
        builder.Append(", CloudInitPassword = ").Append(CloudInitPassword is null ? "null" : Masked);
        builder.Append(", SshPublicKey = ").Append(SshPublicKey);
        return true;
    }
}
