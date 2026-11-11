using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// Finds the machines the plugin works on. A reference the host stores is the id of a machine, and the id alone is not
/// trusted: ids are reused after a delete, so a machine counts as the host's only when its description names the same
/// service. Another machine that has the id is not the server, and the host is told the server is not there.
/// </summary>
internal sealed class ProxmoxInventory
{
    /// <summary>The platform the machines are read from.</summary>
    private readonly IProxmoxApi _api;

    /// <summary>Initializes the inventory.</summary>
    /// <param name="api">The platform the machines are read from.</param>
    public ProxmoxInventory(IProxmoxApi api)
    {
        _api = api;
    }

    /// <summary>Finds the machine of a service.</summary>
    /// <param name="service">The service and the reference the plugin returned for it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The machine with its configuration, or <see langword="null"/> when the reference is not an id, no machine has
    /// it, or the machine that has it was not made for this service.
    /// </returns>
    public async Task<ProxmoxServer?> FindOwnedAsync(PanelService service, CancellationToken ct)
    {
        if (!ProxmoxVmIds.TryParse(service.ProvisioningRef, out var vmid))
        {
            return null;
        }

        var machines = await _api.ListMachinesAsync(ct);
        var machine = machines.FirstOrDefault(candidate => candidate.Vmid == vmid && !candidate.IsTemplate);
        if (machine is null)
        {
            return null;
        }

        var server = await LoadAsync(machine, ct);
        return ProxmoxMarkers.IsOwnedBy(server.Config.Description, service.ServiceId) ? server : null;
    }

    /// <summary>Reads the configuration of a machine the cluster lists.</summary>
    /// <param name="machine">The machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The machine with its configuration.</returns>
    public async Task<ProxmoxServer> LoadAsync(ProxmoxVm machine, CancellationToken ct)
    {
        var config = await _api.GetConfigAsync(machine.Node, machine.Vmid, ct);
        return new ProxmoxServer(machine, config);
    }

    /// <summary>Finds a template among the machines of a listing.</summary>
    /// <param name="machines">The machines and templates the cluster listed.</param>
    /// <param name="vmid">The id of the template.</param>
    /// <returns>The template, or <see langword="null"/> when no template has the id.</returns>
    public static ProxmoxVm? FindTemplate(IReadOnlyList<ProxmoxVm> machines, int vmid)
    {
        return machines.FirstOrDefault(candidate => candidate.IsTemplate && candidate.Vmid == vmid);
    }
}
