using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The placement the operator wrote in the plugin's settings, as text, and the rule that reads it. A value that is not
/// an id Proxmox VE accepts is a mistake in the settings: reading it throws a <see cref="ProxmoxSettingException"/>,
/// which no retry cures, so no machine is made in a place nobody chose.
/// </summary>
/// <param name="Storage">The text of the storage setting, or <see langword="null"/> when none is saved.</param>
/// <param name="Pool">The text of the pool setting, or <see langword="null"/> when none is saved.</param>
/// <param name="TargetNode">The text of the target node setting, or <see langword="null"/> when none is saved.</param>
/// <param name="Format">The text of the disk format setting, or <see langword="null"/> when none is saved.</param>
internal sealed record ProxmoxPlacementSettings(string? Storage, string? Pool, string? TargetNode, string? Format)
{
    /// <summary>The longest id of a storage, a pool or a node accepted, in characters.</summary>
    private const int MaxIdLength = 64;

    /// <summary>The disk formats Proxmox VE makes on a file storage.</summary>
    private static readonly string[] Formats = ["raw", "qcow2", "vmdk"];

    /// <summary>The message of a storage id that is not one; fixed text, never the value.</summary>
    private const string StorageInvalid =
        "The storage setting is not a storage id: letters, digits, dots, hyphens and underscores, "
        + "starting with a letter.";

    /// <summary>The message of a pool id that is not one; fixed text, never the value.</summary>
    private const string PoolInvalid =
        "The pool setting is not a pool id: letters, digits, dots, hyphens and underscores, starting with a letter.";

    /// <summary>The message of a node name that is not one; fixed text, never the value.</summary>
    private const string TargetNodeInvalid =
        "The target node setting is not a node name: letters, digits and hyphens, starting with a letter or a digit.";

    /// <summary>The message of a format that is none of the three; fixed text, never the value.</summary>
    private const string FormatInvalid = "The disk format setting is not one of raw, qcow2 or vmdk.";

    /// <summary>Reads the settings into a placement.</summary>
    /// <returns>
    /// The placement; a setting that is blank or not saved leaves its member to the platform.
    /// </returns>
    /// <exception cref="ProxmoxSettingException">A saved value is not one Proxmox VE accepts.</exception>
    public ProxmoxPlacement Read()
    {
        return new ProxmoxPlacement(
            Checked(Storage, IsId, StorageInvalid),
            Checked(Pool, IsId, PoolInvalid),
            Checked(TargetNode, IsNodeName, TargetNodeInvalid),
            Checked(Format, IsFormat, FormatInvalid));
    }

    /// <summary>Trims a setting and checks it.</summary>
    /// <param name="text">The setting's text, or <see langword="null"/>.</param>
    /// <param name="isValid">The rule the trimmed value has to meet.</param>
    /// <param name="problem">The message when it does not.</param>
    /// <returns>The trimmed value; <see langword="null"/> for a blank or missing setting.</returns>
    /// <exception cref="ProxmoxSettingException">The value does not meet the rule.</exception>
    private static string? Checked(string? text, Func<string, bool> isValid, string problem)
    {
        var value = text?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return isValid(value) ? value : throw new ProxmoxSettingException(problem);
    }

    /// <summary>Tells whether a text is a storage or pool id.</summary>
    /// <param name="value">The trimmed text.</param>
    /// <returns><see langword="true"/> for an id Proxmox VE accepts.</returns>
    private static bool IsId(string value)
    {
        return value.Length <= MaxIdLength
            && char.IsAsciiLetter(value[0])
            && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');
    }

    /// <summary>Tells whether a text is a node name.</summary>
    /// <param name="value">The trimmed text.</param>
    /// <returns><see langword="true"/> for a name that is one host name label.</returns>
    private static bool IsNodeName(string value)
    {
        return ProxmoxNames.IsValid(value);
    }

    /// <summary>Tells whether a text is a disk format.</summary>
    /// <param name="value">The trimmed text.</param>
    /// <returns><see langword="true"/> for one of the formats.</returns>
    private static bool IsFormat(string value)
    {
        return Formats.Contains(value, StringComparer.Ordinal);
    }
}
