namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// A plan the operator defined: Proxmox VE has no plans of its own, so the plugin's settings hold them.
/// </summary>
/// <param name="Name">The plan name a product selects.</param>
/// <param name="Cores">The number of virtual processors.</param>
/// <param name="MemoryMiB">The memory in MiB.</param>
/// <param name="DiskGiB">The size of the boot disk in GiB.</param>
/// <param name="Limits">The optional limits of the plan, none when the plan line names none.</param>
internal sealed record ProxmoxPlan(string Name, int Cores, int MemoryMiB, int DiskGiB, ProxmoxPlanLimits? Limits = null)
{
    /// <summary>Gets the limits of the plan; <see cref="ProxmoxPlanLimits.None"/> when the plan names none.</summary>
    public ProxmoxPlanLimits EffectiveLimits => Limits ?? ProxmoxPlanLimits.None;

    /// <summary>Gets the memory in bytes.</summary>
    public long MemoryBytes => MemoryMiB * ProxmoxSizes.BytesPerMiB;

    /// <summary>Gets the disk size in bytes.</summary>
    public long DiskBytes => DiskGiB * ProxmoxSizes.BytesPerGiB;

    /// <summary>Gets the size the plan gives a machine.</summary>
    public ProxmoxSizing Sizing => new(Cores, MemoryMiB, DiskBytes);
}
