using System.Globalization;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// How long the plugin waits for an asynchronous Proxmox VE task or lock. The wait is bounded: once the time is used up
/// the call throws, the host sees an unfinished operation and retries it, and every operation is safe to retry.
/// </summary>
/// <param name="PollInterval">The pause between two reads of a task or a lock.</param>
/// <param name="Timeout">The longest a single wait lasts.</param>
internal sealed record ProxmoxTiming(TimeSpan PollInterval, TimeSpan Timeout)
{
    /// <summary>
    /// The shortest wait an operator can set, in seconds: shorter than a clone of even a small template, so a smaller
    /// value would only make every create end as an unfinished operation.
    /// </summary>
    public const int MinTimeoutSeconds = 30;

    /// <summary>
    /// The longest wait an operator can set, in seconds. One call holds a worker of the host for that long, so an hour
    /// is the most a retrying host should be asked to wait.
    /// </summary>
    public const int MaxTimeoutSeconds = 3600;

    /// <summary>
    /// The seconds between two reads in production. A task of Proxmox VE takes seconds at least, so a faster poll only
    /// adds requests; it is not a setting because no operator needs another value.
    /// </summary>
    private const int DefaultPollSeconds = 2;

    /// <summary>
    /// The seconds one wait lasts unless the operator sets another; a full clone of a large template can take a while,
    /// and a retry carries on from where it stopped.
    /// </summary>
    private const int DefaultTimeoutSeconds = 120;

    /// <summary>
    /// The message of a timeout setting that is not a whole number in range; fixed text built from the range limits.
    /// </summary>
    private static readonly string TimeoutInvalid = string.Format(
        CultureInfo.InvariantCulture,
        "The task timeout setting is not a whole number of seconds between {0} and {1}.",
        MinTimeoutSeconds,
        MaxTimeoutSeconds);

    /// <summary>Gets the timing production runs with when the operator sets nothing.</summary>
    public static ProxmoxTiming Default { get; } = new(
        TimeSpan.FromSeconds(DefaultPollSeconds),
        TimeSpan.FromSeconds(DefaultTimeoutSeconds));

    /// <summary>Reads the timing from the operator's timeout setting.</summary>
    /// <param name="timeoutSeconds">The text of the setting, or <see langword="null"/> when none is saved.</param>
    /// <returns>The default timing for a blank or missing setting; otherwise the default poll and the set timeout.</returns>
    /// <exception cref="ProxmoxSettingException">
    /// The text is not a whole number of seconds from <see cref="MinTimeoutSeconds"/> to
    /// <see cref="MaxTimeoutSeconds"/>.
    /// </exception>
    public static ProxmoxTiming FromSetting(string? timeoutSeconds)
    {
        if (string.IsNullOrWhiteSpace(timeoutSeconds))
        {
            return Default;
        }

        if (!int.TryParse(timeoutSeconds.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || seconds is < MinTimeoutSeconds or > MaxTimeoutSeconds)
        {
            throw new ProxmoxSettingException(TimeoutInvalid);
        }

        return Default with { Timeout = TimeSpan.FromSeconds(seconds) };
    }
}
