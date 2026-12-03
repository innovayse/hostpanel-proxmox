namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The network a new machine is given, as the operator saved it and the plugin checked it. Every member is optional:
/// one that is not named leaves what the template has. The plugin never hands out an address of its own, because the
/// contract has no pool of addresses, so the address a machine gets comes from the network (DHCP or router
/// advertisements) and never from the plugin.
/// </summary>
/// <param name="Bridge">The bridge the first interface is plugged into, or <see langword="null"/>.</param>
/// <param name="Vlan">The VLAN tag of the first interface, from 1 to 4094, or <see langword="null"/>.</param>
/// <param name="Firewall">
/// Whether the first interface carries the firewall of the machine, or <see langword="null"/> for the template's.
/// </param>
/// <param name="IpConfig">
/// The cloud-init setting <c>ipconfig0</c> (for example <c>ip=dhcp,ip6=auto</c>), or <see langword="null"/>.
/// </param>
/// <param name="Nameserver">The cloud-init name servers, separated by spaces, or <see langword="null"/>.</param>
/// <param name="SearchDomain">The cloud-init search domain, or <see langword="null"/>.</param>
internal sealed record ProxmoxNetwork(
    string? Bridge,
    int? Vlan,
    bool? Firewall,
    string? IpConfig,
    string? Nameserver,
    string? SearchDomain)
{
    /// <summary>Gets the network that names nothing.</summary>
    public static ProxmoxNetwork None { get; } = new(null, null, null, null, null, null);

    /// <summary>Gets a value indicating whether the network sets any cloud-init member.</summary>
    public bool HasCloudInit => IpConfig is not null || Nameserver is not null || SearchDomain is not null;
}
