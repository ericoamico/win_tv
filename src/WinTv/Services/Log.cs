using System.Text;
using System.Text.RegularExpressions;

namespace WinTv.Services;

/// <summary>
/// Registro técnico gravado em %AppData%\WinTv\registro.txt para ajudar a resolver problemas.
/// Senhas e usuários são removidos antes de gravar.
/// </summary>
public static class Log
{
    public static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinTv");

    public static readonly string FilePath = Path.Combine(Folder, "registro.txt");

    private static readonly object Gate = new();

    private static readonly Regex[] Secrets =
    {
        new(@"(?i)(password|username)=[^&\s""']*", RegexOptions.Compiled),
        new(@"(?i)/(live|movie|series|timeshift)/[^/\s]+/[^/\s]+/", RegexOptions.Compiled),
    };

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string context, Exception ex) => Write("ERRO", $"{context}\n{Describe(ex)}");

    public static string Mask(string text)
    {
        text = Secrets[0].Replace(text, m => m.Groups[1].Value + "=***");
        return Secrets[1].Replace(text, m => $"/{m.Groups[1].Value}/***/***/");
    }

    private static string Describe(Exception ex)
    {
        var sb = new StringBuilder();
        for (var e = ex; e is not null; e = e.InnerException)
        {
            sb.Append("  ").Append(e.GetType().FullName).Append(": ").Append(e.Message);
            if (e is HttpRequestException h)
                sb.Append($" [{h.HttpRequestError}, {(int?)h.StatusCode}]");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Folder);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > 1_000_000)
                    File.Move(FilePath, FilePath + ".anterior", overwrite: true);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {Mask(message)}\n");
            }
        }
        catch
        {
            // O registro nunca deve atrapalhar o uso do programa.
        }
    }
}
