namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The traffic of a machine over the period of its history, worked out from the samples. Proxmox VE reports the rate of
/// a sample and not the bytes, so a sample counts for the time since the sample before it. The figure is an estimate:
/// it is as exact as the consolidated history is, and it covers the period the history holds (the last month), not a
/// billing period.
/// </summary>
internal static class ProxmoxTraffic
{
    /// <summary>Adds up the bytes the samples stand for.</summary>
    /// <param name="samples">The samples, in any order.</param>
    /// <returns>
    /// The traffic in bytes, or <see langword="null"/> when no sample holds a figure, so a machine without history is
    /// not reported as one that sent nothing.
    /// </returns>
    public static long? TotalBytes(IReadOnlyList<ProxmoxTrafficSample> samples)
    {
        var ordered = samples.OrderBy(sample => sample.Time).ToList();
        double total = 0;
        var counted = false;
        for (var index = 1; index < ordered.Count; index++)
        {
            var seconds = ordered[index].Time - ordered[index - 1].Time;
            if (seconds <= 0 || ordered[index].BytesPerSecond is not { } rate || rate < 0)
            {
                continue;
            }

            total += rate * seconds;
            counted = true;
        }

        if (!counted)
        {
            return null;
        }

        return total >= long.MaxValue ? long.MaxValue : (long)Math.Round(total);
    }
}
