namespace Innovayse.Hostpanel.Plugins.Proxmox.Domain;

/// <summary>
/// What a rebuild has to remember from before the old machine is deleted until the new one is finished: Proxmox VE
/// cannot keep it, because the machine that held it is gone for a while. A retry of a rebuild that stopped carries on
/// from it.
/// </summary>
/// <param name="Sizing">The size the old machine had, which the new one gets.</param>
/// <param name="Name">The name of the old machine, which the new one gets, or <see langword="null"/> for none.</param>
internal sealed record ProxmoxRebuildIntent(ProxmoxSizing Sizing, string? Name);
