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
}
