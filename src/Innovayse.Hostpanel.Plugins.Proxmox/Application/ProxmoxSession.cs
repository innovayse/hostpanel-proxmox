using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// Everything the plugin can do on one Proxmox VE cluster, wired to one client. The host sends the server with every
/// call
/// and the plugin keeps no state, so a session lives for one call.
/// </summary>
public sealed class ProxmoxSession
{
    /// <summary>Initializes the session.</summary>
    /// <param name="api">The client of the cluster.</param>
    /// <param name="plansText">The text of the plans setting, or <see langword="null"/> when none is saved.</param>
    /// <param name="time">The clock and the timer of every wait.</param>
    /// <param name="timing">How often to read and how long to wait for a task or a lock.</param>
    /// <param name="logger">Structured logger.</param>
    public ProxmoxSession(IProxmoxApi api, string? plansText, TimeProvider time, ProxmoxTiming timing, ILogger logger)
    {
        var waiter = new ProxmoxWaiter(api, time, timing);
        var inventory = new ProxmoxInventory(api);
        var tags = new ProxmoxTagWriter(api);
        Power = new ProxmoxPowerControl(api, waiter, inventory, tags, logger);
        Lifecycle = new ProxmoxLifecycle(api, waiter, inventory, Power, tags, plansText, logger);
        Reports = new ProxmoxReports(api, inventory, plansText, time, logger);
    }

    /// <summary>Gets the power operations.</summary>
    public ProxmoxPowerControl Power { get; }

    /// <summary>Gets the operations that make, change and remove a server.</summary>
    public ProxmoxLifecycle Lifecycle { get; }

    /// <summary>Gets the read only operations.</summary>
    public ProxmoxReports Reports { get; }
}
