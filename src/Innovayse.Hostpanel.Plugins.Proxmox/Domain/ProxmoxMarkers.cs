using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The marks the plugin leaves on a machine it makes, so it can tell its own machines from other ones and know where a
/// create, a rebuild or a change got to. Proxmox VE has no field for any of them, so a description and three tags carry
/// them.
/// </summary>
internal static class ProxmoxMarkers
{
    /// <summary>
    /// The tag a machine carries once the plugin finished making it. It is the last thing a create writes.
    /// </summary>
    public const string ManagedTag = "hostpanel";

    /// <summary>The tag a machine carries while the host has it suspended.</summary>
    public const string SuspendedTag = "hostpanel-suspended";

    /// <summary>
    /// The tag a machine carries from the moment a plan change or a password reset shuts it down because it ran, until
    /// it runs again. A retry that finds the tag on a stopped machine starts it.
    /// </summary>
    public const string RestartTag = "hostpanel-restart";

    /// <summary>The start of the description the plugin gives a machine at the moment it is cloned.</summary>
    private const string DescriptionPrefix = "Managed by Hostpanel, service ";

    /// <summary>The start of the line a rebuild adds to the description, which records the size it gives.</summary>
    private const string SizePrefix = "Size at the last rebuild: ";

    /// <summary>The key of the processors in the size line.</summary>
    private const string CoresKey = "cores";

    /// <summary>The key of the memory, in MiB, in the size line.</summary>
    private const string MemoryKey = "memory";

    /// <summary>The key of the boot disk, in bytes, in the size line.</summary>
    private const string DiskKey = "disk";

    /// <summary>The separator between the lines of a description.</summary>
    private const char LineSeparator = '\n';

    /// <summary>The separator between the parts of the size line.</summary>
    private const char PartSeparator = ' ';

    /// <summary>The separator between a key and its number in the size line.</summary>
    private const char ValueSeparator = '=';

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

    /// <summary>
    /// Tells whether a tag text marks a machine that was shut down for a change and has to be started.
    /// </summary>
    /// <param name="tags">The tag text, or <see langword="null"/> for none.</param>
    /// <returns><see langword="true"/> when the text holds the restart tag.</returns>
    public static bool IsRestartPending(string? tags)
    {
        return ProxmoxTags.Contains(tags, RestartTag);
    }

    /// <summary>Builds the description of the machine of a service.</summary>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <returns>The description, which names the service and nothing else.</returns>
    public static string Description(int serviceId)
    {
        return DescriptionPrefix + serviceId.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Builds the description of the machine a rebuild clones: the description of the service and a second line that
    /// records the size the machine must get. The clone carries it from the moment it exists, so a retry of a rebuild
    /// that stopped before the end gives the machine the size it had and not the template's.
    /// </summary>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <param name="sizing">The size the rebuilt machine gets.</param>
    /// <returns>The two line description.</returns>
    public static string Description(int serviceId, ProxmoxSizing sizing)
    {
        var size = string.Join(
            PartSeparator,
            Pair(CoresKey, sizing.Cores),
            Pair(MemoryKey, sizing.MemoryMiB),
            Pair(DiskKey, sizing.DiskBytes));
        return Description(serviceId) + LineSeparator + SizePrefix + size;
    }

    /// <summary>
    /// Tells whether a machine's description is the one the plugin gave it for a service. Only the first line counts,
    /// because a rebuild adds the size line below it.
    /// </summary>
    /// <param name="description">The description the machine has, or <see langword="null"/> for none.</param>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <returns>
    /// <see langword="true"/> when the first line of the description is exactly the plugin's for that service.
    /// </returns>
    public static bool IsOwnedBy(string? description, int serviceId)
    {
        var first = Lines(description).FirstOrDefault(line => line.Length > 0);
        return string.Equals(first, Description(serviceId), StringComparison.Ordinal);
    }

    /// <summary>Reads the size a rebuild recorded in a description.</summary>
    /// <param name="description">The description the machine has, or <see langword="null"/> for none.</param>
    /// <returns>
    /// The recorded size, or <see langword="null"/> when the description holds no size line or the line is not a size
    /// the plugin wrote.
    /// </returns>
    public static ProxmoxSizing? RecordedSizing(string? description)
    {
        var line = Lines(description).FirstOrDefault(
            candidate => candidate.StartsWith(SizePrefix, StringComparison.Ordinal));
        if (line is null)
        {
            return null;
        }

        var values = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var part in line[SizePrefix.Length..].Split(PartSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split(ValueSeparator, 2);
            if (pair.Length != 2
                || !long.TryParse(pair[1], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                continue;
            }

            values[pair[0]] = number;
        }

        if (!values.TryGetValue(CoresKey, out var cores)
            || !values.TryGetValue(MemoryKey, out var memory)
            || !values.TryGetValue(DiskKey, out var disk)
            || cores is < 1 or > int.MaxValue
            || memory is < 1 or > int.MaxValue
            || disk < 1)
        {
            return null;
        }

        return new ProxmoxSizing((int)cores, (int)memory, disk);
    }

    /// <summary>Splits a description into trimmed lines.</summary>
    /// <param name="description">The description, or <see langword="null"/> for none.</param>
    /// <returns>The lines in order; none for no description.</returns>
    private static IEnumerable<string> Lines(string? description)
    {
        return (description ?? string.Empty).Split(LineSeparator).Select(line => line.Trim());
    }

    /// <summary>Writes one key and its number of the size line.</summary>
    /// <param name="key">The key.</param>
    /// <param name="value">The number.</param>
    /// <returns>The pair as <c>key=number</c>.</returns>
    private static string Pair(string key, long value)
    {
        return key + ValueSeparator + value.ToString(CultureInfo.InvariantCulture);
    }
}
