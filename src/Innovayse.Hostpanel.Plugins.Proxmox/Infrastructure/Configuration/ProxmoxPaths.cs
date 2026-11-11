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

    /// <summary>Builds the path of a machine's configuration.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Config(string node, int vmid)
    {
        return Machine(node, vmid) + "/config";
    }

    /// <summary>Builds the path of a machine's live figures.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Status(string node, int vmid)
    {
        return Machine(node, vmid) + "/status/current";
    }

    /// <summary>Builds the path that clones a machine or template.</summary>
    /// <param name="node">The node the source is on.</param>
    /// <param name="vmid">The id of the source.</param>
    /// <returns>The path.</returns>
    public static string Clone(string node, int vmid)
    {
        return Machine(node, vmid) + "/clone";
    }

    /// <summary>Builds the path that resizes a machine's disk.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Resize(string node, int vmid)
    {
        return Machine(node, vmid) + "/resize";
    }

    /// <summary>Builds the path that starts a machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Start(string node, int vmid)
    {
        return Machine(node, vmid) + "/status/start";
    }

    /// <summary>Builds the path that shuts a machine down.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Shutdown(string node, int vmid)
    {
        return Machine(node, vmid) + "/status/shutdown";
    }

    /// <summary>Builds the path that restarts a machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Reboot(string node, int vmid)
    {
        return Machine(node, vmid) + "/status/reboot";
    }

    /// <summary>Builds the path of a machine itself, which is where a delete is sent.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <returns>The path.</returns>
    public static string Machine(string node, int vmid)
    {
        return "nodes/" + Uri.EscapeDataString(node) + "/qemu/" + ProxmoxVmIds.Format(vmid);
    }

    /// <summary>Builds the path of a task's status.</summary>
    /// <param name="task">The task.</param>
    /// <returns>The path.</returns>
    public static string TaskStatus(ProxmoxTask task)
    {
        return "nodes/" + Uri.EscapeDataString(task.Node) + "/tasks/" + Uri.EscapeDataString(task.Upid) + "/status";
    }
}
