using System.Globalization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure;

/// <summary>
/// Translates between the firewall of Proxmox VE and the rules of the host, in both directions, in the one place the
/// platform's words for them are known. A rule of the platform that the host's rule cannot describe is not translated
/// and so is not managed.
/// </summary>
internal static class ProxmoxFirewallMapping
{
    /// <summary>The lowest port a rule may name.</summary>
    private const int MinPort = 1;

    /// <summary>The highest port a rule may name.</summary>
    private const int MaxPort = 65535;

    /// <summary>The message of an enum value this code does not handle.</summary>
    private const string UnknownValueMessage = "The value is one this code does not handle.";

    /// <summary>Reads the firewall switches of a machine.</summary>
    /// <param name="wire">The answer of the options read.</param>
    /// <returns>
    /// The switches; a policy the platform did not say, or says in a word this code does not know, is <see
    /// langword="null"/>.
    /// </returns>
    public static ProxmoxFirewallOptions OptionsOf(ProxmoxObjectWire wire)
    {
        return new ProxmoxFirewallOptions(
            wire.Flag(ProxmoxFields.Enable),
            PolicyOf(wire.Text(ProxmoxFields.PolicyIn)),
            PolicyOf(wire.Text(ProxmoxFields.PolicyOut)));
    }

    /// <summary>Reads one rule of the platform in the host's terms.</summary>
    /// <param name="item">The rule as the platform lists it.</param>
    /// <returns>
    /// The rule, or <see langword="null"/> when the host's rule cannot describe it: a reference to a security group, a
    /// disabled rule, a log level, a match on a macro, a source port, an interface or an ICMP type, a protocol other
    /// than TCP, UDP and ICMP, a port that is not one port or one range, or an address on the side of the machine
    /// itself.
    /// </returns>
    public static VirtualServerFirewallRule? ManagedRule(ProxmoxObjectWire item)
    {
        var direction = DirectionOf(item.Text(ProxmoxFields.Type));
        var action = ActionOf(item.Text(ProxmoxFields.RuleAction));
        var protocol = ProtocolOf(item.Text(ProxmoxFields.RuleProtocol));
        if (!IsPlain(item) || direction is null || action is null || protocol is null)
        {
            return null;
        }

        if (!TryPorts(item.Text(ProxmoxFields.DestinationPort), out var first, out var last)
            || (first is not null && !HasPorts(protocol.Value)))
        {
            return null;
        }

        // The address is the other side of the traffic: the source of inbound traffic and the destination of outbound
        // traffic. A value on the machine's own side is a match the host's rule cannot say.
        var inbound = direction == VirtualServerFirewallDirection.Inbound;
        var ownSide = item.Text(inbound ? ProxmoxFields.Destination : ProxmoxFields.Source);
        if (!string.IsNullOrEmpty(ownSide))
        {
            return null;
        }

        return new VirtualServerFirewallRule(
            direction.Value,
            action.Value,
            protocol.Value,
            first,
            last,
            item.Text(inbound ? ProxmoxFields.Source : ProxmoxFields.Destination),
            item.Text(ProxmoxFields.Comment));
    }

    /// <summary>Writes a rule of the host as the arguments that add it to the platform.</summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The arguments of the add.</returns>
    /// <exception cref="InvalidOperationException">The rule holds a value this code does not handle.</exception>
    public static IReadOnlyList<KeyValuePair<string, string>> ArgumentsOf(VirtualServerFirewallRule rule)
    {
        var inbound = rule.Direction == VirtualServerFirewallDirection.Inbound;
        var arguments = new List<KeyValuePair<string, string>>
        {
            Pair(ProxmoxFields.Type, DirectionWord(rule.Direction)),
            Pair(ProxmoxFields.RuleAction, ActionWord(rule.Action)),
            Pair(ProxmoxFields.Enable, ProxmoxFields.On),
        };
        if (rule.Protocol != VirtualServerFirewallProtocol.Any)
        {
            arguments.Add(Pair(ProxmoxFields.RuleProtocol, ProtocolWord(rule.Protocol)));
        }

        if (rule.PortFrom is { } first)
        {
            arguments.Add(Pair(ProxmoxFields.DestinationPort, PortsText(first, rule.PortTo)));
        }

        if (rule.Address is not null)
        {
            arguments.Add(Pair(inbound ? ProxmoxFields.Source : ProxmoxFields.Destination, rule.Address));
        }

        if (rule.Description is not null)
        {
            arguments.Add(Pair(ProxmoxFields.Comment, rule.Description));
        }

        return arguments;
    }

    /// <summary>
    /// Tells whether a rule is on and matches on nothing but what the host's rule says: it is not disabled, logs
    /// nothing and has no extra match.
    /// </summary>
    /// <param name="item">The rule as the platform lists it.</param>
    /// <returns><see langword="true"/> for a rule the host's rule can describe, as far as these members go.</returns>
    private static bool IsPlain(ProxmoxObjectWire item)
    {
        var enabled = item.Text(ProxmoxFields.Enable) is null || item.Flag(ProxmoxFields.Enable);
        var log = item.Text(ProxmoxFields.RuleLog);
        var quiet = string.IsNullOrEmpty(log) || string.Equals(log, ProxmoxFields.LogNone, StringComparison.Ordinal);
        return enabled && quiet && ProxmoxFields.RuleExtraMatches.All(key => string.IsNullOrEmpty(item.Text(key)));
    }

    /// <summary>Tells whether a rule of a protocol can name ports: only TCP and UDP have them.</summary>
    /// <param name="protocol">The protocol of the rule.</param>
    /// <returns><see langword="true"/> for TCP and UDP.</returns>
    private static bool HasPorts(VirtualServerFirewallProtocol protocol)
    {
        return protocol is VirtualServerFirewallProtocol.Tcp or VirtualServerFirewallProtocol.Udp;
    }

    /// <summary>Reads the ports of a rule: none, one port or one range.</summary>
    /// <param name="text">The member of the rule, or <see langword="null"/> for none.</param>
    /// <param name="first">The first or only port, or <see langword="null"/> for none.</param>
    /// <param name="last">The last port of a range, or <see langword="null"/> for none or a single port.</param>
    /// <returns><see langword="true"/> when the text is none, a port, or a range that does not run backwards.</returns>
    private static bool TryPorts(string? text, out int? first, out int? last)
    {
        first = null;
        last = null;
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        var parts = text.Split(ProxmoxFields.PortRangeSeparator);
        if (parts.Length > 2 || !TryPort(parts[0], out var from))
        {
            return false;
        }

        first = from;
        if (parts.Length == 1)
        {
            return true;
        }

        if (!TryPort(parts[1], out var to) || to < from)
        {
            return false;
        }

        last = to;
        return true;
    }

    /// <summary>Reads one port.</summary>
    /// <param name="text">The text.</param>
    /// <param name="port">The port when the text is one.</param>
    /// <returns><see langword="true"/> for a whole number between 1 and 65535.</returns>
    private static bool TryPort(string text, out int port)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port)
            && port is >= MinPort and <= MaxPort;
    }

    /// <summary>Writes the ports of a rule as the platform reads them.</summary>
    /// <param name="first">The first or only port.</param>
    /// <param name="last">The last port of a range, or <see langword="null"/> for a single port.</param>
    /// <returns>The port, or the range as <c>first:last</c>.</returns>
    private static string PortsText(int first, int? last)
    {
        var from = first.ToString(CultureInfo.InvariantCulture);
        return last is { } to
            ? from + ProxmoxFields.PortRangeSeparator + to.ToString(CultureInfo.InvariantCulture)
            : from;
    }

    /// <summary>Reads a policy word.</summary>
    /// <param name="word">The word, or <see langword="null"/>.</param>
    /// <returns>The policy, or <see langword="null"/> for no word or one this code does not know.</returns>
    private static ProxmoxFirewallPolicy? PolicyOf(string? word)
    {
        return word switch
        {
            ProxmoxFields.PolicyAccept => ProxmoxFirewallPolicy.Accept,
            ProxmoxFields.PolicyDrop => ProxmoxFirewallPolicy.Drop,
            ProxmoxFields.PolicyReject => ProxmoxFirewallPolicy.Reject,
            _ => null,
        };
    }

    /// <summary>Reads the direction of a rule.</summary>
    /// <param name="word">The type word of the rule, or <see langword="null"/>.</param>
    /// <returns>The direction, or <see langword="null"/> for a type that is neither inbound nor outbound.</returns>
    private static VirtualServerFirewallDirection? DirectionOf(string? word)
    {
        return word switch
        {
            ProxmoxFields.RuleIn => VirtualServerFirewallDirection.Inbound,
            ProxmoxFields.RuleOut => VirtualServerFirewallDirection.Outbound,
            _ => null,
        };
    }

    /// <summary>Reads what a rule does.</summary>
    /// <param name="word">The action word of the rule, or <see langword="null"/>.</param>
    /// <returns>The action, or <see langword="null"/> for a reject or the name of a security group.</returns>
    private static VirtualServerFirewallAction? ActionOf(string? word)
    {
        return word switch
        {
            ProxmoxFields.PolicyAccept => VirtualServerFirewallAction.Allow,
            ProxmoxFields.PolicyDrop => VirtualServerFirewallAction.Deny,
            _ => null,
        };
    }

    /// <summary>Reads the protocol of a rule.</summary>
    /// <param name="word">The protocol word of the rule, or <see langword="null"/> for none.</param>
    /// <returns>
    /// The protocol, <c>Any</c> for none, or <see langword="null"/> for a protocol this code does not know.
    /// </returns>
    private static VirtualServerFirewallProtocol? ProtocolOf(string? word)
    {
        if (string.IsNullOrEmpty(word))
        {
            return VirtualServerFirewallProtocol.Any;
        }

        return word switch
        {
            ProxmoxFields.ProtocolTcp => VirtualServerFirewallProtocol.Tcp,
            ProxmoxFields.ProtocolUdp => VirtualServerFirewallProtocol.Udp,
            ProxmoxFields.ProtocolIcmp => VirtualServerFirewallProtocol.Icmp,
            _ => null,
        };
    }

    /// <summary>Writes a direction.</summary>
    /// <param name="direction">The direction.</param>
    /// <returns>The type word.</returns>
    /// <exception cref="InvalidOperationException">The direction is a value this code does not handle.</exception>
    private static string DirectionWord(VirtualServerFirewallDirection direction)
    {
        return direction switch
        {
            VirtualServerFirewallDirection.Inbound => ProxmoxFields.RuleIn,
            VirtualServerFirewallDirection.Outbound => ProxmoxFields.RuleOut,
            _ => throw new InvalidOperationException(UnknownValueMessage),
        };
    }

    /// <summary>Writes an action.</summary>
    /// <param name="action">The action.</param>
    /// <returns>The action word.</returns>
    /// <exception cref="InvalidOperationException">The action is a value this code does not handle.</exception>
    private static string ActionWord(VirtualServerFirewallAction action)
    {
        return action switch
        {
            VirtualServerFirewallAction.Allow => ProxmoxFields.PolicyAccept,
            VirtualServerFirewallAction.Deny => ProxmoxFields.PolicyDrop,
            _ => throw new InvalidOperationException(UnknownValueMessage),
        };
    }

    /// <summary>Writes a protocol that is not <c>Any</c>.</summary>
    /// <param name="protocol">The protocol.</param>
    /// <returns>The protocol word.</returns>
    /// <exception cref="InvalidOperationException">The protocol is a value this code does not handle.</exception>
    private static string ProtocolWord(VirtualServerFirewallProtocol protocol)
    {
        return protocol switch
        {
            VirtualServerFirewallProtocol.Tcp => ProxmoxFields.ProtocolTcp,
            VirtualServerFirewallProtocol.Udp => ProxmoxFields.ProtocolUdp,
            VirtualServerFirewallProtocol.Icmp => ProxmoxFields.ProtocolIcmp,
            _ => throw new InvalidOperationException(UnknownValueMessage),
        };
    }

    /// <summary>Builds one argument.</summary>
    /// <param name="name">The argument name.</param>
    /// <param name="value">The argument value in clear text.</param>
    /// <returns>The pair.</returns>
    private static KeyValuePair<string, string> Pair(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
