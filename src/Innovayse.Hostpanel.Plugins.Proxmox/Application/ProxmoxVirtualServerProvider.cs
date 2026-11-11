using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Hostpanel.Sdk.Plugins.VirtualServers;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain;
using Innovayse.Hostpanel.Plugins.Proxmox.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure;
using Innovayse.Hostpanel.Plugins.Proxmox.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Application;

/// <summary>
/// Proxmox VE as a Hostpanel virtual server plugin: <see cref="IVirtualServerPlugin"/> and the optional
/// <see cref="IVirtualServerListPlugin"/>. One instance serves every cluster: each call carries its server and the
/// plugin
/// keeps no state between calls. A server is a QEMU machine cloned from a template, its provisioning reference is the
/// machine's numeric id, and its plan comes from the plans the operator wrote in the plugin's settings.
/// </summary>
/// <remarks>
/// The plugin signs in with an API token: the server's user name holds the token id (<c>user@realm!tokenid</c>) and its
/// API token holds the secret. The platform answers 401 or 403 for a token it does not accept, which is a refusal;
/// every
/// other failure, a task that ends badly and a wait that runs out are exceptions, because the outcome is then unknown
/// and the
/// host retries. The platform's own sentences are never read, returned or logged.
/// </remarks>
public sealed class ProxmoxVirtualServerProvider : ProvisioningProviderBase, IVirtualServerListPlugin
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "proxmox";

    /// <summary>The host's transport, the only way the plugin reaches a cluster.</summary>
    private readonly IPanelTransport _transport;

    /// <summary>The clock and the timer of every wait, and the stamp of the usage figures.</summary>
    private readonly TimeProvider _time;

    /// <summary>How often to read and how long to wait for a task or a lock.</summary>
    private readonly ProxmoxTiming _timing;

    /// <summary>Initializes the provider; called by the plugin activator through its one public constructor.</summary>
    /// <param name="configuration">
    /// The configuration the host composed for this plugin; it holds the plans setting and no server data.
    /// </param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="transport">
    /// The host's transport, which creates the client every platform request is sent on.
    /// </param>
    public ProxmoxVirtualServerProvider(
        IConfiguration configuration,
        ILogger<ProxmoxVirtualServerProvider> logger,
        IPanelTransport transport)
        : this(configuration, logger, transport, TimeProvider.System, ProxmoxTiming.Default)
    {
    }

    /// <summary>
    /// Test seam: initializes the provider with a clock and a timing the test controls. Internal, so the activator
    /// never sees it.
    /// </summary>
    /// <param name="configuration">The configuration the host composed for this plugin.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="transport">The host's transport.</param>
    /// <param name="time">The clock and the timer of every wait.</param>
    /// <param name="timing">How often to read and how long to wait.</param>
    internal ProxmoxVirtualServerProvider(
        IConfiguration configuration,
        ILogger<ProxmoxVirtualServerProvider> logger,
        IPanelTransport transport,
        TimeProvider time,
        ProxmoxTiming timing)
        : base(PluginId, configuration, logger)
    {
        _transport = transport;
        _time = time;
        _timing = timing;
    }

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerInstance, PanelRefusalReason>> CreateServerAsync(
        VirtualServerCreateContext context,
        CancellationToken ct)
    {
        return RunAsync(
            context.Server,
            ValueResult<VirtualServerInstance, PanelRefusalReason>.Refused,
            session => session.Lifecycle.CreateAsync(context, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> StartServerAsync(PanelAccountContext context, CancellationToken ct)
    {
        return RunAsync(
            context.Server,
            PanelActionResult.Refused,
            session => session.Power.StartAsync(context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> StopServerAsync(PanelAccountContext context, CancellationToken ct)
    {
        return RunAsync(
            context.Server,
            PanelActionResult.Refused,
            session => session.Power.StopAsync(context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> RebootServerAsync(PanelAccountContext context, CancellationToken ct)
    {
        return RunAsync(
            context.Server,
            PanelActionResult.Refused,
            session => session.Power.RebootAsync(context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> SuspendServerAsync(PanelSuspendContext context, CancellationToken ct)
    {
        return RunAsync(
            context.Server,
            PanelActionResult.Refused,
            session => session.Power.SuspendAsync(context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> UnsuspendServerAsync(PanelAccountContext context, CancellationToken ct)
    {
        return RunAsync(
            context.Server,
            PanelActionResult.Refused,
            session => session.Power.UnsuspendAsync(context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> TerminateServerAsync(PanelTerminateContext context, CancellationToken ct)
    {
        return RunAsync(
            context.Server,
            PanelActionResult.Refused,
            session => session.Lifecycle.TerminateAsync(context, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerRootPassword, PanelRefusalReason>> RebuildServerAsync(
        VirtualServerRebuildContext context,
        CancellationToken ct)
    {
        return RunAsync(
            context.Server,
            ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Refused,
            session => session.Lifecycle.RebuildAsync(context, ct));
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> ChangePlanAsync(PanelChangePackageContext context, CancellationToken ct)
    {
        return RunAsync(
            context.Server,
            PanelActionResult.Refused,
            session => session.Lifecycle.ChangePlanAsync(context, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerRootPassword, PanelRefusalReason>> ResetRootPasswordAsync(
        PanelChangePasswordContext context,
        CancellationToken ct)
    {
        return RunAsync(
            context.Server,
            ValueResult<VirtualServerRootPassword, PanelRefusalReason>.Refused,
            session => session.Lifecycle.ResetRootPasswordAsync(context, ct));
    }

    /// <summary>
    /// Answers that a console is not offered. Proxmox VE hands out a console only to a signed in web session, and an
    /// API
    /// token cannot give the client an address that opens one, so the host stops offering the feature for this plugin.
    /// </summary>
    /// <param name="context">The platform and the server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Always <c>NotSupported</c>; no call is made to the platform.</returns>
    public Task<ValueResult<VirtualServerConsole, PanelRefusalReason>> CreateConsoleSessionAsync(
        PanelAccountContext context,
        CancellationToken ct)
    {
        return Task.FromResult(ValueResult<VirtualServerConsole, PanelRefusalReason>.NotSupported());
    }

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerUsage, PanelRefusalReason>> GetServerUsageAsync(
        PanelAccountContext context,
        CancellationToken ct)
    {
        return RunAsync(
            context.Server,
            ValueResult<VirtualServerUsage, PanelRefusalReason>.Refused,
            session => session.Reports.GetUsageAsync(context.Service, ct));
    }

    /// <inheritdoc/>
    public Task<ValueResult<IReadOnlyList<VirtualServerImage>, PanelRefusalReason>> ListImagesAsync(
        VirtualServerCatalogContext context,
        CancellationToken ct)
    {
        return RunAsync(
            context.Server,
            ValueResult<IReadOnlyList<VirtualServerImage>, PanelRefusalReason>.Refused,
            session => session.Reports.ListImagesAsync(ct));
    }

    /// <summary>
    /// Lists the plans the operator wrote in the plugin's settings. Proxmox VE has no plans of its own, so the answer
    /// does not
    /// depend on the platform and no call is made to it.
    /// </summary>
    /// <param name="context">The platform; not used, because the plans are the plugin's own setting.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Every plan once, in the order they were written; an empty list when none is written.</returns>
    /// <exception cref="FormatException">The plans setting is malformed.</exception>
    public Task<ValueResult<IReadOnlyList<VirtualServerPlan>, PanelRefusalReason>> ListPlansAsync(
        VirtualServerCatalogContext context,
        CancellationToken ct)
    {
        var plans = ProxmoxPlanCatalogue.Parse(PlansText())
            .Plans
            .Select(plan => new VirtualServerPlan(plan.Name, plan.Cores, plan.MemoryBytes, plan.DiskBytes))
            .ToList();
        return Task.FromResult(ValueResult<IReadOnlyList<VirtualServerPlan>, PanelRefusalReason>.Done(plans));
    }

    /// <inheritdoc/>
    public async Task<PanelConnectionTestResult> TestServerConnectionAsync(
        PanelTestConnectionContext context,
        CancellationToken ct)
    {
        var session = SessionFor(context.Server);
        if (session is null)
        {
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.NotConfigured);
        }

        return await session.Reports.TestAsync(context.Server.ServerId, ct);
    }

    /// <inheritdoc/>
    public Task<PanelAccountListResult> ListServersAsync(PanelListAccountsContext context, CancellationToken ct)
    {
        return RunAsync(
            context.Server,
            PanelAccountListResult.Refused,
            session => session.Reports.ListServersAsync(context.Cursor, ct));
    }

    /// <summary>
    /// Runs an operation on a cluster. A server that cannot be called (no token, an unusable address) and a token the
    /// platform does not accept both end as an access refusal: they are the clear, final answers, and nothing else is
    /// turned into one.
    /// </summary>
    /// <typeparam name="TResult">The result type of the operation.</typeparam>
    /// <param name="server">The server the host saved.</param>
    /// <param name="refused">Builds the operation's refusal from a reason.</param>
    /// <param name="act">The operation itself, given the session of the server.</param>
    /// <returns>The operation's answer, or the access refusal.</returns>
    private async Task<TResult> RunAsync<TResult>(
        PanelServerConnection server,
        Func<PanelRefusalReason, TResult> refused,
        Func<ProxmoxSession, Task<TResult>> act)
    {
        var session = SessionFor(server);
        if (session is null)
        {
            return refused(PanelRefusalReason.AccessDenied);
        }

        try
        {
            return await act(session);
        }
        catch (ProxmoxAccessDeniedException)
        {
            Logger.LogWarning("Proxmox VE did not accept the token of server {ServerId}.", server.ServerId);
            return refused(PanelRefusalReason.AccessDenied);
        }
    }

    /// <summary>Builds the session for a server.</summary>
    /// <param name="server">The server the host saved.</param>
    /// <returns>
    /// The session, or <see langword="null"/> when the saved server cannot be called (no token, no user, an unusable
    /// address).
    /// </returns>
    private ProxmoxSession? SessionFor(PanelServerConnection server)
    {
        var endpoint = ProxmoxEndpoint.TryCreate(server);
        if (endpoint is null)
        {
            return null;
        }

        var api = new ProxmoxApiClient(_transport.CreateClient(), endpoint);
        return new ProxmoxSession(api, PlansText(), _time, _timing, Logger);
    }

    /// <summary>Reads the plans setting.</summary>
    /// <returns>The saved text, or <see langword="null"/> when none is saved.</returns>
    private string? PlansText()
    {
        return GetConfig(ProxmoxConfigKeys.Plans);
    }
}
