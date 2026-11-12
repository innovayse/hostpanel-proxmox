using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;

/// <summary>
/// The calls the plugin makes to one Proxmox VE cluster, in the plugin's own terms. A token the platform does not
/// accept (HTTP 401 or 403) is always a <see cref="Domain.Exceptions.ProxmoxAccessDeniedException"/>, whether or not an
/// earlier call changed something: the caller knows what it has written, and it decides whether the rejection is a
/// refusal or an unfinished operation. A cluster that gives no answer is a
/// <see cref="Domain.Exceptions.ProxmoxUnreachableException"/>. Any other failure, and any answer that is not the
/// platform's API, is an exception too, because the outcome is then unknown and the host retries. A call that starts an
/// asynchronous task returns it, and the caller waits for it.
/// </summary>
internal interface IProxmoxApi
{
    /// <summary>Reads the version of the platform.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The version text.</returns>
    Task<string> GetVersionAsync(CancellationToken ct);

    /// <summary>Lists every QEMU machine and template the token can see, on every node.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The machines and templates, in the order the platform gave them.</returns>
    Task<IReadOnlyList<ProxmoxVm>> ListMachinesAsync(CancellationToken ct);

    /// <summary>Reads the configuration of one machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The configuration.</returns>
    Task<ProxmoxVmConfig> GetConfigAsync(string node, int vmid, CancellationToken ct);

    /// <summary>Reads the live figures of one machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The figures.</returns>
    Task<ProxmoxVmStatus> GetStatusAsync(string node, int vmid, CancellationToken ct);

    /// <summary>Asks the platform for the next machine id that is free in the cluster.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The id.</returns>
    Task<int> NextIdAsync(CancellationToken ct);

    /// <summary>Starts a full clone of a template.</summary>
    /// <param name="node">The node the template is on; the clone is made there.</param>
    /// <param name="templateVmid">The id of the template.</param>
    /// <param name="order">The id, the name and the description of the new machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that makes the clone.</returns>
    Task<ProxmoxTask> CloneAsync(string node, int templateVmid, ProxmoxCloneOrder order, CancellationToken ct);

    /// <summary>Changes the configuration of one machine; the platform does it at once.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="change">What to change; a member left out is not touched.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the platform accepted the change.</returns>
    Task ChangeConfigAsync(string node, int vmid, ProxmoxConfigChange change, CancellationToken ct);

    /// <summary>Grows a disk to a size; the platform does it at once.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="diskKey">The configuration key of the disk.</param>
    /// <param name="sizeGiB">The size the disk should have, in GiB.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the platform accepted the new size.</returns>
    Task ResizeDiskAsync(string node, int vmid, string diskKey, long sizeGiB, CancellationToken ct);

    /// <summary>Starts a machine.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that starts it.</returns>
    Task<ProxmoxTask> StartAsync(string node, int vmid, CancellationToken ct);

    /// <summary>
    /// Shuts a machine down: a graceful shutdown that the platform turns into a power off when the guest does not
    /// answer in time.
    /// </summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that shuts it down.</returns>
    Task<ProxmoxTask> ShutdownAsync(string node, int vmid, CancellationToken ct);

    /// <summary>Restarts a running machine gracefully.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that restarts it.</returns>
    Task<ProxmoxTask> RebootAsync(string node, int vmid, CancellationToken ct);

    /// <summary>Deletes a stopped machine and every disk it owns.</summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The task that deletes it.</returns>
    Task<ProxmoxTask> DeleteAsync(string node, int vmid, CancellationToken ct);

    /// <summary>Reads where a task is.</summary>
    /// <param name="task">The task.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Running, succeeded or failed.</returns>
    Task<ProxmoxTaskState> GetTaskStateAsync(ProxmoxTask task, CancellationToken ct);
}
