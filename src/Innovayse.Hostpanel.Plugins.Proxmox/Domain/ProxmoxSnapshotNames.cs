namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The rule for the name of a snapshot. Proxmox VE reads the name as a configuration id, so a name it would refuse is
/// judged here, before any call: the host gets a final refusal instead of a failure that a retry cannot cure. The rule
/// is the narrow one (letters, digits and underscores), so a name this code accepts is one the platform accepts.
/// </summary>
internal static class ProxmoxSnapshotNames
{
    /// <summary>The shortest name accepted, in characters.</summary>
    public const int MinLength = 2;

    /// <summary>The longest name the platform accepts, in characters.</summary>
    public const int MaxLength = 40;

    /// <summary>The character allowed between letters and digits.</summary>
    private const char Underscore = '_';

    /// <summary>
    /// Tells whether a name can be a snapshot name: it starts with a letter and holds letters, digits and underscores.
    /// </summary>
    /// <param name="name">The name, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the name is acceptable.</returns>
    public static bool IsValid(string? name)
    {
        if (name is null || name.Length < MinLength || name.Length > MaxLength || !char.IsAsciiLetter(name[0]))
        {
            return false;
        }

        return name.All(character => char.IsAsciiLetterOrDigit(character) || character == Underscore);
    }
}
