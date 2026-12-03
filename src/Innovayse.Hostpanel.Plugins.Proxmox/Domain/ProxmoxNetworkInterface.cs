using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The configuration text of a network interface of a machine, <c>model=MAC,bridge=vmbr0,firewall=1</c>, and the one
/// change the plugin makes to it: the firewall of the machine filters only an interface that carries
/// <c>firewall=1</c>.
/// </summary>
internal static class ProxmoxNetworkInterface
{
    /// <summary>The separator between the parts of the text.</summary>
    private const char PartSeparator = ',';

    /// <summary>The part that switches the firewall of the interface on.</summary>
    private const string FirewallOn = "firewall=1";

    /// <summary>The start of the part that says whether the firewall of the interface is on.</summary>
    private const string FirewallKey = "firewall=";

    /// <summary>The key of the bridge the interface is plugged into.</summary>
    private const string BridgeKey = "bridge";

    /// <summary>The key of the VLAN the interface is tagged with.</summary>
    private const string TagKey = "tag";

    /// <summary>The key of the firewall switch of the interface.</summary>
    private const string FirewallSwitchKey = "firewall";

    /// <summary>The key of the rate cap of the interface.</summary>
    private const string RateKey = "rate";

    /// <summary>
    /// Gives the interface text with the bridge, the VLAN, the firewall switch and the rate cap the operator and the
    /// plan name; a member that is not named stays as it is, and so does the model and the address of the interface.
    /// </summary>
    /// <param name="net">The configuration text of the interface.</param>
    /// <param name="network">The network settings, or <see langword="null"/> for none.</param>
    /// <param name="rateMBps">The rate cap of the plan in megabytes per second, or <see langword="null"/>.</param>
    /// <returns>The text; the same text when everything named is set already.</returns>
    public static string With(string net, ProxmoxNetwork? network, int? rateMBps)
    {
        var result = net;
        if (network?.Bridge is { } bridge)
        {
            result = ProxmoxSpecText.Set(result, BridgeKey, bridge);
        }

        if (network?.Vlan is { } vlan)
        {
            result = ProxmoxSpecText.Set(result, TagKey, vlan.ToString(CultureInfo.InvariantCulture));
        }

        if (network?.Firewall is { } firewall)
        {
            result = ProxmoxSpecText.Set(result, FirewallSwitchKey, firewall ? "1" : "0");
        }

        if (rateMBps is { } rate)
        {
            result = ProxmoxSpecText.Set(
                result,
                RateKey,
                rate.ToString(CultureInfo.InvariantCulture));
        }

        return result;
    }

    /// <summary>Gives the interface text with its firewall switched on; every other part stays as it is.</summary>
    /// <param name="net">The configuration text of the interface.</param>
    /// <returns>
    /// The same text when the firewall is on already, otherwise the text with <c>firewall=0</c> turned on or
    /// <c>firewall=1</c> added.
    /// </returns>
    public static string WithFirewall(string net)
    {
        var parts = net.Split(PartSeparator).ToList();
        var index = parts.FindIndex(part => part.StartsWith(FirewallKey, StringComparison.Ordinal));
        if (index < 0)
        {
            parts.Add(FirewallOn);
        }
        else
        {
            parts[index] = FirewallOn;
        }

        return string.Join(PartSeparator, parts);
    }
}
