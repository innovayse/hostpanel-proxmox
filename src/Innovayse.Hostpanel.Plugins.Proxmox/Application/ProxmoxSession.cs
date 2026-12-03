using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// Everything the plugin can do on one Proxmox VE cluster, wired to one client. The host sends the server with every
/// call, so a session lives for one call; what the plugin remembers about a machine is in the plugin store. Every part
/// works through a <see cref="ProxmoxChangeTracker"/> and tracked marks, so the session knows whether the call has
/// changed anything.
/// </summary>
internal sealed class ProxmoxSession
{
    /// <summary>Hands the calls to the client and records the ones that change something.</summary>
    private readonly ProxmoxChangeTracker _changes;

    /// <summary>Initializes the session.</summary>
    /// <param name="api">The client of the cluster.</param>
    /// <param name="storedMarks">What the plugin remembers about the machines of the cluster, in its store.</param>
    /// <param name="installation">The identity of this installation.</param>
    /// <param name="plansText">The text of the plans setting, or <see langword="null"/> when none is saved.</param>
    /// <param name="placement">The placement settings of a clone, as the operator saved them.</param>
    /// <param name="network">The network settings of the server, as the operator saved them.</param>
    /// <param name="backupStorageText">
    /// The text of the backup storage setting, or <see langword="null"/> when none is saved.
    /// </param>
    /// <param name="time">The clock and the timer of every wait.</param>
    /// <param name="timing">How often to read and how long to wait for a task or a lock.</param>
    /// <param name="logger">Structured logger.</param>
    public ProxmoxSession(
        IProxmoxApi api,
        IProxmoxMarks storedMarks,
        string installation,
        string? plansText,
        ProxmoxPlacementSettings placement,
        ProxmoxNetworkSettings network,
        string? backupStorageText,
        TimeProvider time,
        ProxmoxTiming timing,
        ILogger logger)
    {
        _changes = new ProxmoxChangeTracker(api);
        var marks = new ProxmoxTrackedMarks(storedMarks, _changes);
        var waiter = new ProxmoxWaiter(_changes, time, timing);
        var inventory = new ProxmoxInventory(_changes, marks, installation);
        var tags = new ProxmoxTagWriter(_changes);
        Power = new ProxmoxPowerControl(_changes, waiter, inventory, marks, logger);
        Lifecycle = new ProxmoxLifecycle(
            _changes,
            waiter,
            inventory,
            Power,
            tags,
            marks,
            installation,
            plansText,
            placement,
            network,
            logger);
        var restorer = new ProxmoxRestorer(_changes, marks, waiter, Power);
        Snapshots = new ProxmoxSnapshots(_changes, waiter, inventory, restorer, logger);
        Backups = new ProxmoxBackups(_changes, waiter, inventory, marks, restorer, backupStorageText, logger);
        Firewall = new ProxmoxFirewall(_changes, inventory, logger);
        Reports = new ProxmoxReports(_changes, inventory, marks, installation, plansText, time, logger);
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

    /// <summary>Gets the snapshot operations.</summary>
    public ProxmoxSnapshots Snapshots { get; }

    /// <summary>Gets the backup operations.</summary>
    public ProxmoxBackups Backups { get; }

    /// <summary>Gets the firewall operations.</summary>
    public ProxmoxFirewall Firewall { get; }

    /// <summary>Gets the read only operations.</summary>
    public ProxmoxReports Reports { get; }
}
