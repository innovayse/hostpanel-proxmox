using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The only marks the plugin leaves on a machine it makes: a description that names the installation and the service,
/// and a tag that names the installation once the machine is finished. Both carry the identity of the installation, so
/// two Hostpanel installations that share one cluster never take each other's machines for their own. What the plugin
/// remembers besides this (a suspension, a restart that is due, a rebuild that is running) lives in the plugin store,
/// see <see cref="ProxmoxMarkKeys"/>.
/// </summary>
internal static class ProxmoxMarkers
{
    /// <summary>The start of the tag a finished machine carries; the installation's identity follows it.</summary>
    private const string ManagedTagPrefix = "hostpanel-";

    /// <summary>The start of the description the plugin gives a machine at the moment it is cloned.</summary>
    private const string DescriptionPrefix = "Managed by Hostpanel installation ";

    /// <summary>The text between the installation and the service in the description.</summary>
    private const string ServiceInfix = ", service ";

    /// <summary>The separator between the lines of a description.</summary>
    private const char LineSeparator = '\n';

    /// <summary>
    /// Builds the tag a machine carries once the plugin finished making it. It is the last thing a create writes, and
    /// it is how a listing finds the machines of one installation.
    /// </summary>
    /// <param name="installation">The identity of the installation.</param>
    /// <returns>The tag.</returns>
    public static string ManagedTag(string installation)
    {
        return ManagedTagPrefix + installation;
    }

    /// <summary>Tells whether a tag text marks a machine this installation finished making.</summary>
    /// <param name="tags">The tag text, or <see langword="null"/> for none.</param>
    /// <param name="installation">The identity of the installation.</param>
    /// <returns><see langword="true"/> when the text holds the installation's managed tag.</returns>
    public static bool IsManaged(string? tags, string installation)
    {
        return ProxmoxTags.Contains(tags, ManagedTag(installation));
    }

    /// <summary>Builds the description of the machine of a service.</summary>
    /// <param name="installation">The identity of the installation.</param>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <returns>The description, which names the installation and the service and nothing else.</returns>
    public static string Description(string installation, int serviceId)
    {
        return DescriptionPrefix + installation + ServiceInfix + serviceId.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Tells whether a machine's description is the one the plugin gave it for a service of this installation. Only
    /// the first line counts, so a note an operator adds below it does not take the machine from the service.
    /// </summary>
    /// <param name="description">The description the machine has, or <see langword="null"/> for none.</param>
    /// <param name="installation">The identity of the installation.</param>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <returns>
    /// <see langword="true"/> when the first line of the description is exactly the plugin's for that installation and
    /// service.
    /// </returns>
    public static bool IsOwnedBy(string? description, string installation, int serviceId)
    {
        var first = (description ?? string.Empty)
            .Split(LineSeparator)
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.Length > 0);
        return string.Equals(first, Description(installation, serviceId), StringComparison.Ordinal);
    }
}
