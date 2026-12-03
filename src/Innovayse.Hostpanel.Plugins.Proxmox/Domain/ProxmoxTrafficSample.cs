namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// One sample of a machine's network history: the platform keeps the average rate of the interfaces for a stretch of
/// time and not the bytes, so the traffic is worked out from the samples (see <see cref="ProxmoxTraffic"/>).
/// </summary>
/// <param name="Time">The end of the stretch the sample covers, in seconds since 1970.</param>
/// <param name="BytesPerSecond">
/// The average rate in and out together over the stretch, or <see langword="null"/> when the platform has no figure
/// for it, as for a machine that was not running.
/// </param>
internal sealed record ProxmoxTrafficSample(long Time, double? BytesPerSecond);
