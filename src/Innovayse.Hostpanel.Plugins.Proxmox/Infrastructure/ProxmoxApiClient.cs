using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Innovayse.Hostpanel.Plugins.Proxmox.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure;

/// <summary>
/// Calls one Proxmox VE cluster's JSON API over the client the host's transport provides. Reads use GET and deletes use
/// DELETE with their arguments in the address, which never holds a secret; changes use POST or PUT with a form body,
/// which is where a password goes. It never logs, and it never reads a sentence the platform wrote: a token the
/// platform does not accept (HTTP 401 or 403) is always a <see cref="ProxmoxAccessDeniedException"/>, whatever was sent
/// before, a cluster that gives no answer is a <see cref="ProxmoxUnreachableException"/>, and every other failure is a
/// <see cref="ProxmoxApiException"/> that names the call and the status.
/// </summary>
internal sealed class ProxmoxApiClient : IProxmoxApi
{
    /// <summary>The media type the plugin asks the platform to answer in.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>
    /// The most bytes of an answer the plugin reads. The biggest answer is the resource list of a large cluster, which
    /// is a few hundred bytes per machine; anything above this is not a Proxmox VE answer the plugin can use.
    /// </summary>
    internal const int MaxReplyBytes = 4 * 1024 * 1024;

    /// <summary>How many bytes are read from the answer at a time.</summary>
    private const int ReadChunkBytes = 8192;

    /// <summary>The client from the host's transport; the host owns its connection pool.</summary>
    private readonly HttpClient _http;

    /// <summary>Where the cluster answers and the token the requests are signed with.</summary>
    private readonly ProxmoxEndpoint _endpoint;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">The client created by the host's transport for this operation.</param>
    /// <param name="endpoint">Where the cluster answers and the token to sign with.</param>
    public ProxmoxApiClient(HttpClient http, ProxmoxEndpoint endpoint)
    {
        _http = http;
        _endpoint = endpoint;
    }

    /// <inheritdoc/>
    public async Task<string> GetVersionAsync(CancellationToken ct)
    {
        var reply = await SendAsync(Get(ProxmoxOperations.GetVersion, ProxmoxPaths.Version), ct);
        return reply.Object?.Text(ProxmoxFields.Version)
            ?? throw Malformed(ProxmoxOperations.GetVersion, reply.Status, ProxmoxProblems.NoVersion);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ProxmoxVm>> ListMachinesAsync(CancellationToken ct)
    {
        var call = Get(
            ProxmoxOperations.ListMachines,
            ProxmoxPaths.ClusterResources,
            Pair(ProxmoxFields.Type, ProxmoxFields.TypeMachines));
        var reply = await SendAsync(call, ct);
        return reply.Items
            .Where(IsQemu)
            .Select(item => ToMachine(item, reply.Status))
            .ToList();
    }

    /// <inheritdoc/>
    public async Task<ProxmoxVmConfig> GetConfigAsync(string node, int vmid, CancellationToken ct)
    {
        var reply = await SendAsync(Get(ProxmoxOperations.GetConfig, ProxmoxPaths.Config(node, vmid)), ct);
        var wire = reply.Object
            ?? throw Malformed(ProxmoxOperations.GetConfig, reply.Status, ProxmoxProblems.NoConfiguration);
        return new ProxmoxVmConfig(
            wire.Text(ProxmoxFields.Description),
            !string.IsNullOrEmpty(wire.Text(ProxmoxFields.Lock)),
            wire.Text(ProxmoxFields.Tags),
            wire.Integer(ProxmoxFields.Cores),
            wire.Integer(ProxmoxFields.Memory),
            ProxmoxBootDisk.Find(wire.Fields));
    }

    /// <inheritdoc/>
    public async Task<ProxmoxVmStatus> GetStatusAsync(string node, int vmid, CancellationToken ct)
    {
        var reply = await SendAsync(Get(ProxmoxOperations.GetStatus, ProxmoxPaths.Status(node, vmid)), ct);
        var wire = reply.Object ?? throw Malformed(ProxmoxOperations.GetStatus, reply.Status, ProxmoxProblems.NoStatus);
        return new ProxmoxVmStatus(
            PowerOf(wire.Text(ProxmoxFields.Status)),
            wire.Number(ProxmoxFields.Cpu),
            wire.Long(ProxmoxFields.Mem),
            wire.Long(ProxmoxFields.MaxMem),
            wire.Long(ProxmoxFields.MaxDisk));
    }

    /// <inheritdoc/>
    public async Task<int> NextIdAsync(CancellationToken ct)
    {
        var reply = await SendAsync(Get(ProxmoxOperations.NextId, ProxmoxPaths.NextId), ct);
        return ProxmoxVmIds.TryParse(reply.Value, out var vmid)
            ? vmid
            : throw Malformed(ProxmoxOperations.NextId, reply.Status, ProxmoxProblems.NoMachineId);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> CloneAsync(
        string node,
        int templateVmid,
        ProxmoxCloneOrder order,
        CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>
        {
            Pair(ProxmoxFields.NewId, ProxmoxVmIds.Format(order.NewVmid)),
            Pair(ProxmoxFields.Full, ProxmoxFields.On),
            Pair(ProxmoxFields.Description, order.Description),
        };
        if (order.Name is not null)
        {
            arguments.Add(Pair(ProxmoxFields.Name, order.Name));
        }

        var path = ProxmoxPaths.Clone(node, templateVmid);
        var reply = await SendAsync(new ProxmoxCall(HttpMethod.Post, ProxmoxOperations.Clone, path, arguments), ct);
        return TaskOf(node, reply, ProxmoxOperations.Clone);
    }

    /// <inheritdoc/>
    public async Task ChangeConfigAsync(string node, int vmid, ProxmoxConfigChange change, CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>();
        if (change.Cores is { } cores)
        {
            arguments.Add(Pair(ProxmoxFields.Cores, cores.ToString(CultureInfo.InvariantCulture)));
        }

        if (change.MemoryMiB is { } memory)
        {
            arguments.Add(Pair(ProxmoxFields.Memory, memory.ToString(CultureInfo.InvariantCulture)));
        }

        if (change.Tags is not null)
        {
            // An empty tag text is not a value Proxmox VE takes; removing every tag is a delete of the setting.
            arguments.Add(
                change.Tags.Length == 0
                    ? Pair(ProxmoxFields.Delete, ProxmoxFields.Tags)
                    : Pair(ProxmoxFields.Tags, change.Tags));
        }

        if (change.CloudInitUser is not null)
        {
            arguments.Add(Pair(ProxmoxFields.CloudInitUser, change.CloudInitUser));
        }

        if (change.CloudInitPassword is not null)
        {
            arguments.Add(Pair(ProxmoxFields.CloudInitPassword, change.CloudInitPassword));
        }

        if (change.SshPublicKey is not null)
        {
            // The platform reads this parameter URL encoded, on top of the form encoding every parameter gets.
            arguments.Add(Pair(ProxmoxFields.SshKeys, Uri.EscapeDataString(change.SshPublicKey)));
        }

        await SendAsync(
            new ProxmoxCall(HttpMethod.Put, ProxmoxOperations.ChangeConfig, ProxmoxPaths.Config(node, vmid), arguments),
            ct);
    }

    /// <inheritdoc/>
    public async Task ResizeDiskAsync(string node, int vmid, string diskKey, long sizeGiB, CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>
        {
            Pair(ProxmoxFields.Disk, diskKey),
            Pair(ProxmoxFields.Size, sizeGiB.ToString(CultureInfo.InvariantCulture) + ProxmoxFields.GibUnit),
        };
        await SendAsync(
            new ProxmoxCall(HttpMethod.Put, ProxmoxOperations.ResizeDisk, ProxmoxPaths.Resize(node, vmid), arguments),
            ct);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> StartAsync(string node, int vmid, CancellationToken ct)
    {
        var reply = await SendAsync(
            new ProxmoxCall(HttpMethod.Post, ProxmoxOperations.Start, ProxmoxPaths.Start(node, vmid), []),
            ct);
        return TaskOf(node, reply, ProxmoxOperations.Start);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> ShutdownAsync(string node, int vmid, CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>
        {
            Pair(ProxmoxFields.Timeout, ProxmoxFields.GuestTimeoutSeconds),
            Pair(ProxmoxFields.ForceStop, ProxmoxFields.On),
        };
        var reply = await SendAsync(
            new ProxmoxCall(HttpMethod.Post, ProxmoxOperations.Shutdown, ProxmoxPaths.Shutdown(node, vmid), arguments),
            ct);
        return TaskOf(node, reply, ProxmoxOperations.Shutdown);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> RebootAsync(string node, int vmid, CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>
        {
            Pair(ProxmoxFields.Timeout, ProxmoxFields.GuestTimeoutSeconds),
        };
        var reply = await SendAsync(
            new ProxmoxCall(HttpMethod.Post, ProxmoxOperations.Reboot, ProxmoxPaths.Reboot(node, vmid), arguments),
            ct);
        return TaskOf(node, reply, ProxmoxOperations.Reboot);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTask> DeleteAsync(string node, int vmid, CancellationToken ct)
    {
        var arguments = new List<KeyValuePair<string, string>>
        {
            Pair(ProxmoxFields.Purge, ProxmoxFields.On),
            Pair(ProxmoxFields.DestroyUnreferencedDisks, ProxmoxFields.On),
        };
        var reply = await SendAsync(
            new ProxmoxCall(HttpMethod.Delete, ProxmoxOperations.Delete, ProxmoxPaths.Machine(node, vmid), arguments),
            ct);
        return TaskOf(node, reply, ProxmoxOperations.Delete);
    }

    /// <inheritdoc/>
    public async Task<ProxmoxTaskState> GetTaskStateAsync(ProxmoxTask task, CancellationToken ct)
    {
        var reply = await SendAsync(Get(ProxmoxOperations.GetTask, ProxmoxPaths.TaskStatus(task)), ct);
        var wire = reply.Object
            ?? throw Malformed(ProxmoxOperations.GetTask, reply.Status, ProxmoxProblems.NoTaskStatus);
        var status = wire.Text(ProxmoxFields.Status);
        if (string.Equals(status, ProxmoxFields.StatusRunning, StringComparison.Ordinal))
        {
            return ProxmoxTaskState.Running;
        }

        if (!string.Equals(status, ProxmoxFields.StatusStopped, StringComparison.Ordinal))
        {
            throw Malformed(ProxmoxOperations.GetTask, reply.Status, ProxmoxProblems.UnknownTaskStatus);
        }

        return IsSuccess(wire.Text(ProxmoxFields.ExitStatus)) ? ProxmoxTaskState.Succeeded : ProxmoxTaskState.Failed;
    }

    /// <summary>Builds one argument.</summary>
    /// <param name="name">The argument name.</param>
    /// <param name="value">The argument value in clear text.</param>
    /// <returns>The pair.</returns>
    private static KeyValuePair<string, string> Pair(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    /// <summary>Builds a read: a GET with its arguments, if any, in the address.</summary>
    /// <param name="operation">The name of the call.</param>
    /// <param name="path">The path below the API root.</param>
    /// <param name="arguments">The query arguments.</param>
    /// <returns>The call.</returns>
    private static ProxmoxCall Get(string operation, string path, params KeyValuePair<string, string>[] arguments)
    {
        return new ProxmoxCall(HttpMethod.Get, operation, path, arguments);
    }

    /// <summary>Builds the exception for an answer that is a success but not what the plugin needs.</summary>
    /// <param name="operation">The name of the call.</param>
    /// <param name="status">The HTTP status of the answer.</param>
    /// <param name="problem">What was missing, in words that carry no platform text.</param>
    /// <returns>The exception.</returns>
    private static ProxmoxApiException Malformed(string operation, int status, string problem)
    {
        return new ProxmoxApiException(operation, status, problem);
    }

    /// <summary>Reads the task a call started out of its answer.</summary>
    /// <param name="node">The node the call was sent to, which is where the task runs.</param>
    /// <param name="reply">The answer, whose data is the task id.</param>
    /// <param name="operation">The name of the call.</param>
    /// <returns>The task.</returns>
    /// <exception cref="ProxmoxApiException">The answer holds no task id.</exception>
    private static ProxmoxTask TaskOf(string node, ProxmoxReplyWire reply, string operation)
    {
        return string.IsNullOrWhiteSpace(reply.Value)
            ? throw Malformed(operation, reply.Status, ProxmoxProblems.NoTaskId)
            : new ProxmoxTask(node, reply.Value);
    }

    /// <summary>Tells whether a resource entry is a QEMU machine or template, and not a container or storage.</summary>
    /// <param name="item">The entry.</param>
    /// <returns><see langword="true"/> for a QEMU entry.</returns>
    private static bool IsQemu(ProxmoxObjectWire item)
    {
        return string.Equals(item.Text(ProxmoxFields.Type), ProxmoxFields.TypeQemu, StringComparison.Ordinal);
    }

    /// <summary>Reads the resource entry of one machine or template.</summary>
    /// <param name="item">The entry.</param>
    /// <param name="status">The HTTP status of the answer the entry came in, for the failure message.</param>
    /// <returns>The machine.</returns>
    /// <exception cref="ProxmoxApiException">The entry holds no id or no node.</exception>
    private static ProxmoxVm ToMachine(ProxmoxObjectWire item, int status)
    {
        var vmid = item.Integer(ProxmoxFields.Vmid)
            ?? throw Malformed(ProxmoxOperations.ListMachines, status, ProxmoxProblems.EntryWithoutId);
        var node = item.Text(ProxmoxFields.Node)
            ?? throw Malformed(ProxmoxOperations.ListMachines, status, ProxmoxProblems.EntryWithoutNode);
        return new ProxmoxVm(
            vmid,
            node,
            item.Text(ProxmoxFields.Name),
            PowerOf(item.Text(ProxmoxFields.Status)),
            item.Flag(ProxmoxFields.Template),
            item.Text(ProxmoxFields.Tags),
            item.Integer(ProxmoxFields.MaxCpu),
            item.Long(ProxmoxFields.MaxMem),
            item.Long(ProxmoxFields.MaxDisk));
    }

    /// <summary>Reads a power state.</summary>
    /// <param name="status">The status word, or <see langword="null"/>.</param>
    /// <returns>Running or stopped for those words, otherwise <see cref="ProxmoxPower.Other"/>.</returns>
    private static ProxmoxPower PowerOf(string? status)
    {
        return status switch
        {
            ProxmoxFields.StatusRunning => ProxmoxPower.Running,
            ProxmoxFields.StatusStopped => ProxmoxPower.Stopped,
            _ => ProxmoxPower.Other,
        };
    }

    /// <summary>
    /// Tells whether a task's exit status is a success: <c>OK</c>, or a warning count after a success.
    /// </summary>
    /// <param name="exitStatus">The exit status text, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for <c>OK</c> and for a status that starts with <c>WARNINGS</c>.</returns>
    private static bool IsSuccess(string? exitStatus)
    {
        if (exitStatus is null)
        {
            return false;
        }

        return string.Equals(exitStatus, ProxmoxFields.ExitOk, StringComparison.Ordinal)
            || exitStatus.StartsWith(ProxmoxFields.ExitWarningsPrefix, StringComparison.Ordinal);
    }

    /// <summary>Sends one call and reads its answer.</summary>
    /// <param name="call">The call.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The data of the answer.</returns>
    /// <exception cref="ProxmoxAccessDeniedException">The platform answered 401 or 403.</exception>
    /// <exception cref="ProxmoxUnreachableException">The platform gave no answer.</exception>
    /// <exception cref="ProxmoxApiException">
    /// The platform answered another status that is not a success, or something that is not its JSON API.
    /// </exception>
    /// <exception cref="ProxmoxReplyTooLargeException">
    /// The answer is larger than <see cref="MaxReplyBytes"/>.
    /// </exception>
    private async Task<ProxmoxReplyWire> SendAsync(ProxmoxCall call, CancellationToken ct)
    {
        IReadOnlyList<KeyValuePair<string, string>> query = call.HasBody ? [] : call.Arguments;
        using var message = new HttpRequestMessage(call.Method, _endpoint.BuildUri(call.Path, query));
        _endpoint.Authorize(message);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));
        if (call.HasBody)
        {
            message.Content = new FormUrlEncodedContent(call.Arguments);
        }

        using var response = await TransmitAsync(message, call.Operation, ct);
        var status = (int)response.StatusCode;
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new ProxmoxAccessDeniedException();
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new ProxmoxApiException(call.Operation, status, ProxmoxProblems.UnexpectedStatus);
        }

        var body = await ReadBoundedAsync(response.Content, call.Operation, ct);
        return ProxmoxReplyReader.Read(call.Operation, status, body);
    }

    /// <summary>Sends a request on the host's client and waits for the head of the answer.</summary>
    /// <param name="message">The request.</param>
    /// <param name="operation">The name of the call, for the failure message.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The response, whose body has not been read.</returns>
    /// <exception cref="ProxmoxUnreachableException">The connection failed or timed out.</exception>
    private async Task<HttpResponseMessage> TransmitAsync(
        HttpRequestMessage message,
        string operation,
        CancellationToken ct)
    {
        try
        {
            return await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (Exception ex) when (IsNoAnswer(ex, ct))
        {
            // The transport's own text can name the host and the port: it is dropped, with no inner exception.
            throw new ProxmoxUnreachableException(operation);
        }
    }

    /// <summary>
    /// Tells whether a failure while sending a request or reading its answer means the cluster gave no answer: the
    /// connection failed, broke or timed out. A call the caller cancelled is not one.
    /// </summary>
    /// <param name="failure">The exception that was thrown.</param>
    /// <param name="ct">The cancellation token of the call.</param>
    /// <returns><see langword="true"/> when the exception is a lost connection and not a cancellation.</returns>
    private static bool IsNoAnswer(Exception failure, CancellationToken ct)
    {
        return failure is HttpRequestException or IOException
            || (failure is TaskCanceledException && !ct.IsCancellationRequested);
    }

    /// <summary>
    /// Reads an answer body up to <see cref="MaxReplyBytes"/>. The declared length is checked first, and the read
    /// itself counts the bytes, so an answer that declares no length is stopped at the same limit.
    /// </summary>
    /// <param name="content">The content of the response, whose headers have been read and whose body has not.</param>
    /// <param name="operation">The name of the call, for the failure message.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The body as text.</returns>
    /// <exception cref="ProxmoxReplyTooLargeException">The body is larger than <see cref="MaxReplyBytes"/>.</exception>
    /// <exception cref="ProxmoxUnreachableException">The connection failed while the body was read.</exception>
    private static async Task<string> ReadBoundedAsync(HttpContent content, string operation, CancellationToken ct)
    {
        if (content.Headers.ContentLength > MaxReplyBytes)
        {
            throw new ProxmoxReplyTooLargeException(MaxReplyBytes);
        }

        try
        {
            await using var stream = await content.ReadAsStreamAsync(ct);
            using var buffer = new MemoryStream();
            var chunk = new byte[ReadChunkBytes];
            while (true)
            {
                var read = await stream.ReadAsync(chunk, ct);
                if (read == 0)
                {
                    break;
                }

                if (buffer.Length + read > MaxReplyBytes)
                {
                    throw new ProxmoxReplyTooLargeException(MaxReplyBytes);
                }

                buffer.Write(chunk, 0, read);
            }

            return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        }
        catch (Exception ex) when (IsNoAnswer(ex, ct))
        {
            // The same rule as for a request that gets no head of an answer: the cut off body is dropped unread.
            throw new ProxmoxUnreachableException(operation);
        }
    }
}
