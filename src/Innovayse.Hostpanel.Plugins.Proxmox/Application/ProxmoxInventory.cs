using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// Finds the machines the plugin works on. A reference the host stores is the id of a machine, and the id alone is not
/// trusted: ids are reused after a delete, so a machine counts as the host's only when its description names this
/// installation and the same service. Another machine that has the id is not the server, and the host is told the
/// server is not there. What the plugin remembers about a machine it owns is read from its store, once, when the
/// machine is found.
/// </summary>
internal sealed class ProxmoxInventory
{
    /// <summary>The platform the machines are read from.</summary>
    private readonly IProxmoxApi _api;

    /// <summary>What the plugin remembers about the machines.</summary>
    private readonly IProxmoxMarks _marks;

    /// <summary>The identity of this installation, which a machine's description and tag must carry.</summary>
    private readonly string _installation;

    /// <summary>Initializes the inventory.</summary>
    /// <param name="api">The platform the machines are read from.</param>
    /// <param name="marks">What the plugin remembers about the machines.</param>
    /// <param name="installation">The identity of this installation.</param>
    public ProxmoxInventory(IProxmoxApi api, IProxmoxMarks marks, string installation)
    {
        _api = api;
        _marks = marks;
        _installation = installation;
    }

    /// <summary>Finds the machine of a service.</summary>
    /// <param name="service">The service and the reference the plugin returned for it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The machine with its configuration and marks, or <see langword="null"/> when the reference is not an id, no
    /// machine has it, or the machine that has it was not made for this service.
    /// </returns>
    public async Task<ProxmoxServer?> FindOwnedAsync(PanelService service, CancellationToken ct)
    {
        if (!ProxmoxVmIds.TryParse(service.ProvisioningRef, out var vmid))
        {
            return null;
        }

        var machines = await _api.ListMachinesAsync(ct);
        return await FindOwnedAmongAsync(machines.Where(candidate => candidate.Vmid == vmid), service.ServiceId, ct);
    }

    /// <summary>
    /// Finds the machine made for a service among machines that share something, such as a name or an id. A machine
    /// another party holds under the same name does not hide the one that is the service's. Templates are never
    /// servers and are skipped.
    /// </summary>
    /// <param name="candidates">The machines to look through, in the order to try them.</param>
    /// <param name="serviceId">The host's id of the service.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The first candidate whose description names this installation and the service, with its configuration and
    /// marks, or <see langword="null"/> when none does.
    /// </returns>
    public async Task<ProxmoxServer?> FindOwnedAmongAsync(
        IEnumerable<ProxmoxVm> candidates,
        int serviceId,
        CancellationToken ct)
    {
        foreach (var candidate in candidates.Where(machine => !machine.IsTemplate))
        {
            var config = await _api.GetConfigAsync(candidate.Node, candidate.Vmid, ct);
            if (!ProxmoxMarkers.IsOwnedBy(config.Description, _installation, serviceId))
            {
                continue;
            }

            return new ProxmoxServer(
                candidate,
                config,
                ProxmoxMarkers.IsManaged(config.Tags, _installation),
                await _marks.IsSetAsync(candidate.Vmid, ProxmoxMark.Suspended, ct),
                await _marks.IsSetAsync(candidate.Vmid, ProxmoxMark.RestartPending, ct));
        }

        return null;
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
