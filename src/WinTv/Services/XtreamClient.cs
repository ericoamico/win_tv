using System.Globalization;
using System.Text.Json;
using WinTv.Models;

namespace WinTv.Services;

/// <summary>Cliente para servidores compatíveis com a API Xtream Codes (player_api.php).</summary>
public sealed class XtreamClient
{
    private readonly string _server;
    private readonly string _user;
    private readonly string _pass;
    private readonly string? _userAgent;

    public XtreamClient(string server, string user, string pass, string? userAgent)
    {
        _server = XtreamCredentials.NormalizeServer(server);
        _user = XtreamCredentials.Clean(user);
        _pass = XtreamCredentials.Clean(pass);
        _userAgent = userAgent;
    }

    public string Server => _server;

    /// <summary>Lista M3U completa do servidor, usada quando a API não está disponível.</summary>
    public string M3uUrl => $"{_server}/get.php?username={Esc(_user)}&password={Esc(_pass)}&type=m3u_plus&output=ts";

    public string EpgUrl => $"{_server}/xmltv.php?username={Esc(_user)}&password={Esc(_pass)}";

    public async Task<Playlist> LoadAsync(bool includeMovies, bool includeSeries, CancellationToken ct)
    {
        await AuthenticateAsync(ct).ConfigureAwait(false);

        var liveCats = GetCategoriesAsync("get_live_categories", ct);
        var liveStreams = GetArrayAsync("get_live_streams", ct);
        Task<Dictionary<string, string>>? vodCats = null, seriesCats = null;
        Task<JsonDocument?>? vodStreams = null, series = null;

        if (includeMovies)
        {
            vodCats = GetCategoriesAsync("get_vod_categories", ct);
            vodStreams = GetArrayAsync("get_vod_streams", ct);
        }
        if (includeSeries)
        {
            seriesCats = GetCategoriesAsync("get_series_categories", ct);
            series = GetArrayAsync("get_series", ct);
        }

        var channels = new List<Channel>();

        using (var live = await liveStreams.ConfigureAwait(false))
        {
            var cats = await liveCats.ConfigureAwait(false);
            if (live is not null)
            {
                foreach (var item in live.RootElement.EnumerateArray())
                {
                    var id = Str(item, "stream_id");
                    if (string.IsNullOrEmpty(id))
                        continue;
                    channels.Add(new Channel
                    {
                        Name = Str(item, "name") ?? "Canal sem nome",
                        StreamUrl = $"{_server}/live/{EscPath(_user)}/{EscPath(_pass)}/{id}.ts",
                        LogoUrl = Str(item, "stream_icon"),
                        EpgId = Str(item, "epg_channel_id"),
                        CategoryPath = CategoryFor(cats, Str(item, "category_id")),
                        Kind = ContentKind.Live,
                    });
                }
            }
        }

        if (vodStreams is not null && vodCats is not null)
        {
            using var vod = await SafeOptional(vodStreams).ConfigureAwait(false);
            var cats = await SafeOptional(vodCats).ConfigureAwait(false) ?? new();
            if (vod is not null)
            {
                foreach (var item in vod.RootElement.EnumerateArray())
                {
                    var id = Str(item, "stream_id");
                    if (string.IsNullOrEmpty(id))
                        continue;
                    var ext = Str(item, "container_extension") ?? "mp4";
                    channels.Add(new Channel
                    {
                        Name = Str(item, "name") ?? "Filme sem nome",
                        StreamUrl = $"{_server}/movie/{EscPath(_user)}/{EscPath(_pass)}/{id}.{ext}",
                        LogoUrl = Str(item, "stream_icon"),
                        CategoryPath = CategoryFor(cats, Str(item, "category_id")),
                        Kind = ContentKind.Movie,
                    });
                }
            }
        }

        if (series is not null && seriesCats is not null)
        {
            using var ser = await SafeOptional(series).ConfigureAwait(false);
            var cats = await SafeOptional(seriesCats).ConfigureAwait(false) ?? new();
            if (ser is not null)
            {
                foreach (var item in ser.RootElement.EnumerateArray())
                {
                    var id = Str(item, "series_id");
                    if (string.IsNullOrEmpty(id))
                        continue;
                    channels.Add(new Channel
                    {
                        Name = Str(item, "name") ?? "Série sem nome",
                        LogoUrl = Str(item, "cover"),
                        CategoryPath = CategoryFor(cats, Str(item, "category_id")),
                        Kind = ContentKind.Series,
                        SeriesId = id,
                    });
                }
            }
        }

        return new Playlist { Channels = channels, EpgUrl = EpgUrl };
    }

    /// <summary>Carrega os episódios de uma série.</summary>
    public async Task<IReadOnlyList<Channel>> LoadEpisodesAsync(Channel series, CancellationToken ct)
    {
        using var doc = await GetJsonAsync($"action=get_series_info&series_id={Esc(series.SeriesId ?? "")}", ct)
            .ConfigureAwait(false);
        var result = new List<Channel>();
        if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Object ||
            !doc.RootElement.TryGetProperty("episodes", out var episodes))
            return result;

        IEnumerable<(string season, JsonElement list)> seasons = episodes.ValueKind switch
        {
            JsonValueKind.Object => episodes.EnumerateObject().Select(p => (p.Name, p.Value)),
            JsonValueKind.Array => episodes.EnumerateArray().Select((v, i) => ((i + 1).ToString(CultureInfo.InvariantCulture), v)),
            _ => Enumerable.Empty<(string, JsonElement)>(),
        };

        foreach (var (seasonKey, list) in seasons.OrderBy(s => int.TryParse(s.season, out var n) ? n : int.MaxValue))
        {
            if (list.ValueKind != JsonValueKind.Array)
                continue;
            foreach (var ep in list.EnumerateArray())
            {
                var id = Str(ep, "id");
                if (string.IsNullOrEmpty(id))
                    continue;
                var ext = Str(ep, "container_extension") ?? "mp4";
                var season = Str(ep, "season") ?? seasonKey;
                var number = Str(ep, "episode_num");
                var title = Str(ep, "title");
                var label = number is null
                    ? $"Temporada {season}"
                    : $"Temporada {season}, episódio {number}";
                if (!string.IsNullOrWhiteSpace(title))
                    label += " – " + title;

                result.Add(new Channel
                {
                    Name = label,
                    StreamUrl = $"{_server}/series/{EscPath(_user)}/{EscPath(_pass)}/{id}.{ext}",
                    LogoUrl = series.LogoUrl,
                    CategoryPath = series.CategoryPath,
                    Kind = ContentKind.Episode,
                });
            }
        }
        return result;
    }

    private async Task AuthenticateAsync(CancellationToken ct)
    {
        JsonDocument? doc;
        try
        {
            doc = await GetJsonAsync(null, ct).ConfigureAwait(false);
        }
        catch (JsonException ex)
        {
            throw new UserFacingException(
                "O servidor não respondeu como um servidor IPTV compatível. Confira o endereço informado.", ex);
        }

        using (doc)
        {
            if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("user_info", out var info) ||
                info.ValueKind != JsonValueKind.Object)
            {
                throw new AccountException("Usuário ou senha incorretos.");
            }

            var auth = Str(info, "auth");
            if (auth is "0" or "false")
                throw new AccountException("Usuário ou senha incorretos.");

            var status = Str(info, "status");
            if (status is not null && !status.Equals("Active", StringComparison.OrdinalIgnoreCase))
            {
                var msg = status.ToLowerInvariant() switch
                {
                    "expired" => "A assinatura expirou. Entre em contato com o seu provedor.",
                    "banned" => "Esta conta foi bloqueada pelo provedor.",
                    "disabled" => "Esta conta está desativada. Entre em contato com o seu provedor.",
                    _ => "A conta não está ativa. Entre em contato com o seu provedor.",
                };
                throw new AccountException(msg);
            }
        }
    }

    private async Task<Dictionary<string, string>> GetCategoriesAsync(string action, CancellationToken ct)
    {
        using var doc = await GetArrayAsync(action, ct).ConfigureAwait(false);
        var result = new Dictionary<string, string>();
        if (doc is null)
            return result;
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var id = Str(item, "category_id");
            var name = Str(item, "category_name");
            if (id is not null && name is not null)
                result[id] = name;
        }
        return result;
    }

    private async Task<JsonDocument?> GetArrayAsync(string action, CancellationToken ct)
    {
        var doc = await GetJsonAsync("action=" + action, ct).ConfigureAwait(false);
        if (doc is not null && doc.RootElement.ValueKind == JsonValueKind.Array)
            return doc;
        doc?.Dispose();
        return null;
    }

    private async Task<JsonDocument?> GetJsonAsync(string? query, CancellationToken ct)
    {
        var url = $"{_server}/player_api.php?username={Esc(_user)}&password={Esc(_pass)}";
        if (!string.IsNullOrEmpty(query))
            url += "&" + query;

        await using var stream = await Http.OpenAsync(url, _userAgent, ct).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct).ConfigureAwait(false);
        if (buffer.Length == 0)
            return null;
        buffer.Position = 0;
        return await JsonDocument.ParseAsync(buffer, new JsonDocumentOptions { AllowTrailingCommas = true }, ct)
            .ConfigureAwait(false);
    }

    /// <summary>Filmes e séries são opcionais: se o servidor falhar nessas partes, segue só com o restante.</summary>
    private static async Task<T?> SafeOptional<T>(Task<T> task)
    {
        try
        {
            return await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return default;
        }
    }

    private static IReadOnlyList<string> CategoryFor(Dictionary<string, string> cats, string? id) =>
        M3uParser.SplitCategory(id is not null && cats.TryGetValue(id, out var name) ? name : null);

    private static string? Str(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out var v))
            return null;
        var s = v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            JsonValueKind.True => "1",
            JsonValueKind.False => "0",
            _ => null,
        };
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    private static string Esc(string s) => Uri.EscapeDataString(s);
    private static string EscPath(string s) => Uri.EscapeDataString(s);
}
