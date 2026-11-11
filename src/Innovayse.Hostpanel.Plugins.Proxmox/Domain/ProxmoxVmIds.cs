using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The rule for the numeric id of a virtual machine, which is the plugin's reference for it and the id of a
/// template image.
/// </summary>
internal static class ProxmoxVmIds
{
    /// <summary>The lowest id Proxmox VE gives a machine.</summary>
    public const int Min = 100;

    /// <summary>The highest id Proxmox VE gives a machine.</summary>
    public const int Max = 999999999;

    /// <summary>Reads an id from the text the host stores.</summary>
    /// <param name="text">The reference or image id as text, or <see langword="null"/>.</param>
    /// <param name="vmid">The id when the text is one; otherwise zero.</param>
    /// <returns><see langword="true"/> when the text is a whole number in the range Proxmox VE uses.</returns>
    public static bool TryParse(string? text, out int vmid)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out vmid)
            && vmid >= Min
            && vmid <= Max;
    }

    /// <summary>Writes an id as the text the host stores.</summary>
    /// <param name="vmid">The id.</param>
    /// <returns>The id as text, with no culture in it.</returns>
    public static string Format(int vmid)
    {
        return vmid.ToString(CultureInfo.InvariantCulture);
    }
}
