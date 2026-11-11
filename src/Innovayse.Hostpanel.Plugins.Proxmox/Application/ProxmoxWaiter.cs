using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// Waits for what Proxmox VE does in the background: a task, and the lock a clone or a move leaves on a machine. Each
/// wait
/// is bounded by <see cref="ProxmoxTiming"/>, and the clock and the pause come from a <see cref="TimeProvider"/>, so a
/// test
/// controls both.
/// </summary>
public sealed class ProxmoxWaiter
{
    /// <summary>The message of the timeout; it names no machine and no task.</summary>
    private const string TimedOutMessage = "Proxmox VE did not finish in the time the plugin waits for.";

    /// <summary>The message of a task state the plugin does not know.</summary>
    private const string UnknownStateMessage = "Proxmox VE reported a task state the plugin does not know.";

    /// <summary>The platform the tasks and locks are read from.</summary>
    private readonly IProxmoxApi _api;

    /// <summary>The clock and the timer of every pause.</summary>
    private readonly TimeProvider _time;

    /// <summary>How often to read and how long to wait.</summary>
    private readonly ProxmoxTiming _timing;

    /// <summary>Initializes the waiter.</summary>
    /// <param name="api">The platform the tasks and locks are read from.</param>
    /// <param name="time">The clock and the timer of every pause.</param>
    /// <param name="timing">How often to read and how long to wait.</param>
    public ProxmoxWaiter(IProxmoxApi api, TimeProvider time, ProxmoxTiming timing)
    {
        _api = api;
        _time = time;
        _timing = timing;
    }

    /// <summary>Waits until a task ends.</summary>
    /// <param name="task">The task.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the task ended with success.</returns>
    /// <exception cref="ProxmoxTaskFailedException">The task ended without success.</exception>
    /// <exception cref="TimeoutException">The task was still running when the wait ran out.</exception>
    public async Task WaitForTaskAsync(ProxmoxTask task, CancellationToken ct)
    {
        await PollAsync(() => _api.GetTaskStateAsync(task, ct), IsFinished, ct);
    }

    /// <summary>
    /// Waits until a machine carries no lock, which is when a clone, a backup or a move on it has ended.
    /// </summary>
    /// <param name="node">The node the machine is on.</param>
    /// <param name="vmid">The id of the machine.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The configuration read last, which is the one without a lock.</returns>
    /// <exception cref="TimeoutException">The machine was still locked when the wait ran out.</exception>
    public Task<ProxmoxVmConfig> WaitForUnlockAsync(string node, int vmid, CancellationToken ct)
    {
        return PollAsync(() => _api.GetConfigAsync(node, vmid, ct), config => !config.IsLocked, ct);
    }

    /// <summary>
    /// Reads until the answer says it is done, pausing between reads, and gives up when the time is used up.
    /// </summary>
    /// <typeparam name="T">What each read answers.</typeparam>
    /// <param name="read">Reads once.</param>
    /// <param name="isDone">
    /// Tells whether an answer is the final one; it may throw for an answer that is final and bad.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The final answer.</returns>
    /// <exception cref="TimeoutException">No read gave a final answer before the time ran out.</exception>
    private async Task<T> PollAsync<T>(Func<Task<T>> read, Func<T, bool> isDone, CancellationToken ct)
    {
        var deadline = _time.GetUtcNow() + _timing.Timeout;
        while (true)
        {
            var current = await read();
            if (isDone(current))
            {
                return current;
            }

            if (_time.GetUtcNow() >= deadline)
            {
                throw new TimeoutException(TimedOutMessage);
            }

            await Task.Delay(_timing.PollInterval, _time, ct);
        }
    }

    /// <summary>Tells whether a task ended, and fails for one that ended badly.</summary>
    /// <param name="state">Where the task is.</param>
    /// <returns>
    /// <see langword="true"/> when the task ended with success, <see langword="false"/> while it runs.
    /// </returns>
    /// <exception cref="ProxmoxTaskFailedException">The task ended without success.</exception>
    /// <exception cref="InvalidOperationException">The state is not one the plugin knows.</exception>
    private static bool IsFinished(ProxmoxTaskState state)
    {
        return state switch
        {
            ProxmoxTaskState.Succeeded => true,
            ProxmoxTaskState.Running => false,
            ProxmoxTaskState.Failed => throw new ProxmoxTaskFailedException(),
            _ => throw new InvalidOperationException(UnknownStateMessage),
        };
    }
}
