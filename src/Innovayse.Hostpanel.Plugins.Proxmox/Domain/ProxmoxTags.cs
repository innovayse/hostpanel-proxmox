namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>Reads and edits the tag list of a virtual machine, which Proxmox VE keeps as one separated text.</summary>
internal static class ProxmoxTags
{
    /// <summary>The separator the plugin writes between tags.</summary>
    private const char WrittenSeparator = ';';

    /// <summary>The separators Proxmox VE accepts between tags.</summary>
    private static readonly char[] ReadSeparators = [';', ',', ' '];

    /// <summary>Splits a tag text into tags.</summary>
    /// <param name="tags">The tag text, or <see langword="null"/> for none.</param>
    /// <returns>The tags in order, without empty entries.</returns>
    public static IReadOnlyList<string> Parse(string? tags)
    {
        if (string.IsNullOrWhiteSpace(tags))
        {
            return [];
        }

        return tags.Split(ReadSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    /// <summary>Tells whether a tag text holds a tag; Proxmox VE treats tags without regard to case.</summary>
    /// <param name="tags">The tag text, or <see langword="null"/> for none.</param>
    /// <param name="tag">The tag to look for.</param>
    /// <returns><see langword="true"/> when the tag is in the text.</returns>
    public static bool Contains(string? tags, string tag)
    {
        return Parse(tags).Contains(tag, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Adds a tag, leaving every other tag as it is.</summary>
    /// <param name="tags">The tag text, or <see langword="null"/> for none.</param>
    /// <param name="tag">The tag to add.</param>
    /// <returns>The new tag text; the text is unchanged in content when the tag is there already.</returns>
    public static string Add(string? tags, string tag)
    {
        var parsed = Parse(tags).ToList();
        if (!parsed.Contains(tag, StringComparer.OrdinalIgnoreCase))
        {
            parsed.Add(tag);
        }

        return string.Join(WrittenSeparator, parsed);
    }

    /// <summary>Removes a tag, leaving every other tag as it is.</summary>
    /// <param name="tags">The tag text, or <see langword="null"/> for none.</param>
    /// <param name="tag">The tag to remove.</param>
    /// <returns>The new tag text, which is empty when no other tag remains.</returns>
    public static string Remove(string? tags, string tag)
    {
        var kept = Parse(tags).Where(existing => !string.Equals(existing, tag, StringComparison.OrdinalIgnoreCase));
        return string.Join(WrittenSeparator, kept);
    }
}
