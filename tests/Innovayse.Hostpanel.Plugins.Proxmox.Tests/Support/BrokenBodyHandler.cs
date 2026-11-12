using System.Net;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>
/// A handler that answers every request with a success head and a body that fails when it is read, for the tests of a
/// connection that breaks after the head of the answer arrived.
/// </summary>
internal sealed class BrokenBodyHandler : HttpMessageHandler
{
    /// <summary>The exception the body throws when it is read.</summary>
    private readonly Exception _failure;

    /// <summary>Initializes the handler.</summary>
    /// <param name="failure">The exception the body throws when it is read.</param>
    public BrokenBodyHandler(Exception failure)
    {
        _failure = failure;
    }

    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new BrokenContent(_failure) });
    }

    /// <summary>A body whose bytes never arrive: reading it throws the given exception.</summary>
    private sealed class BrokenContent : HttpContent
    {
        /// <summary>The exception the body throws when it is read.</summary>
        private readonly Exception _failure;

        /// <summary>Initializes the content.</summary>
        /// <param name="failure">The exception the body throws when it is read.</param>
        public BrokenContent(Exception failure)
        {
            _failure = failure;
        }

        /// <inheritdoc/>
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            return Task.FromException(_failure);
        }

        /// <inheritdoc/>
        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
