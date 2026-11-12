using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>Sizes in bytes, and the one reading of the size text Proxmox VE puts in a disk entry.</summary>
internal static class ProxmoxSizes
{
    /// <summary>The bytes in one KiB.</summary>
    public const long BytesPerKiB = 1024;

    /// <summary>The bytes in one MiB.</summary>
    public const long BytesPerMiB = BytesPerKiB * 1024;

    /// <summary>The bytes in one GiB.</summary>
    public const long BytesPerGiB = BytesPerMiB * 1024;

    /// <summary>The bytes in one TiB.</summary>
    public const long BytesPerTiB = BytesPerGiB * 1024;

    /// <summary>The factor of a size that has no unit letter, which is a plain number of bytes.</summary>
    private const long NoUnit = 0;

    /// <summary>The letter of a size in KiB.</summary>
    private const char KiBLetter = 'K';

    /// <summary>The letter of a size in MiB.</summary>
    private const char MiBLetter = 'M';

    /// <summary>The letter of a size in GiB.</summary>
    private const char GiBLetter = 'G';

    /// <summary>The letter of a size in TiB.</summary>
    private const char TiBLetter = 'T';

    /// <summary>Reads a size such as <c>32G</c>, <c>512M</c> or <c>1T</c>.</summary>
    /// <param name="text">The size text of a disk entry, or <see langword="null"/>.</param>
    /// <returns>
    /// The size in bytes, or <see langword="null"/> when the text is not a whole number with an optional K, M, G or T
    /// unit, or does not fit.
    /// </returns>
    public static long? ParseDiskSize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var factor = UnitFactor(text[^1]);
        var digits = factor == NoUnit ? text : text[..^1];
        var multiplier = factor == NoUnit ? 1 : factor;
        if (!long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
        {
            return null;
        }

        return amount > long.MaxValue / multiplier ? null : amount * multiplier;
    }

    /// <summary>Rounds a size in bytes up to whole GiB, the unit a disk is resized in.</summary>
    /// <param name="bytes">The size in bytes, not negative.</param>
    /// <returns>The smallest number of GiB that holds the size.</returns>
    public static long ToGiBCeiling(long bytes)
    {
        return (bytes + BytesPerGiB - 1) / BytesPerGiB;
    }

    /// <summary>Gives the factor of a unit letter.</summary>
    /// <param name="unit">The last character of a size text.</param>
    /// <returns>
    /// The bytes the unit stands for, or <see cref="NoUnit"/> when the character is not a unit letter.
    /// </returns>
    private static long UnitFactor(char unit)
    {
        return unit switch
        {
            KiBLetter => BytesPerKiB,
            MiBLetter => BytesPerMiB,
            GiBLetter => BytesPerGiB,
            TiBLetter => BytesPerTiB,
            _ => NoUnit,
        };
    }
}
