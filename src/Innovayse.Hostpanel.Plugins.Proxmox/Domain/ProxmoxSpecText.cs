namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The text Proxmox VE keeps for a device of a machine, such as a network interface or a disk: parts separated by
/// commas, most of them <c>key=value</c>. The one rule the plugin needs is to set a key and leave every other part, in
/// its place, as it is.
/// </summary>
internal static class ProxmoxSpecText
{
    /// <summary>The separator between the parts of the text.</summary>
    private const char PartSeparator = ',';

    /// <summary>The separator between a key and its value.</summary>
    private const char ValueSeparator = '=';

    /// <summary>Gives the text with a key set to a value.</summary>
    /// <param name="spec">The configuration text of the device.</param>
    /// <param name="key">The key to set.</param>
    /// <param name="value">The value to give it.</param>
    /// <returns>
    /// The text with the part of that key replaced where it stood, or added at the end when there was none. The same
    /// text when the key already has the value.
    /// </returns>
    public static string Set(string spec, string key, string value)
    {
        var parts = spec.Split(PartSeparator).ToList();
        var wanted = key + ValueSeparator + value;
        var index = parts.FindIndex(part => part.StartsWith(key + ValueSeparator, StringComparison.Ordinal));
        if (index < 0)
        {
            parts.Add(wanted);
        }
        else
        {
            parts[index] = wanted;
        }

        return string.Join(PartSeparator, parts);
    }
}
