namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// The optional limits a plan line can add after its four sizes, each written as <c>key=value</c>. A limit that a plan
/// does not name is <see langword="null"/> and is left as it is on the machine: the plugin only ever sets what a plan
/// states, and never removes a limit an operator set by hand.
/// </summary>
/// <param name="CpuLimit">
/// <c>cpulimit</c>: the most processor time the machine may use, in whole processors (Proxmox VE <c>cpulimit</c>).
/// </param>
/// <param name="CpuUnits">
/// <c>cpuunits</c>: the processor weight against other machines (Proxmox VE <c>cpuunits</c>).
/// </param>
/// <param name="NetRateMBps">
/// <c>rate</c>: the cap on the first network interface, in megabytes per second (the <c>rate</c> of the interface).
/// </param>
/// <param name="DiskMBps">
/// <c>mbps</c>: the cap on the transfer of the boot disk, in megabytes per second, for reads and writes alike.
/// </param>
/// <param name="DiskIops">
/// <c>iops</c>: the cap on the operations of the boot disk per second, for reads and writes alike.
/// </param>
/// <param name="TrafficGiB">
/// <c>traffic</c>: the traffic allowance the usage answer reports as the bandwidth limit, in GiB. It is not sent to the
/// platform, which has no allowance of its own.
/// </param>
internal sealed record ProxmoxPlanLimits(
    int? CpuLimit = null,
    int? CpuUnits = null,
    int? NetRateMBps = null,
    int? DiskMBps = null,
    int? DiskIops = null,
    int? TrafficGiB = null)
{
    /// <summary>Gets the limits of a plan that names none.</summary>
    public static ProxmoxPlanLimits None { get; } = new();

    /// <summary>Gets the traffic allowance in bytes, or <see langword="null"/> when the plan names none.</summary>
    public long? TrafficBytes => TrafficGiB is { } gib ? gib * ProxmoxSizes.BytesPerGiB : null;
}
