using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The network settings of a server as text, and the rule that reads them. A value Proxmox VE would not accept is a
/// mistake in the settings: reading it throws a <see cref="ProxmoxSettingException"/>, which no retry cures, so no
/// machine is made on a network nobody chose. The address settings only allow what needs no address of the plugin's own
/// (DHCP, router advertisements, or none), so two machines can never be given the same address.
/// </summary>
/// <param name="Bridge">The text of the bridge setting, or <see langword="null"/> when none is saved.</param>
/// <param name="Vlan">The text of the VLAN setting, or <see langword="null"/> when none is saved.</param>
/// <param name="Firewall">The text of the firewall switch setting, or <see langword="null"/> when none is saved.</param>
/// <param name="Ipv4">The text of the IPv4 setting, or <see langword="null"/> when none is saved.</param>
/// <param name="Ipv6">The text of the IPv6 setting, or <see langword="null"/> when none is saved.</param>
/// <param name="Nameserver">The text of the name server setting, or <see langword="null"/> when none is saved.</param>
/// <param name="SearchDomain">The text of the search domain setting, or <see langword="null"/> when none is saved.</param>
internal sealed record ProxmoxNetworkSettings(
    string? Bridge,
    string? Vlan,
    string? Firewall,
    string? Ipv4,
    string? Ipv6,
    string? Nameserver,
    string? SearchDomain)
{
    /// <summary>The longest name of a bridge Linux accepts for an interface, in characters.</summary>
    private const int MaxBridgeLength = 15;

    /// <summary>The lowest VLAN tag.</summary>
    private const int MinVlan = 1;

    /// <summary>The highest VLAN tag.</summary>
    private const int MaxVlan = 4094;

    /// <summary>The most name servers cloud-init is given.</summary>
    private const int MaxNameservers = 3;

    /// <summary>The longest search domain, in characters.</summary>
    private const int MaxDomainLength = 253;

    /// <summary>The longest label of a search domain, in characters.</summary>
    private const int MaxLabelLength = 63;

    /// <summary>The address settings that mean "get the address from the network".</summary>
    private const string Dhcp = "dhcp";

    /// <summary>The setting that leaves the address to the guest.</summary>
    private const string Manual = "manual";

    /// <summary>The IPv6 setting that takes the address from router advertisements.</summary>
    private const string Auto = "auto";

    /// <summary>The separator between the parts of <c>ipconfig0</c>.</summary>
    private const char IpConfigSeparator = ',';

    /// <summary>The separator between name servers.</summary>
    private const char NameserverSeparator = ' ';

    /// <summary>The message of a bridge that is not one; fixed text, never the value.</summary>
    private const string BridgeInvalid =
        "The network bridge setting is not a bridge name: letters, digits, dots, hyphens and underscores, "
        + "starting with a letter, at most 15 characters.";

    /// <summary>The message of a VLAN that is not one; fixed text, never the value.</summary>
    private const string VlanInvalid = "The network VLAN setting is not a whole number from 1 to 4094.";

    /// <summary>The message of a firewall switch that is not one; fixed text, never the value.</summary>
    private const string FirewallInvalid = "The network firewall setting is not true or false.";

    /// <summary>The message of an IPv4 setting that is not one; fixed text, never the value.</summary>
    private const string Ipv4Invalid = "The network IPv4 setting is not dhcp or manual.";

    /// <summary>The message of an IPv6 setting that is not one; fixed text, never the value.</summary>
    private const string Ipv6Invalid = "The network IPv6 setting is not auto, dhcp or manual.";

    /// <summary>The message of a name server list that is not one; fixed text, never the value.</summary>
    private const string NameserverInvalid =
        "The network name servers setting is not one to three IP addresses separated by spaces.";

    /// <summary>The message of a search domain that is not one; fixed text, never the value.</summary>
    private const string SearchDomainInvalid = "The network search domain setting is not a domain name.";

    /// <summary>Reads the settings into a network.</summary>
    /// <returns>The network; a setting that is blank or not saved leaves its member to the template.</returns>
    /// <exception cref="ProxmoxSettingException">A saved value is not one Proxmox VE accepts.</exception>
    public ProxmoxNetwork Read()
    {
        return new ProxmoxNetwork(
            Trimmed(Bridge) is { } bridge ? CheckedBridge(bridge) : null,
            Trimmed(Vlan) is { } vlan ? CheckedVlan(vlan) : null,
            Trimmed(Firewall) is { } firewall ? CheckedFirewall(firewall) : null,
            IpConfig(Trimmed(Ipv4), Trimmed(Ipv6)),
            Trimmed(Nameserver) is { } nameserver ? CheckedNameserver(nameserver) : null,
            Trimmed(SearchDomain) is { } domain ? CheckedSearchDomain(domain) : null);
    }

    /// <summary>Trims a setting.</summary>
    /// <param name="text">The setting's text, or <see langword="null"/>.</param>
    /// <returns>The trimmed text; <see langword="null"/> for a blank or missing setting.</returns>
    private static string? Trimmed(string? text)
    {
        var value = text?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>Checks a bridge name.</summary>
    /// <param name="value">The trimmed text.</param>
    /// <returns>The bridge name.</returns>
    /// <exception cref="ProxmoxSettingException">The text is not a bridge name.</exception>
    private static string CheckedBridge(string value)
    {
        var valid = value.Length <= MaxBridgeLength
            && char.IsAsciiLetter(value[0])
            && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');
        return valid ? value : throw new ProxmoxSettingException(BridgeInvalid);
    }

    /// <summary>Checks a VLAN tag.</summary>
    /// <param name="value">The trimmed text.</param>
    /// <returns>The tag.</returns>
    /// <exception cref="ProxmoxSettingException">The text is not a tag in range.</exception>
    private static int CheckedVlan(string value)
    {
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var tag)
            && tag is >= MinVlan and <= MaxVlan
            ? tag
            : throw new ProxmoxSettingException(VlanInvalid);
    }

    /// <summary>Checks a firewall switch.</summary>
    /// <param name="value">The trimmed text.</param>
    /// <returns>The switch.</returns>
    /// <exception cref="ProxmoxSettingException">The text is neither true nor false.</exception>
    private static bool CheckedFirewall(string value)
    {
        return bool.TryParse(value, out var flag) ? flag : throw new ProxmoxSettingException(FirewallInvalid);
    }

    /// <summary>Builds <c>ipconfig0</c> from the two address settings.</summary>
    /// <param name="ipv4">The trimmed IPv4 setting, or <see langword="null"/>.</param>
    /// <param name="ipv6">The trimmed IPv6 setting, or <see langword="null"/>.</param>
    /// <returns>The text; <see langword="null"/> when neither setting is saved.</returns>
    /// <exception cref="ProxmoxSettingException">A setting is not one of its allowed words.</exception>
    private static string? IpConfig(string? ipv4, string? ipv6)
    {
        var parts = new List<string>();
        if (ipv4 is not null)
        {
            parts.Add("ip=" + (ipv4 is Dhcp or Manual ? ipv4 : throw new ProxmoxSettingException(Ipv4Invalid)));
        }

        if (ipv6 is not null)
        {
            parts.Add("ip6=" + (ipv6 is Auto or Dhcp or Manual ? ipv6 : throw new ProxmoxSettingException(Ipv6Invalid)));
        }

        return parts.Count == 0 ? null : string.Join(IpConfigSeparator, parts);
    }

    /// <summary>Checks a list of name servers.</summary>
    /// <param name="value">The trimmed text.</param>
    /// <returns>The addresses in invariant text, separated by spaces.</returns>
    /// <exception cref="ProxmoxSettingException">The text is not one to three IP addresses.</exception>
    private static string CheckedNameserver(string value)
    {
        var parts = value.Split(NameserverSeparator, StringSplitOptions.RemoveEmptyEntries);
        var valid = parts.Length is >= 1 and <= MaxNameservers
            && parts.All(part => IPAddress.TryParse(part, out var address)
                && address.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6
                && (part.Contains('.', StringComparison.Ordinal) || part.Contains(':', StringComparison.Ordinal))
                && !part.Contains('%', StringComparison.Ordinal));
        return valid ? string.Join(NameserverSeparator, parts) : throw new ProxmoxSettingException(NameserverInvalid);
    }

    /// <summary>Checks a search domain.</summary>
    /// <param name="value">The trimmed text.</param>
    /// <returns>The domain.</returns>
    /// <exception cref="ProxmoxSettingException">The text is not a domain name.</exception>
    private static string CheckedSearchDomain(string value)
    {
        var labels = value.Split('.');
        var valid = value.Length <= MaxDomainLength
            && labels.All(label => label.Length is >= 1 and <= MaxLabelLength
                && label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
                && label[0] != '-'
                && label[^1] != '-');
        return valid ? value : throw new ProxmoxSettingException(SearchDomainInvalid);
    }
}
