namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// How long the plugin waits for an asynchronous Proxmox VE task or lock. The wait is bounded: once the time is used up
/// the
/// call throws, the host sees an unfinished operation and retries it, and every operation is safe to retry.
/// </summary>
/// <param name="PollInterval">The pause between two reads of a task or a lock.</param>
/// <param name="Timeout">The longest a single wait lasts.</param>
public sealed record ProxmoxTiming(TimeSpan PollInterval, TimeSpan Timeout)
{
    /// <summary>The seconds between two reads in production.</summary>
    private const int DefaultPollSeconds = 2;

    /// <summary>
    /// The seconds one wait lasts in production; a full clone of a large template can take a while, and a retry carries
    /// on from where it stopped.
    /// </summary>
    private const int DefaultTimeoutSeconds = 120;

    /// <summary>Gets the timing production runs with.</summary>
    public static ProxmoxTiming Default { get; } = new(
        TimeSpan.FromSeconds(DefaultPollSeconds),
        TimeSpan.FromSeconds(DefaultTimeoutSeconds));
}
