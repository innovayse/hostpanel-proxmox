using System.Globalization;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;

/// <summary>
/// The paths of the Proxmox VE JSON API the plugin calls, below the API root. A node name and a task id are escaped
/// here, once.
/// </summary>
internal static class ProxmoxPaths
{
    /// <summary>The path of the version read.</summary>
    public const string Version = "version";

    /// <summary>The path of the cluster's resource list.</summary>
    public const string ClusterResources = "cluster/resources";

    /// <summary>The path that hands out the next free machine id.</summary>
    public const string NextId = "cluster/nextid";

    /// <summary>The start of the path of a node.</summary>
    private const string NodesSegment = "nodes/";

    /// <summary>The segment between a node and a machine id.</summary>
    private const string MachinesSegment = "/qemu/";

    /// <summary>The segment between a node and a task id.</summary>
    private const string TasksSegment = "/tasks/";

    /// <summary>The end of the path of a configuration.</summary>
    private const string ConfigSuffix = "/config";

    /// <summary>The end of the path of the live figures.</summary>
    private const string StatusSuffix = "/status/current";

    /// <summary>The end of the path of a clone.</summary>
    private const string CloneSuffix = "/clone";

    /// <summary>The end of the path of a disk resize.</summary>
    private const string ResizeSuffix = "/resize";

    /// <summary>The end of the path of a start.</summary>
    private const string StartSuffix = "/status/start";

    /// <summary>The end of the path of a shutdown.</summary>
    private const string ShutdownSuffix = "/status/shutdown";

    /// <summary>The end of the path of a restart.</summary>
    private const string RebootSuffix = "/status/reboot";

    /// <summary>The end of the path of a task's status.</summary>
    private const string TaskStatusSuffix = "/status";

    /// <summary>The segment after a machine that holds its snapshots.</summary>
    private const string SnapshotSegment = "/snapshot";

    /// <summary>The end of the path of a snapshot rollback.</summary>
    private const string RollbackSuffix = "/rollback";

    /// <summary>The end of the path of the history of a machine's figures.</summary>
    private const string HistorySuffix = "/rrddata";

    /// <summary>The end of the path of the backup of a node.</summary>
    private const string VzDumpSuffix = "/vzdump";

    /// <summary>The segment between a node and a storage.</summary>
    private const string StorageSegment = "/storage/";

    /// <summary>The segment after a storage that holds its content.</summary>
    private const string ContentSegment = "/content";

    /// <summary>The segment after a node that holds its machines.</summary>
    private const string NodeMachinesSegment = "/qemu";

    /// <summary>The segment after a machine that holds its firewall.</summary>
    private const string FirewallSegment = "/firewall";

    /// <summary>The end of the path of the firewall options.</summary>
    private const string OptionsSuffix = "/options";

    /// <summary>The end of the path of the firewall rules.</summary>
    private const string RulesSuffix = "/rules";

    /// <summary>The separator between a collection and the id of one of its members.</summary>
    private const char MemberSeparator = '/';

    /// <summary>Builds the path of a machine's configuration.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Config(string node, int vmid)
    {
        return Machine(node, vmid) + ConfigSuffix;
    }

    /// <summary>Builds the path of a machine's live figures.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Status(string node, int vmid)
    {
        return Machine(node, vmid) + StatusSuffix;
    }

    /// <summary>Builds the path of a machine's history of figures.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string History(string node, int vmid)
    {
        return Machine(node, vmid) + HistorySuffix;
    }

    /// <summary>Builds the path that clones a machine or template.</summary>
    /// <param name="node">The node the source is on.</param>
    /// <param name="vmid">The id of the source.</param>
    /// <returns>The path.</returns>
    public static string Clone(string node, int vmid)
    {
        return Machine(node, vmid) + CloneSuffix;
    }

    /// <summary>Builds the path that resizes a machine's disk.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Resize(string node, int vmid)
    {
        return Machine(node, vmid) + ResizeSuffix;
    }

    /// <summary>Builds the path that starts a machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Start(string node, int vmid)
    {
        return Machine(node, vmid) + StartSuffix;
    }

    /// <summary>Builds the path that shuts a machine down.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Shutdown(string node, int vmid)
    {
        return Machine(node, vmid) + ShutdownSuffix;
    }

    /// <summary>Builds the path that restarts a machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Reboot(string node, int vmid)
    {
        return Machine(node, vmid) + RebootSuffix;
    }

    /// <summary>Builds the path of a machine itself, which is where a delete is sent.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Machine(string node, int vmid)
    {
        return NodesSegment + Uri.EscapeDataString(node) + MachinesSegment + ProxmoxVmIds.Format(vmid);
    }

    /// <summary>Builds the path of a task's status.</summary>
    /// <param name="task">The task.</param>
    /// <returns>The path.</returns>
    public static string TaskStatus(ProxmoxTask task)
    {
        return NodesSegment + Uri.EscapeDataString(task.Node) + TasksSegment + Uri.EscapeDataString(task.Upid)
            + TaskStatusSuffix;
    }

    /// <summary>Builds the path of the snapshots of a machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Snapshots(string node, int vmid)
    {
        return Machine(node, vmid) + SnapshotSegment;
    }

    /// <summary>Builds the path of one snapshot, which is where a delete is sent.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="name">The name of the snapshot.</param>
    /// <returns>The path.</returns>
    public static string Snapshot(string node, int vmid, string name)
    {
        return Snapshots(node, vmid) + MemberSeparator + Uri.EscapeDataString(name);
    }

    /// <summary>Builds the path that rolls a machine back to a snapshot.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="name">The name of the snapshot.</param>
    /// <returns>The path.</returns>
    public static string Rollback(string node, int vmid, string name)
    {
        return Snapshot(node, vmid, name) + RollbackSuffix;
    }

    /// <summary>Builds the path that starts a backup on a node.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <returns>The path.</returns>
    public static string VzDump(string node)
    {
        return NodesSegment + Uri.EscapeDataString(node) + VzDumpSuffix;
    }

    /// <summary>Builds the path of the content of a storage, which is where the backups are listed.</summary>
    /// <param name="node">The node the storage is read on.</param>
    /// <param name="storage">The id of the storage.</param>
    /// <returns>The path.</returns>
    public static string StorageContent(string node, string storage)
    {
        return NodesSegment + Uri.EscapeDataString(node) + StorageSegment + Uri.EscapeDataString(storage)
            + ContentSegment;
    }

    /// <summary>Builds the path of one volume of a storage, which is where a backup is deleted.</summary>
    /// <param name="node">The node the storage is read on.</param>
    /// <param name="storage">The id of the storage.</param>
    /// <param name="volid">The id of the volume, which holds a colon and slashes; it is escaped as one segment.</param>
    /// <returns>The path.</returns>
    public static string StorageVolume(string node, string storage, string volid)
    {
        return StorageContent(node, storage) + MemberSeparator + Uri.EscapeDataString(volid);
    }

    /// <summary>Builds the path of the machines of a node, which is where a backup is restored to.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <returns>The path.</returns>
    public static string NodeMachines(string node)
    {
        return NodesSegment + Uri.EscapeDataString(node) + NodeMachinesSegment;
    }

    /// <summary>Builds the path of the firewall options of a machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string FirewallOptions(string node, int vmid)
    {
        return Machine(node, vmid) + FirewallSegment + OptionsSuffix;
    }

    /// <summary>Builds the path of the firewall rules of a machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string FirewallRules(string node, int vmid)
    {
        return Machine(node, vmid) + FirewallSegment + RulesSuffix;
    }

    /// <summary>Builds the path of one firewall rule, which is where a delete is sent.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="position">The position of the rule in the list.</param>
    /// <returns>The path.</returns>
    public static string FirewallRule(string node, int vmid, int position)
    {
        return FirewallRules(node, vmid) + MemberSeparator + position.ToString(CultureInfo.InvariantCulture);
    }
}
