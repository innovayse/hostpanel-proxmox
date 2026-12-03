namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;

/// <summary>
/// The names the plugin gives its calls, for a failure message. They carry no address, no id and no value.
/// </summary>
internal static class ProxmoxOperations
{
    /// <summary>Reads the platform version.</summary>
    public const string GetVersion = "GetVersion";

    /// <summary>Lists the machines and templates.</summary>
    public const string ListMachines = "ListMachines";

    /// <summary>Reads a machine's configuration.</summary>
    public const string GetConfig = "GetConfig";

    /// <summary>Reads a machine's live figures.</summary>
    public const string GetStatus = "GetStatus";

    /// <summary>Asks for the next free machine id.</summary>
    public const string NextId = "NextId";

    /// <summary>Clones a template.</summary>
    public const string Clone = "Clone";

    /// <summary>Changes a machine's configuration.</summary>
    public const string ChangeConfig = "ChangeConfig";

    /// <summary>Grows a disk.</summary>
    public const string ResizeDisk = "ResizeDisk";

    /// <summary>Starts a machine.</summary>
    public const string Start = "Start";

    /// <summary>Shuts a machine down.</summary>
    public const string Shutdown = "Shutdown";

    /// <summary>Restarts a machine.</summary>
    public const string Reboot = "Reboot";

    /// <summary>Deletes a machine.</summary>
    public const string Delete = "Delete";

    /// <summary>Reads a task's status.</summary>
    public const string GetTask = "GetTask";

    /// <summary>Lists the snapshots of a machine.</summary>
    public const string ListSnapshots = "ListSnapshots";

    /// <summary>Takes a snapshot of a machine.</summary>
    public const string CreateSnapshot = "CreateSnapshot";

    /// <summary>Deletes a snapshot.</summary>
    public const string DeleteSnapshot = "DeleteSnapshot";

    /// <summary>Rolls a machine back to a snapshot.</summary>
    public const string RollbackSnapshot = "RollbackSnapshot";

    /// <summary>Lists the backups of a machine on a storage.</summary>
    public const string ListBackups = "ListBackups";

    /// <summary>Starts a backup of a machine.</summary>
    public const string StartBackup = "StartBackup";

    /// <summary>Deletes a backup.</summary>
    public const string DeleteBackup = "DeleteBackup";

    /// <summary>Restores a machine from a backup.</summary>
    public const string RestoreBackup = "RestoreBackup";

    /// <summary>Reads the firewall options of a machine.</summary>
    public const string GetFirewallOptions = "GetFirewallOptions";

    /// <summary>Switches the firewall of a machine on with open default policies.</summary>
    public const string OpenFirewall = "OpenFirewall";

    /// <summary>Lists the firewall rules of a machine.</summary>
    public const string ListFirewallRules = "ListFirewallRules";

    /// <summary>Adds a firewall rule to a machine.</summary>
    public const string AddFirewallRule = "AddFirewallRule";

    /// <summary>Deletes a firewall rule of a machine.</summary>
    public const string DeleteFirewallRule = "DeleteFirewallRule";

    /// <summary>Reads the history of a machine's network traffic.</summary>
    public const string GetTraffic = "GetTraffic";
}
