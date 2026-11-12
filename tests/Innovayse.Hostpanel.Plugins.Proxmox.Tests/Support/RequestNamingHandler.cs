namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>
/// Wraps a handler of the tests and names the request in every response that does not, as a real handler does. The
/// plugin checks the request of a response to learn that the answer came from the cluster it asked.
/// </summary>
internal sealed class RequestNamingHandler : DelegatingHandler
{
    /// <summary>Initializes the handler.</summary>
    /// <param name="inner">The handler that answers the requests.</param>
    public RequestNamingHandler(HttpMessageHandler inner)
        : base(inner)
    {
    }

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        response.RequestMessage ??= request;
        return response;
    }
}
