namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// Everything a freshly cloned machine is finished with besides the credentials: its size, the limits of its plan and
/// the network it is given. It is read in one place before the first change of a create or a rebuild, so a mistake in
/// the settings stops the operation before anything is cloned or deleted.
/// </summary>
/// <param name="Sizing">The processors, memory and boot disk of the machine.</param>
/// <param name="Limits">The limits of its plan; none when the plan names none or no plan is known.</param>
/// <param name="Network">The network settings of its server.</param>
internal sealed record ProxmoxProvisioning(ProxmoxSizing Sizing, ProxmoxPlanLimits Limits, ProxmoxNetwork Network);
