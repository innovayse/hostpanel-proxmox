namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>The rule for the name of a virtual machine, which is also its host name.</summary>
internal static class ProxmoxNames
{
    /// <summary>The longest name accepted: one host name label.</summary>
    public const int MaxLength = 63;

    /// <summary>The character allowed between letters and digits.</summary>
    private const char Hyphen = '-';

    /// <summary>
    /// Tells whether a name can be a machine name: letters, digits and hyphens, starting and ending with a letter or
    /// a digit.
    /// </summary>
    /// <param name="name">The name, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the name is acceptable.</returns>
    public static bool IsValid(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaxLength)
        {
            return false;
        }

        if (!char.IsAsciiLetterOrDigit(name[0]) || !char.IsAsciiLetterOrDigit(name[^1]))
        {
            return false;
        }

        return name.All(character => char.IsAsciiLetterOrDigit(character) || character == Hyphen);
    }
}
