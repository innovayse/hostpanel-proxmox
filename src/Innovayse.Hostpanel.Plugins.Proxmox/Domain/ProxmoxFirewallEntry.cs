using Hostpanel.Sdk.Plugins.VirtualServers;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// One rule of the firewall of a machine, as the platform lists it, with the place it holds in the list.
/// </summary>
/// <param name="Position">The position of the rule in the platform's list, which is what a delete names.</param>
/// <param name="Rule">
/// The rule in the host's terms, or <see langword="null"/> for a rule the plugin does not manage: a reference to a
/// security group, a disabled rule, or one that matches on more than the host's rule can say (a macro, a source port,
/// an interface, a list of ports). The plugin leaves such a rule where it is and never reports it.
/// </param>
internal sealed record ProxmoxFirewallEntry(int Position, VirtualServerFirewallRule? Rule);
