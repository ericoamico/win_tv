using WinTv.Models;

namespace WinTv.Services;

public static class PlaylistLoader
{
    public static async Task<Playlist> LoadAsync(SourceSettings source, CancellationToken ct)
    {
        switch (source.Kind)
        {
            case SourceKind.Server:
                return await LoadServerAsync(source, ct).ConfigureAwait(false);
            case SourceKind.M3uUrl:
            {
                await using var stream = await Http.OpenAsync(source.M3uUrl.Trim(), source.UserAgent, ct).ConfigureAwait(false);
                return await M3uParser.ParseAsync(stream, ct).ConfigureAwait(false);
            }
            case SourceKind.M3uFile:
            {
                var path = source.M3uFilePath.Trim();
                if (!File.Exists(path))
                    throw new UserFacingException("O arquivo de lista não foi encontrado. Ele pode ter sido movido ou apagado.");
                await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
                return await M3uParser.ParseAsync(stream, ct).ConfigureAwait(false);
            }
            default:
                throw new UserFacingException("Nenhuma lista foi configurada.");
        }
    }

    /// <summary>
    /// Conecta ao servidor tentando, se preciso, a porta 8080 e o outro protocolo (http/https).
    /// Se a API do servidor não responder, tenta a lista M3U completa do mesmo servidor.
    /// </summary>
    /// <summary>Identificações de aplicativos IPTV comuns, tentadas quando o servidor recusa a padrão.</summary>
    private static readonly string[] FallbackUserAgents =
    {
        Http.DefaultUserAgent,
        "okhttp/4.12.0",
        "IPTVSmartersPlayer",
        "VLC/3.0.21 LibVLC/3.0.21",
    };

    private static async Task<Playlist> LoadServerAsync(SourceSettings source, CancellationToken ct)
    {
        var password = SettingsService.Unprotect(source.ProtectedPassword);
        var userAgents = string.IsNullOrWhiteSpace(source.UserAgent) ? FallbackUserAgents : new[] { source.UserAgent };
        Exception? firstError = null;
        var refused = false;

        foreach (var server in ServerCandidates(source.ServerUrl))
        {
            foreach (var ua in userAgents)
            {
                ct.ThrowIfCancellationRequested();
                var client = new XtreamClient(server, source.Username, password, ua);
                var resolvedUa = ua == Http.DefaultUserAgent ? null : ua;
                var tryOtherAgents = false;

                try
                {
                    Log.Info($"Conectando ao servidor {server} como \"{ua}\"");
                    var p = await client.LoadAsync(source.IncludeMovies, source.IncludeSeries, ct).ConfigureAwait(false);
                    Log.Info($"Servidor {server} respondeu com {p.Channels.Count} itens");
                    return new Playlist { Channels = p.Channels, EpgUrl = p.EpgUrl, ResolvedServer = client.Server, ResolvedUserAgent = resolvedUa };
                }
                catch (AccountException)
                {
                    throw;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Log.Error($"Falha ao conectar em {server}", ex);
                    if (ex is HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError })
                    {
                        await Log.DiagnoseHostAsync(server).ConfigureAwait(false);
                        throw NotFound(source, ex);
                    }
                    if (IsRefusal(ex))
                    {
                        refused = true;
                        tryOtherAgents = true;
                    }
                    else
                    {
                        firstError ??= ex;
                    }
                    // Nada respondeu neste endereço e porta: passa para a próxima variação.
                    if (IsUnreachable(ex))
                        break;
                }

                try
                {
                    await using var stream = await Http.OpenAsync(client.M3uUrl, ua, ct).ConfigureAwait(false);
                    var m3u = await M3uParser.ParseAsync(stream, ct).ConfigureAwait(false);
                    if (m3u.Channels.Count > 0)
                    {
                        return new Playlist
                        {
                            Channels = m3u.Channels,
                            EpgUrl = m3u.EpgUrl ?? client.EpgUrl,
                            ResolvedServer = client.Server,
                            ResolvedUserAgent = resolvedUa,
                        };
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Log.Error($"Falha ao baixar a lista M3U de {server}", ex);
                }

                if (!tryOtherAgents)
                    break;
            }
        }

        if (refused &&
            Uri.TryCreate(XtreamCredentials.NormalizeServer(source.ServerUrl), UriKind.Absolute, out var host))
        {
            throw new UserFacingException(
                $"O servidor {host.Host} respondeu, mas não oferece acesso por usuário e senha nesse endereço. " +
                "Peça ao seu provedor o endereço do servidor para aplicativos IPTV (Xtream ou IPTV Smarters) ou o link M3U completo.");
        }

        throw firstError ?? new UserFacingException("Não foi possível conectar ao servidor.");
    }

    private static UserFacingException NotFound(SourceSettings source, Exception ex)
    {
        var host = Uri.TryCreate(XtreamCredentials.NormalizeServer(source.ServerUrl), UriKind.Absolute, out var uri)
            ? uri.Host : source.ServerUrl;
        return new UserFacingException(
            $"O endereço {host} não foi encontrado na internet. Confira se ele foi digitado corretamente. " +
            "Se estiver certo, o endereço pode ter mudado ou estar fora do ar: peça ao seu provedor o endereço atualizado.", ex);
    }

    /// <summary>O servidor respondeu, mas recusou ou não reconheceu o pedido.</summary>
    private static bool IsRefusal(Exception ex) =>
        ex is HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized } ||
        (ex is UserFacingException && ex is not AccountException && ex.InnerException is System.Text.Json.JsonException);

    private static bool IsUnreachable(Exception ex) =>
        ex is TaskCanceledException or TimeoutException ||
        ex is HttpRequestException { StatusCode: null, HttpRequestError: HttpRequestError.ConnectionError or HttpRequestError.SecureConnectionError };

    /// <summary>O endereço digitado e variações comuns: porta 8080 e o outro protocolo.</summary>
    public static IReadOnlyList<string> ServerCandidates(string server)
    {
        var normalized = XtreamCredentials.NormalizeServer(server);
        var list = new List<string> { normalized };
        if (Uri.TryCreate(normalized, UriKind.Absolute, out var uri))
        {
            var path = uri.AbsolutePath.TrimEnd('/');
            if (uri.IsDefaultPort)
                list.Add($"{uri.Scheme}://{uri.Host}:8080{path}");
            var other = uri.Scheme == Uri.UriSchemeHttp ? Uri.UriSchemeHttps : Uri.UriSchemeHttp;
            list.Add(uri.IsDefaultPort ? $"{other}://{uri.Host}{path}" : $"{other}://{uri.Host}:{uri.Port}{path}");
        }
        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static XtreamClient CreateXtreamClient(SourceSettings source) =>
        new(source.ServerUrl, source.Username, SettingsService.Unprotect(source.ProtectedPassword), source.UserAgent);

    /// <summary>Define de onde carregar o guia: o endereço escolhido pelo usuário ou o informado pela lista.</summary>
    public static string? ResolveEpgUrl(SourceSettings source, Playlist? playlist)
    {
        if (!string.IsNullOrWhiteSpace(source.EpgUrl))
            return source.EpgUrl.Trim();
        return string.IsNullOrWhiteSpace(playlist?.EpgUrl) ? null : playlist!.EpgUrl;
    }
}
