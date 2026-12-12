using System.Text;
using WinTv.Models;

namespace WinTv.Services;

public static class M3uParser
{
    public const string Uncategorized = "Sem categoria";

    public static async Task<Playlist> ParseAsync(Stream stream, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 1 << 16);
        var channels = new List<Channel>();
        string? epgUrl = null;

        Dictionary<string, string>? attrs = null;
        string? title = null;
        string? extGroup = null;
        var sawHeader = false;

        string? line;
        while ((line = await reader.ReadLineAsync(ct).ConfigureAwait(false)) is not null)
        {
            line = line.Trim();
            if (line.Length == 0)
                continue;

            if (line.StartsWith("#EXTM3U", StringComparison.OrdinalIgnoreCase))
            {
                sawHeader = true;
                var header = ParseAttributes(line, out _);
                epgUrl ??= FirstUrl(Get(header, "url-tvg") ?? Get(header, "x-tvg-url") ?? Get(header, "tvg-url"));
                continue;
            }

            if (line.StartsWith("#EXTINF", StringComparison.OrdinalIgnoreCase))
            {
                sawHeader = true;
                attrs = ParseAttributes(line, out title);
                extGroup = null;
                continue;
            }

            if (line.StartsWith("#EXTGRP:", StringComparison.OrdinalIgnoreCase))
            {
                extGroup = line[8..].Trim();
                continue;
            }

            if (line[0] == '#')
                continue;

            // Linha de endereço.
            if (!LooksLikeUrl(line))
                continue;

            var url = line;
            var name = !string.IsNullOrWhiteSpace(title) ? title!.Trim()
                : Get(attrs, "tvg-name") ?? GuessNameFromUrl(url);
            var group = Get(attrs, "group-title") ?? extGroup;

            channels.Add(new Channel
            {
                Name = name,
                StreamUrl = url,
                LogoUrl = Get(attrs, "tvg-logo"),
                EpgId = Get(attrs, "tvg-id"),
                TvgName = Get(attrs, "tvg-name"),
                CategoryPath = SplitCategory(group),
                Kind = GuessKind(url),
            });

            attrs = null;
            title = null;
            extGroup = null;
        }

        if (channels.Count == 0 && !sawHeader)
            throw new UserFacingException("O conteúdo recebido não é uma lista M3U válida.");

        return new Playlist { Channels = channels, EpgUrl = epgUrl };
    }

    /// <summary>Divide nomes como "Esportes | Futebol" em níveis da árvore.</summary>
    public static IReadOnlyList<string> SplitCategory(string? group)
    {
        if (string.IsNullOrWhiteSpace(group))
            return new[] { Uncategorized };

        var parts = group.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 0 ? new[] { Uncategorized } : parts;
    }

    private static bool LooksLikeUrl(string line) =>
        line.Contains("://") || Path.IsPathRooted(line);

    private static ContentKind GuessKind(string url)
    {
        if (url.Contains("/movie/", StringComparison.OrdinalIgnoreCase))
            return ContentKind.Movie;
        if (url.Contains("/series/", StringComparison.OrdinalIgnoreCase))
            return ContentKind.Episode;
        return ContentKind.Live;
    }

    private static string GuessNameFromUrl(string url)
    {
        try
        {
            var path = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.AbsolutePath : url;
            var last = path.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            return string.IsNullOrEmpty(last) ? "Canal sem nome" : Uri.UnescapeDataString(last);
        }
        catch
        {
            return "Canal sem nome";
        }
    }

    private static string? FirstUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        return value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
    }

    private static string? Get(Dictionary<string, string>? attrs, string key) =>
        attrs is not null && attrs.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

    /// <summary>
    /// Lê atributos chave="valor" de uma linha #EXTINF/#EXTM3U e devolve o título (texto após a vírgula final).
    /// </summary>
    internal static Dictionary<string, string> ParseAttributes(string line, out string? title)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        title = null;

        // Pula a diretiva (#EXTINF: ou #EXTM3U) sem confundir com o ":" de endereços dentro dos atributos.
        var i = 0;
        while (i < line.Length && line[i] != ':' && !char.IsWhiteSpace(line[i]))
            i++;
        if (i < line.Length && line[i] == ':')
            i++;

        // Pula a duração (ex.: -1 ou 0).
        while (i < line.Length && (char.IsDigit(line[i]) || line[i] == '-' || line[i] == '.'))
            i++;

        while (i < line.Length)
        {
            var c = line[i];
            if (c == ',')
            {
                title = line[(i + 1)..].Trim();
                break;
            }
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            var keyStart = i;
            while (i < line.Length && line[i] != '=' && line[i] != ',' && !char.IsWhiteSpace(line[i]))
                i++;
            var key = line[keyStart..i];

            if (i < line.Length && line[i] == '=')
            {
                i++;
                string value;
                if (i < line.Length && (line[i] == '"' || line[i] == '\''))
                {
                    var quote = line[i++];
                    var valueStart = i;
                    var end = line.IndexOf(quote, i);
                    if (end < 0)
                        end = line.Length;
                    value = line[valueStart..end];
                    i = Math.Min(end + 1, line.Length);
                }
                else
                {
                    var valueStart = i;
                    while (i < line.Length && !char.IsWhiteSpace(line[i]) && line[i] != ',')
                        i++;
                    value = line[valueStart..i];
                }
                if (key.Length > 0)
                    result[key] = value;
            }
        }

        return result;
    }
}
