using System.IO;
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

    public static string NormalizeServer(string server)
    {
        server = server.Trim().TrimEnd('/');
        if (server.Length > 0 && !server.Contains("://"))
            server = "http://" + server;
        return server;
    }
}
