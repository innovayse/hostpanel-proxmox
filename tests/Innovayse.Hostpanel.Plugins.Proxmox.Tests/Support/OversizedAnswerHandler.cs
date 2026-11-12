using System.Net;

namespace Innovayse.Hostpanel.Plugins.Proxmox.Tests.Support;

/// <summary>
/// A handler that answers every request with a body of a chosen size, either declaring its length or not, for the tests
/// of the limit on what the plugin reads.
/// </summary>
internal sealed class OversizedAnswerHandler : HttpMessageHandler
{
    /// <summary>The number of bytes of the body.</summary>
    private readonly int _size;

    /// <summary>Whether the answer declares its length.</summary>
    private readonly bool _declareLength;

    /// <summary>Initializes the handler.</summary>
    /// <param name="size">The number of bytes of the body.</param>
    /// <param name="declareLength">Whether the answer carries a Content-Length.</param>
    public OversizedAnswerHandler(int size, bool declareLength)
    {
        _size = size;
        _declareLength = declareLength;
    }

    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var bytes = new byte[_size];
        Array.Fill(bytes, (byte)'a');
        HttpContent content = _declareLength ? new ByteArrayContent(bytes) : new UndeclaredLengthContent(bytes);
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }

    /// <summary>A body that cannot tell its length before it is read, as a chunked answer cannot.</summary>
    private sealed class UndeclaredLengthContent : HttpContent
    {
        /// <summary>The bytes to send.</summary>
        private readonly byte[] _bytes;

        /// <summary>Initializes the content.</summary>
        /// <param name="bytes">The bytes to send.</param>
        public UndeclaredLengthContent(byte[] bytes)
        {
            _bytes = bytes;
        }

        /// <inheritdoc/>
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            return stream.WriteAsync(_bytes, 0, _bytes.Length);
        }

        /// <inheritdoc/>
        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
