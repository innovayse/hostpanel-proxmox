namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

/// <summary>
/// The configuration of a machine lacks something the plugin has to read to act safely, such as the boot disk or the
/// processors. Nothing is guessed: the operation is unfinished and throws.
/// </summary>
internal sealed class ProxmoxConfigUnreadableException : Exception
{
    /// <summary>The message of a machine whose configuration names no boot disk the plugin can read.</summary>
    public const string NoBootDisk = "The machine's configuration names no readable boot disk.";

    /// <summary>The message of a machine whose configuration states no processors or memory.</summary>
    public const string NoSize = "The machine's configuration states no processors or memory.";

    /// <summary>Initializes the exception.</summary>
    /// <param name="problem">What is missing; one of the constants of this class.</param>
    public ProxmoxConfigUnreadableException(string problem)
        : base(problem)
    {
    }
}
