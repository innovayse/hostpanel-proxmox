namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// Where Proxmox VE puts the machine a clone makes. A member left out is the platform's own choice: the template's
/// storage and format, no pool, and the template's node.
/// </summary>
/// <param name="Storage">The storage the disks of the clone go to, or <see langword="null"/> for none given.</param>
/// <param name="Pool">The resource pool the clone joins, or <see langword="null"/> for none given.</param>
/// <param name="TargetNode">The node the clone is made on, or <see langword="null"/> for the template's node.</param>
/// <param name="Format">The disk format on a file storage, or <see langword="null"/> for none given.</param>
internal sealed record ProxmoxPlacement(string? Storage, string? Pool, string? TargetNode, string? Format)
{
    /// <summary>Gets the placement that leaves every choice to the platform.</summary>
    public static ProxmoxPlacement None { get; } = new(null, null, null, null);

    /// <summary>Finds the node a clone of a template ends up on.</summary>
    /// <param name="templateNode">The node the template is on.</param>
    /// <returns>The target node when one is set, otherwise the template's node.</returns>
    public string NodeOf(string templateNode)
    {
        return TargetNode ?? templateNode;
    }

    /// <summary>
    /// Tells whether a clone has to name a target node: only when it is a node other than the template's, because
    /// Proxmox VE accepts the parameter for another node only.
    /// </summary>
    /// <param name="templateNode">The node the template is on.</param>
    /// <returns><see langword="true"/> when the clone moves to another node.</returns>
    public bool MovesFrom(string templateNode)
    {
        return TargetNode is not null && !string.Equals(TargetNode, templateNode, StringComparison.Ordinal);
    }
}
