namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The rule for the name of a backup. The name is written into the notes of the backup, which is how a repeat of the
/// same request finds the backup it made. The platform expands <c>{{variables}}</c> in a notes template and lists only
/// the first line of the notes, so a name that holds either would not come back as it went in and is refused.
/// </summary>
internal static class ProxmoxBackupNotes
{
    /// <summary>
    /// The longest name accepted, in characters; the platform allows 1024 for the whole notes template.
    /// </summary>
    public const int MaxLength = 255;

    /// <summary>The text that starts a variable of the notes template.</summary>
    private const string VariableStart = "{{";

    /// <summary>The characters that end the first line of notes.</summary>
    private static readonly char[] LineBreaks = ['\r', '\n'];

    /// <summary>
    /// Reads the name the plugin wrote from the notes a backup lists: the first line, which is all the platform lists.
    /// </summary>
    /// <param name="notes">The notes of the backup, or <see langword="null"/> for none.</param>
    /// <returns>The first line of the notes, or <see langword="null"/> for none or a blank one.</returns>
    public static string? NameOf(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            return null;
        }

        var end = notes.IndexOfAny(LineBreaks);
        var line = end < 0 ? notes : notes[..end];
        return string.IsNullOrWhiteSpace(line) ? null : line;
    }

    /// <summary>Tells whether a name can be written into the notes of a backup and read back unchanged.</summary>
    /// <param name="name">The name, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> for a name that is not blank, has no control character or template variable, and is
    /// neither longer than <see cref="MaxLength"/> nor padded with white space.
    /// </returns>
    public static bool IsValid(string? name)
    {
        return !string.IsNullOrWhiteSpace(name)
            && name.Length <= MaxLength
            && name == name.Trim()
            && !name.Contains(VariableStart, StringComparison.Ordinal)
            && !name.Any(char.IsControl);
    }
}
