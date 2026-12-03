using System.Globalization;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The caps on the transfer and the operations of a disk, which Proxmox VE keeps as parts of the text of the disk
/// (<c>mbps_rd</c>, <c>mbps_wr</c>, <c>iops_rd</c> and <c>iops_wr</c>). The plan names one figure each for transfer
/// and for operations, and it applies to reads and writes alike.
/// </summary>
internal static class ProxmoxDiskLimits
{
    /// <summary>The key of the read transfer cap.</summary>
    private const string MbpsRead = "mbps_rd";

    /// <summary>The key of the write transfer cap.</summary>
    private const string MbpsWrite = "mbps_wr";

    /// <summary>The key of the read operations cap.</summary>
    private const string IopsRead = "iops_rd";

    /// <summary>The key of the write operations cap.</summary>
    private const string IopsWrite = "iops_wr";

    /// <summary>Gives the text of a disk with the caps of a plan set; every other part stays as it is.</summary>
    /// <param name="spec">The configuration text of the disk.</param>
    /// <param name="limits">The limits of the plan; a cap it does not name is not touched.</param>
    /// <returns>The same text when the caps are set already or the plan names none.</returns>
    public static string With(string spec, ProxmoxPlanLimits limits)
    {
        var result = spec;
        if (limits.DiskMBps is { } mbps)
        {
            result = ProxmoxSpecText.Set(result, MbpsRead, Text(mbps));
            result = ProxmoxSpecText.Set(result, MbpsWrite, Text(mbps));
        }

        if (limits.DiskIops is { } iops)
        {
            result = ProxmoxSpecText.Set(result, IopsRead, Text(iops));
            result = ProxmoxSpecText.Set(result, IopsWrite, Text(iops));
        }

        return result;
    }

    /// <summary>Writes a figure as the platform reads it.</summary>
    /// <param name="value">The figure.</param>
    /// <returns>The figure in invariant digits.</returns>
    private static string Text(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
