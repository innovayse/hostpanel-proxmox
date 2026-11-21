namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// Writes a pending task as the text the plugin store keeps, and reads it back. The text is three lines: the node, the
/// task id and the name. The name comes last and may hold anything, so it is read as the rest of the text.
/// </summary>
internal static class ProxmoxPendingTaskText
{
    /// <summary>The separator between the parts.</summary>
    private const char PartSeparator = '\n';

    /// <summary>The number of parts in the text.</summary>
    private const int PartCount = 3;

    /// <summary>Writes a pending task.</summary>
    /// <param name="pending">The task.</param>
    /// <returns>The text.</returns>
    public static string Write(ProxmoxPendingTask pending)
    {
        return string.Join(PartSeparator, pending.Task.Node, pending.Task.Upid, pending.Name);
    }

    /// <summary>Reads a pending task the plugin wrote.</summary>
    /// <param name="text">The stored text, or <see langword="null"/> for none.</param>
    /// <returns>
    /// The task, or <see langword="null"/> when there is no text or it does not hold a node, a task id and a name.
    /// </returns>
    public static ProxmoxPendingTask? Read(string? text)
    {
        var parts = text?.Split(PartSeparator, PartCount);
        if (parts is not { Length: PartCount } || parts.Any(string.IsNullOrEmpty))
        {
            return null;
        }

        return new ProxmoxPendingTask(parts[2], new ProxmoxTask(parts[0], parts[1]));
    }
}
