namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

/// <summary>
/// What the firewall of a machine does with traffic that no rule matches. The values start at 1 and 0 is not valid.
/// </summary>
internal enum ProxmoxFirewallPolicy
{
    /// <summary>The traffic passes.</summary>
    Accept = 1,

    /// <summary>The traffic is dropped without an answer.</summary>
    Drop = 2,

    /// <summary>The traffic is dropped and the sender is told.</summary>
    Reject = 3,
}
