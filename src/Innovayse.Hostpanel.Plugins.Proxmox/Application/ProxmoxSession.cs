using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// Everything the plugin can do on one Proxmox VE cluster, wired to one client. The host sends the server with every
/// call and the plugin keeps no state, so a session lives for one call. Every part works through a
/// <see cref="ProxmoxChangeTracker"/>, so the session knows whether the call has changed anything.
/// </summary>
internal sealed class ProxmoxSession
{
    /// <summary>Hands the calls to the client and records the ones that change something.</summary>
    private readonly ProxmoxChangeTracker _changes;

    /// <summary>Initializes the session.</summary>
    /// <param name="api">The client of the cluster.</param>
    /// <param name="plansText">The text of the plans setting, or <see langword="null"/> when none is saved.</param>
    /// <param name="time">The clock and the timer of every wait.</param>
    /// <param name="timing">How often to read and how long to wait for a task or a lock.</param>
    /// <param name="logger">Structured logger.</param>
    public ProxmoxSession(IProxmoxApi api, string? plansText, TimeProvider time, ProxmoxTiming timing, ILogger logger)
    {
        _changes = new ProxmoxChangeTracker(api);
        var waiter = new ProxmoxWaiter(_changes, time, timing);
        var inventory = new ProxmoxInventory(_changes);
        var tags = new ProxmoxTagWriter(_changes);
        Power = new ProxmoxPowerControl(_changes, waiter, inventory, tags, logger);
        Lifecycle = new ProxmoxLifecycle(_changes, waiter, inventory, Power, tags, plansText, logger);
        Reports = new ProxmoxReports(_changes, inventory, plansText, time, logger);
    }

    /// <summary>
    /// Gets a value indicating whether the call has changed something on the cluster, which decides whether a rejected
    /// token is a refusal or an unfinished operation.
    /// </summary>
    public bool HasChanged => _changes.HasChanged;

    /// <summary>Gets the power operations.</summary>
    public ProxmoxPowerControl Power { get; }

    /// <summary>Gets the operations that make, change and remove a server.</summary>
    public ProxmoxLifecycle Lifecycle { get; }

    /// <summary>Gets the read only operations.</summary>
    public ProxmoxReports Reports { get; }
}
