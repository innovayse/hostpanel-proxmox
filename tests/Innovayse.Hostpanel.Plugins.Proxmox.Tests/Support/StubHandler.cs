using System.Net;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>
/// A handler that answers every request with one fixed JSON body, for tests of the client that need an exact answer.
/// </summary>
internal sealed class StubHandler : HttpMessageHandler
{
    /// <summary>The body every request is answered with.</summary>
    private readonly string _body;

    /// <summary>Initializes the handler.</summary>
    /// <param name="body">The body every request is answered with.</param>
    public StubHandler(string body)
    {
        _body = body;
    }

    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(_body, Encoding.UTF8, "application/json"),
        };
        return Task.FromResult(response);
    }
}
