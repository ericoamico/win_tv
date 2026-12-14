using System.IO;
using System.Text.RegularExpressions;
using System.Web;

namespace WinTv.Services;

public sealed record XtreamCredentials(string Server, string Username, string Password)
{
    /// <summary>
    /// Tenta extrair servidor, usuário e senha de um link fornecido pelo provedor, como
    /// http://servidor:8080/get.php?username=USUARIO&amp;password=SENHA&amp;type=m3u_plus
    /// ou http://servidor:8080/live/USUARIO/SENHA/123.ts
    /// </summary>
    public static bool TryParse(string? link, out XtreamCredentials? credentials)
    {
        credentials = null;
        if (string.IsNullOrWhiteSpace(link))
            return false;

        link = link.Trim();
        if (!link.Contains("://"))
            link = "http://" + link;

        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return false;

        var query = HttpUtility.ParseQueryString(uri.Query);
        var user = query["username"];
        var pass = query["password"];
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

        string basePath;
        if (!string.IsNullOrEmpty(user) && pass is not null)
        {
            // Remove o nome do script (get.php, player_api.php, xmltv.php...).
            var dirSegments = segments.Length > 0 && segments[^1].Contains('.') ? segments[..^1] : segments;
            basePath = dirSegments.Length > 0 ? "/" + string.Join('/', dirSegments) : string.Empty;
        }
        else
        {
            // Formatos /live/usuario/senha/id.ext, /movie/..., /series/... ou /usuario/senha/id
            var markers = new[] { "live", "movie", "series", "timeshift" };
            var idx = Array.FindIndex(segments, s => markers.Contains(s, StringComparer.OrdinalIgnoreCase));
            if (idx >= 0 && segments.Length >= idx + 3)
            {
                user = Uri.UnescapeDataString(segments[idx + 1]);
                pass = Uri.UnescapeDataString(segments[idx + 2]);
                basePath = idx > 0 ? "/" + string.Join('/', segments[..idx]) : string.Empty;
            }
            else if (segments.Length == 3 && !segments[0].Contains('.') && !segments[1].Contains('.') &&
                     Path.GetFileNameWithoutExtension(segments[2]).All(char.IsDigit) &&
                     Path.GetFileNameWithoutExtension(segments[2]).Length > 0)
            {
                user = Uri.UnescapeDataString(segments[0]);
                pass = Uri.UnescapeDataString(segments[1]);
                basePath = string.Empty;
            }
            else
            {
                return false;
            }
        }

        if (string.IsNullOrEmpty(user))
            return false;

        var server = uri.GetLeftPart(UriPartial.Authority) + basePath;
        credentials = new XtreamCredentials(server, user, pass ?? string.Empty);
        return true;
    }

    /// <summary>
    /// Lê a mensagem enviada pelo provedor, com linhas como "Usuário: ...", "Senha: ..." e "URL: ...",
    /// ou um link completo. Também aceita só o endereço do servidor (usuário e senha ficam vazios).
    /// </summary>
    public static bool TryParseText(string? text, out XtreamCredentials? credentials, out bool serverOnly)
    {
        credentials = null;
        serverOnly = false;
        text = Clean(text);
        if (string.IsNullOrWhiteSpace(text))
            return false;

        // Link completo com usuário e senha em qualquer parte do texto.
        foreach (Match m in UrlRegex.Matches(text))
        {
            if (TryParse(m.Value, out credentials))
                return true;
        }
        if (!text.Contains('\n') && TryParse(text, out credentials))
            return true;

        string? server = null, user = null, pass = null;
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();
            var lm = LabelRegex.Match(line);
            if (!lm.Success)
                continue;
            var label = RemoveAccents(lm.Groups["label"].Value).ToLowerInvariant();
            var value = lm.Groups["value"].Value.Trim().Trim('"', '\'', '`', '*');
            if (value.Length == 0)
                continue;

            if (label is "usuario" or "user" or "username" or "login" or "utilizador")
                user ??= value;
            else if (label is "senha" or "password" or "pass" or "pwd" or "palavra-passe")
                pass ??= value;
            else if (label is "url" or "servidor" or "server" or "dns" or "host" or "portal" or "endereco" or "link")
                server ??= value;
        }

        server ??= UrlRegex.Match(text) is { Success: true } um ? um.Value : null;
        if (server is null && !text.Trim().Any(char.IsWhiteSpace))
            server = text.Trim();
        if (server is null)
            return false;

        if (Uri.TryCreate(server.Contains("://") ? server : "http://" + server, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.Host.Contains('.'))
        {
            // Mantém só o endereço do servidor, sem o nome de script ou parâmetros.
            var path = uri.AbsolutePath.TrimEnd('/');
            if (path.EndsWith(".php", StringComparison.OrdinalIgnoreCase))
                path = path[..path.LastIndexOf('/')];
            var normalized = uri.GetLeftPart(UriPartial.Authority) + path;
            credentials = new XtreamCredentials(normalized, user ?? string.Empty, pass ?? string.Empty);
            serverOnly = user is null;
            return true;
        }
        return false;
    }

    private static readonly Regex UrlRegex = new(@"https?://[^\s""'<>]+", RegexOptions.IgnoreCase);

    private static readonly Regex LabelRegex = new(
        @"(?<label>usu[aá]rio|username|user|login|utilizador|senha|password|pass|pwd|palavra-passe|url|servidor|server|dns|host|portal|endere[cç]o|link)\s*[:=]\s*(?<value>.+)$",
        RegexOptions.IgnoreCase);

    private static string RemoveAccents(string s) =>
        new(s.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .ToArray());

    /// <summary>
    /// Remove caracteres invisíveis que vêm junto ao copiar textos de aplicativos de mensagem
    /// (marcas de direção, espaços de largura zero, espaços não separáveis).
    /// </summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;
        var sb = new System.Text.StringBuilder(text.Length);
        foreach (var c in text)
        {
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat == System.Globalization.UnicodeCategory.Format || (char.IsControl(c) && c != '\n'))
                continue;
            sb.Append(c is '\u00A0' or '\u2007' or '\u202F' ? ' ' : c);
        }
        return sb.ToString().Trim();
    }

    public static string NormalizeServer(string server)
    {
        server = Clean(server).TrimEnd('/');
        // Endereço colado duas vezes no mesmo campo (ex.: "http://a.comhttp://a.com"): fica com o último.
        var last = Math.Max(server.LastIndexOf("http://", StringComparison.OrdinalIgnoreCase),
                            server.LastIndexOf("https://", StringComparison.OrdinalIgnoreCase));
        if (last > 0)
            server = server[last..].TrimEnd('/');
        if (server.Length > 0 && !server.Contains("://"))
            server = "http://" + server;
        return server;
    }
}
