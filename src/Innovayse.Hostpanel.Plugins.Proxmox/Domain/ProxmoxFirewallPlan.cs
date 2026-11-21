using Hostpanel.Sdk.Plugins.VirtualServers;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// What it takes to make the rules of a machine the set the host wants: the positions of the managed rules to delete
/// and the rules to add. Rules the plugin does not manage are never part of it. Deleting runs from the highest
/// position down, so the positions of the rules still to delete stay valid. Every step is safe to repeat, and the plan
/// of a machine that a failed run left half done is computed again from what the platform holds.
/// </summary>
/// <param name="Delete">The positions to delete, highest first.</param>
/// <param name="Add">The rules to add, in the order they apply.</param>
internal sealed record ProxmoxFirewallPlan(IReadOnlyList<int> Delete, IReadOnlyList<VirtualServerFirewallRule> Add)
{
    /// <summary>Gets a value indicating whether the machine already has the wanted rules.</summary>
    public bool IsEmpty => Delete.Count == 0 && Add.Count == 0;

    /// <summary>Works out the plan.</summary>
    /// <param name="current">The rules the platform holds, in order.</param>
    /// <param name="wanted">The rules the host wants, in order.</param>
    /// <returns>
    /// An empty plan when the managed rules already are the wanted ones, otherwise the plan that replaces them.
    /// </returns>
    public static ProxmoxFirewallPlan Between(
        IReadOnlyList<ProxmoxFirewallEntry> current,
        IReadOnlyList<VirtualServerFirewallRule> wanted)
    {
        var target = wanted.Select(Normalize).ToList();
        var managed = current.Where(entry => entry.Rule is not null).ToList();
        var held = managed.Select(entry => entry.Rule).OfType<VirtualServerFirewallRule>().Select(Normalize);
        if (held.SequenceEqual(target))
        {
            return new ProxmoxFirewallPlan([], []);
        }

        var positions = managed.Select(entry => entry.Position).OrderByDescending(position => position).ToList();
        return new ProxmoxFirewallPlan(positions, target);
    }

    /// <summary>
    /// Brings a rule to the one form it is compared and written in: an address or a note that is blank is none, and the
    /// rest is trimmed, so the same rule is never seen as two.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The rule in its one form.</returns>
    public static VirtualServerFirewallRule Normalize(VirtualServerFirewallRule rule)
    {
        return rule with { Address = Trimmed(rule.Address), Description = Trimmed(rule.Description) };
    }

    /// <summary>Trims a text and turns a blank one into none.</summary>
    /// <param name="text">The text, or <see langword="null"/>.</param>
    /// <returns>The trimmed text, or <see langword="null"/> for none or a blank one.</returns>
    private static string? Trimmed(string? text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
