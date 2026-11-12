using System.Globalization;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Dtos;

/// <summary>
/// One JSON object of a Proxmox VE answer, flattened to its scalar members as text. Proxmox VE writes the same figure
/// as a number in one version and as text in another, so every member is read through one lenient accessor here instead
/// of through a typed shape that would break on the difference.
/// </summary>
/// <param name="Fields">
/// The scalar members by name: a string as it is, a number as its digits, a boolean as <c>true</c> or <c>false</c>.
/// Members that are objects or arrays are left out.
/// </param>
internal sealed record ProxmoxObjectWire(IReadOnlyDictionary<string, string> Fields)
{
    /// <summary>Reads a member as text.</summary>
    /// <param name="name">The member name.</param>
    /// <returns>The text, or <see langword="null"/> when the member is missing.</returns>
    public string? Text(string name)
    {
        return Fields.TryGetValue(name, out var value) ? value : null;
    }

    /// <summary>Reads a member as a whole number.</summary>
    /// <param name="name">The member name.</param>
    /// <returns>
    /// The number, or <see langword="null"/> when the member is missing or is not a whole number that fits.
    /// </returns>
    public long? Long(string name)
    {
        var text = Text(name);
        if (text is null)
        {
            return null;
        }

        if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole))
        {
            return whole;
        }

        // A figure such as 2.0 is a whole number written with a fraction; one such as 2.5 is not.
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && double.IsFinite(number)
            && number == Math.Floor(number)
            && Math.Abs(number) < long.MaxValue)
        {
            return (long)number;
        }

        return null;
    }

    /// <summary>Reads a member as a whole number that fits an <see cref="int"/>.</summary>
    /// <param name="name">The member name.</param>
    /// <returns>
    /// The number, or <see langword="null"/> when the member is missing, is not a whole number or does not fit.
    /// </returns>
    public int? Integer(string name)
    {
        var value = Long(name);
        return value is >= int.MinValue and <= int.MaxValue ? (int)value.Value : null;
    }

    /// <summary>Reads a member as a decimal number.</summary>
    /// <param name="name">The member name.</param>
    /// <returns>The number, or <see langword="null"/> when the member is missing or is not a number.</returns>
    public double? Number(string name)
    {
        var text = Text(name);
        if (text is null
            || !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            || !double.IsFinite(number))
        {
            return null;
        }

        return number;
    }

    /// <summary>Reads a member as a switch: Proxmox VE writes <c>1</c> or <c>true</c> for on.</summary>
    /// <param name="name">The member name.</param>
    /// <returns>
    /// <see langword="true"/> when the member is <c>1</c> or <c>true</c>; <see langword="false"/> otherwise, a missing
    /// member included.
    /// </returns>
    public bool Flag(string name)
    {
        var text = Text(name);
        return string.Equals(text, ProxmoxFields.On, StringComparison.Ordinal)
            || string.Equals(text, ProxmoxFields.True, StringComparison.OrdinalIgnoreCase);
    }
}
