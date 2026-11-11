using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The marks the plugin leaves on a machine it makes, so it can tell its own machines from other ones and know where a
/// create got to. Proxmox VE has no field for either, so a description and two tags carry them.
/// </summary>
internal static class ProxmoxMarkers
{
    /// <summary>
    /// The tag a machine carries once the plugin finished making it. It is the last thing a create writes.
    /// </summary>
    public const string ManagedTag = "hostpanel";

    /// <summary>The tag a machine carries while the host has it suspended.</summary>
    public const string SuspendedTag = "hostpanel-suspended";

    /// <summary>The start of the description the plugin gives a machine at the moment it is cloned.</summary>
    private const string DescriptionPrefix = "Managed by Hostpanel, service ";

    /// <summary>Tells whether a tag text marks a machine the plugin finished making.</summary>
    /// <param name="tags">The tag text, or <see langword="null"/> for none.</param>
    /// <returns><see langword="true"/> when the text holds the managed tag.</returns>
    public static bool IsManaged(string? tags)
    {
        return ProxmoxTags.Contains(tags, ManagedTag);
    }

    /// <summary>
    /// Tells whether a tag text marks a server the host has suspended. The one rule every reader uses.
    /// </summary>
    /// <param name="tags">The tag text, or <see langword="null"/> for none.</param>
    /// <returns><see langword="true"/> when the text holds the suspended tag.</returns>
    public static bool IsSuspended(string? tags)
    {
        return ProxmoxTags.Contains(tags, SuspendedTag);
    }

    /// <summary>Builds the description of the machine of a service.</summary>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <returns>The description, which names the service and nothing else.</returns>
    public static string Description(int serviceId)
    {
        return DescriptionPrefix + serviceId.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Tells whether a machine's description is the one the plugin gave it for a service.</summary>
    /// <param name="description">The description the machine has, or <see langword="null"/> for none.</param>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <returns><see langword="true"/> when the description is exactly the plugin's for that service.</returns>
    public static bool IsOwnedBy(string? description, int serviceId)
    {
        return description is not null
            && string.Equals(description.Trim(), Description(serviceId), StringComparison.Ordinal);
    }
}
