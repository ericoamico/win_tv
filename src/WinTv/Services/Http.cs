using System.Net;
using System.Net.Http;

namespace WinTv.Services;

public static class Http
{
    /// <summary>Identificação aceita pela maioria dos servidores IPTV (a mesma usada pelo VLC).</summary>
    public const string DefaultUserAgent = "VLC/3.0.21 LibVLC/3.0.21";

    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 10,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectTimeout = TimeSpan.FromSeconds(20),
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(5) };
    }

    public static async Task<HttpResponseMessage> GetAsync(string url, string? userAgent, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new UserFacingException("O endereço informado não é válido. Ele deve começar com http:// ou https://.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation("User-Agent",
            string.IsNullOrWhiteSpace(userAgent) ? DefaultUserAgent : userAgent);
        request.Headers.TryAddWithoutValidation("Accept", "*/*");

        var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return response;
    }

    /// <summary>Abre um endereço http(s) ou um arquivo local como fluxo de leitura.</summary>
    public static async Task<Stream> OpenAsync(string location, string? userAgent, CancellationToken ct)
    {
        if (IsLocalFile(location))
        {
            var path = location.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
                ? new Uri(location).LocalPath
                : location;
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        }

        var response = await GetAsync(location, userAgent, ct).ConfigureAwait(false);
        var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        return new ResponseStream(stream, response);
    }

    public static bool IsLocalFile(string location) =>
        location.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ||
        (Path.IsPathFullyQualified(location) && !location.Contains("://"));

    /// <summary>Mantém a resposta HTTP viva enquanto o fluxo estiver em uso.</summary>
    private sealed class ResponseStream : Stream
    {
        private readonly Stream _inner;
        private readonly HttpResponseMessage _response;

        public ResponseStream(Stream inner, HttpResponseMessage response)
        {
            _inner = inner;
            _response = response;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override int Read(Span<byte> buffer) => _inner.Read(buffer);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
            _inner.ReadAsync(buffer, offset, count, ct);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) =>
            _inner.ReadAsync(buffer, ct);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
                _response.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
