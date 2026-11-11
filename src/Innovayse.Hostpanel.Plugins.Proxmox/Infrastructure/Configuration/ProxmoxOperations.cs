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
}
