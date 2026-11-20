using System.Security.Cryptography;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// Makes the identity of an installation: the text that tells this Hostpanel installation's machines from the machines
/// of another installation that uses the same cluster. It goes into a tag and a description, so it is lower case
/// letters and digits only, which Proxmox VE accepts as it is.
/// </summary>
internal static class ProxmoxInstallationIds
{
    /// <summary>How many random bytes an identity is made of; it is written as twice as many characters.</summary>
    private const int ByteCount = 8;

    /// <summary>Makes a new identity.</summary>
    /// <returns>16 lower case hexadecimal characters from a random source.</returns>
    public static string Create()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(ByteCount)).ToLowerInvariant();
    }
}
