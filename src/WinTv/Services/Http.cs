using System.Net;
using System.Net.Http;

namespace WinTv.Services;

public static class Http
{
    /// <summary>
    /// Identificação própria no formato "Aplicativo/versão". Muitos painéis IPTV bloqueiam identificações
    /// genéricas (navegadores, okhttp, VLC) e aceitam a de aplicativos próprios.
    /// </summary>
    public static readonly string DefaultUserAgent =
        "WinTv/" + (typeof(Http).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");

    private const int MaxRedirects = 10;

    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectTimeout = TimeSpan.FromSeconds(12),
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

        // Segue os redirecionamentos manualmente, inclusive de https para http,
        // como fazem os aplicativos IPTV (o .NET recusa essa troca sozinho).
        for (var hop = 0; ; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.TryAddWithoutValidation("User-Agent",
                string.IsNullOrWhiteSpace(userAgent) ? DefaultUserAgent : userAgent);
            request.Headers.TryAddWithoutValidation("Accept", "*/*");

            HttpResponseMessage response;
            try
            {
                response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                    .ConfigureAwait(false);
            }
            catch (HttpRequestException ex) when (hop > 0 && ex.HttpRequestError == HttpRequestError.NameResolutionError)
            {
                Log.Error($"O endereço de redirecionamento {uri.Host} não foi encontrado", ex);
                throw new UserFacingException(
                    $"O servidor encaminhou a conexão para {uri.Host}, mas esse endereço não foi encontrado na internet. " +
                    "Provavelmente o endereço do seu provedor mudou: peça a ele o endereço atualizado do servidor.", ex);
            }

            var code = (int)response.StatusCode;
            if (code is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                response.Dispose();
                if (hop >= MaxRedirects)
                    throw new UserFacingException("O servidor redirecionou vezes demais. Tente novamente mais tarde.");
                var next = location.IsAbsoluteUri ? location : new Uri(uri, location);
                if (next.Scheme != Uri.UriSchemeHttp && next.Scheme != Uri.UriSchemeHttps)
                    throw new UserFacingException("O servidor redirecionou para um endereço não suportado.");
                Log.Info($"Redirecionado ({code}) de {uri.GetLeftPart(UriPartial.Path)} para {next}");
                uri = next;
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                Log.Info($"Resposta {code} de {uri.GetLeftPart(UriPartial.Path)}{await DescribeAsync(response, ct).ConfigureAwait(false)}");
                response.Dispose();
                throw new HttpRequestException($"Resposta {code}", null, response.StatusCode);
            }
            return response;
        }
    }

    /// <summary>Cabeçalhos úteis e o começo do conteúdo de uma resposta de erro, para o registro.</summary>
    private static async Task<string> DescribeAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var name in new[] { "Server", "CF-RAY", "CF-Cache-Status", "X-Powered-By", "Content-Type", "Content-Length" })
        {
            if (response.Headers.TryGetValues(name, out var v) || response.Content.Headers.TryGetValues(name, out v))
                sb.Append($"\n    {name}: {string.Join(", ", v)}");
        }
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(5));
            await using var stream = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
            var buffer = new byte[600];
            var read = 0;
            int n;
            while (read < buffer.Length && (n = await stream.ReadAsync(buffer.AsMemory(read), cts.Token).ConfigureAwait(false)) > 0)
                read += n;
            var text = System.Text.Encoding.UTF8.GetString(buffer, 0, read);
            text = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
            if (text.Length > 0)
                sb.Append($"\n    Conteúdo: {text}");
        }
        catch
        {
            // O conteúdo é só informativo.
        }
        return sb.ToString();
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
