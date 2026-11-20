using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// Writes a rebuild intent as the text the plugin store keeps, and reads it back. The text is
/// <c>cores=2 memory=4096 disk=85899345920 name=web-01</c>; the name part is left out for a machine without a name.
/// </summary>
internal static class ProxmoxRebuildIntentText
{
    /// <summary>The key of the processors.</summary>
    private const string CoresKey = "cores";

    /// <summary>The key of the memory, in MiB.</summary>
    private const string MemoryKey = "memory";

    /// <summary>The key of the boot disk, in bytes.</summary>
    private const string DiskKey = "disk";

    /// <summary>The key of the machine's name.</summary>
    private const string NameKey = "name";

    /// <summary>The separator between the parts.</summary>
    private const char PartSeparator = ' ';

    /// <summary>The separator between a key and its value.</summary>
    private const char ValueSeparator = '=';

    /// <summary>Writes an intent.</summary>
    /// <param name="intent">The intent.</param>
    /// <returns>The text.</returns>
    public static string Write(ProxmoxRebuildIntent intent)
    {
        var parts = new List<string>
        {
            Pair(CoresKey, intent.Sizing.Cores),
            Pair(MemoryKey, intent.Sizing.MemoryMiB),
            Pair(DiskKey, intent.Sizing.DiskBytes),
        };
        if (ProxmoxNames.IsValid(intent.Name))
        {
            parts.Add(NameKey + ValueSeparator + intent.Name);
        }

        return string.Join(PartSeparator, parts);
    }

    /// <summary>Reads an intent the plugin wrote.</summary>
    /// <param name="text">The stored text, or <see langword="null"/> for none.</param>
    /// <returns>
    /// The intent, or <see langword="null"/> when there is no text or it does not hold a size the plugin wrote. A name
    /// that is not a machine name is left out.
    /// </returns>
    public static ProxmoxRebuildIntent? Read(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in text.Split(PartSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split(ValueSeparator, 2);
            if (pair.Length == 2)
            {
                values[pair[0]] = pair[1];
            }
        }

        if (!TryNumber(values, CoresKey, out var cores)
            || !TryNumber(values, MemoryKey, out var memory)
            || !TryNumber(values, DiskKey, out var disk)
            || cores is < 1 or > int.MaxValue
            || memory is < 1 or > int.MaxValue
            || disk < 1)
        {
            return null;
        }

        var name = values.GetValueOrDefault(NameKey);
        return new ProxmoxRebuildIntent(
            new ProxmoxSizing((int)cores, (int)memory, disk),
            ProxmoxNames.IsValid(name) ? name : null);
    }

    /// <summary>Reads one whole number of the text.</summary>
    /// <param name="values">The parts of the text by key.</param>
    /// <param name="key">The key.</param>
    /// <param name="number">The number, when the part is there and is one.</param>
    /// <returns><see langword="true"/> when the part is a whole number without a sign.</returns>
    private static bool TryNumber(IReadOnlyDictionary<string, string> values, string key, out long number)
    {
        number = 0;
        return values.TryGetValue(key, out var text)
            && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }

    /// <summary>Writes one key and its number.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The number.</param>
    /// <returns>The pair as <c>key=number</c>.</returns>
    private static string Pair(string key, long value)
    {
        return key + ValueSeparator + value.ToString(CultureInfo.InvariantCulture);
    }
}
