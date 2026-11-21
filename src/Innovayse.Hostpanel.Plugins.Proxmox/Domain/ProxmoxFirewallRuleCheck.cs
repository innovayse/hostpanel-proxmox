using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Hostpanel.Sdk.Plugins.VirtualServers;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The rule for what the plugin sends to the firewall of Proxmox VE as the address and the comment of a rule. The
/// platform reads the source and the destination of a rule as an address, an address range, a list, the name of an
/// alias or an address set (<c>+name</c>), and it writes the comment into one line of the firewall file. The host's
/// rule means one address or one network, so anything else is refused before it can match more than was meant or break
/// the line.
/// </summary>
internal static class ProxmoxFirewallRuleCheck
{
    /// <summary>
    /// The longest comment accepted, in characters. The platform documents no limit for the comment of a rule, so this
    /// is a conservative one that keeps the line of the firewall file short.
    /// </summary>
    public const int MaxCommentLength = 255;

    /// <summary>The character between an address and the length of its network prefix.</summary>
    private const char PrefixSeparator = '/';

    /// <summary>The number of dots in an IPv4 address.</summary>
    private const int Ipv4DotCount = 3;

    /// <summary>The longest network prefix of an IPv4 address.</summary>
    private const int MaxIpv4Prefix = 32;

    /// <summary>The longest network prefix of an IPv6 address.</summary>
    private const int MaxIpv6Prefix = 128;

    /// <summary>Tells whether every rule of a set can be sent to the platform as it stands.</summary>
    /// <param name="rules">The rules, in the form <see cref="ProxmoxFirewallPlan.Normalize"/> gives.</param>
    /// <returns><see langword="true"/> when every address and every comment passes; an empty set does.</returns>
    public static bool AreValid(IEnumerable<VirtualServerFirewallRule> rules)
    {
        return rules.All(IsValid);
    }

    /// <summary>Tells whether the address and the comment of a rule can be sent as they stand.</summary>
    /// <param name="rule">The rule, in the form <see cref="ProxmoxFirewallPlan.Normalize"/> gives.</param>
    /// <returns>
    /// <see langword="true"/> when the address is none, an IP address or an IP network, and the comment is none or a
    /// short line without a control character.
    /// </returns>
    public static bool IsValid(VirtualServerFirewallRule rule)
    {
        var addressFits = rule.Address is null || IsAddress(rule.Address);
        return addressFits && (rule.Description is null || IsComment(rule.Description));
    }

    /// <summary>Tells whether a text is one IP address or one IP network written as <c>address/prefix</c>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>
    /// <see langword="true"/> for an IPv4 or IPv6 address, with or without a prefix length that fits it; a name, a
    /// range, a list and a set reference are not.
    /// </returns>
    private static bool IsAddress(string text)
    {
        var parts = text.Split(PrefixSeparator);
        if (parts.Length > 2 || !TryAddress(parts[0], out var family))
        {
            return false;
        }

        if (parts.Length == 1)
        {
            return true;
        }

        var longest = family == AddressFamily.InterNetwork ? MaxIpv4Prefix : MaxIpv6Prefix;
        return int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var prefix)
            && prefix <= longest;
    }

    /// <summary>Reads one IP address written out in full, in the way the platform reads it.</summary>
    /// <param name="text">The text.</param>
    /// <param name="family">The family of the address when the text is one.</param>
    /// <returns>
    /// <see langword="true"/> for four dotted parts or for an IPv6 address; shortened forms such as <c>10.1</c>, a
    /// scope id, brackets and anything that is not an address are not.
    /// </returns>
    private static bool TryAddress(string text, out AddressFamily family)
    {
        family = default;
        if (text.Length == 0 || !IPAddress.TryParse(text, out var address))
        {
            return false;
        }

        family = address.AddressFamily;
        return family switch
        {
            AddressFamily.InterNetwork =>
                text.Count(character => character == '.') == Ipv4DotCount
                && text.All(character => char.IsAsciiDigit(character) || character == '.'),
            AddressFamily.InterNetworkV6 =>
                text.All(character => char.IsAsciiHexDigit(character) || character is ':' or '.'),
            _ => false,
        };
    }

    /// <summary>Tells whether a text is fit to be the comment of a rule.</summary>
    /// <param name="text">The comment.</param>
    /// <returns><see langword="true"/> for a comment within the length limit that holds no control character.</returns>
    private static bool IsComment(string text)
    {
        return text.Length <= MaxCommentLength && !text.Any(char.IsControl);
    }
}
