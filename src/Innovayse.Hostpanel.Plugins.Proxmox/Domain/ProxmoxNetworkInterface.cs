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
