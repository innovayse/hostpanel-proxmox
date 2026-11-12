using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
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
/// plugin keeps no state between calls. A server is a QEMU machine cloned from a template, its provisioning reference
/// is the machine's numeric id, and its plan comes from the plans the operator wrote in the plugin's settings.
/// </summary>
/// <remarks>
/// The plugin signs in with an API token: the server's user name holds the token id (<c>user@realm!tokenid</c>) and its
/// API token holds the secret. The platform answers 401 or 403 for a token it does not accept, which is a refusal as
/// long as the call has not changed anything yet, and an exception after that, because part of the work is done. Every
/// other failure, a task that ends badly and a wait that runs out are exceptions too, because the outcome is then
/// unknown and the host retries. The platform's own sentences are never read, returned or logged.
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

    /// <summary>
    /// Sends the requests and reads the bodies. Its deadlines are real time, never the clock of the waits above, which
    /// a test steps.
    /// </summary>
    private readonly PluginHttp _pluginHttp = new(TimeProvider.System);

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

    /// <inheritdoc/>
    public Task<ValueResult<VirtualServerConsole, PanelRefusalReason>> CreateConsoleSessionAsync(
        PanelAccountContext context,
        CancellationToken ct)
    {
        // Proxmox VE hands out a console only to a signed in web session, and an API token cannot give the client an
        // address that opens one, so the feature is not offered and the platform is not called.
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

    /// <inheritdoc/>
    public Task<ValueResult<IReadOnlyList<VirtualServerPlan>, PanelRefusalReason>> ListPlansAsync(
        VirtualServerCatalogContext context,
        CancellationToken ct)
    {
        // The plans are the operator's own setting, so the platform is not called; a malformed setting throws.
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
    /// Runs an operation on a cluster. A server that cannot be called (no token, a token id that is not one, an address
    /// that is not HTTPS or not usable) ends as an access refusal, because an operation has no reason for a server that
    /// is not set up; the connection test, which has one, says it is not configured. A token the platform does not
    /// accept is an access refusal too, but only while the operation has changed nothing: after its first change the
    /// rejection leaves the work half done, so it ends as an exception and the host retries. Nothing else is turned
    /// into a refusal.
    /// </summary>
    /// <typeparam name="TResult">The result type of the operation.</typeparam>
    /// <param name="server">The server the host saved.</param>
    /// <param name="refused">Builds the operation's refusal from a reason.</param>
    /// <param name="act">The operation itself, given the session of the server.</param>
    /// <returns>The operation's answer, or the access refusal.</returns>
    /// <exception cref="ProxmoxAccessDeniedException">
    /// The platform rejected the token after the operation had changed something.
    /// </exception>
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
        catch (ProxmoxAccessDeniedException) when (!session.HasChanged)
        {
            Logger.LogWarning(ProxmoxLogMessages.TokenNotAccepted, server.ServerId);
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

        // The client is created for the server, so the operator's setting for a self signed certificate applies.
        var api = new ProxmoxApiClient(_transport.CreateClient(server), endpoint, _pluginHttp);
        return new ProxmoxSession(api, PlansText(), _time, _timing, Logger);
    }

    /// <summary>Reads the plans setting.</summary>
    /// <returns>The saved text, or <see langword="null"/> when none is saved.</returns>
    private string? PlansText()
    {
        return GetConfig(ProxmoxConfigKeys.Plans);
    }
}
