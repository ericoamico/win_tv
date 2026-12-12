using WinTv.Models;

namespace WinTv.Services;

public static class PlaylistLoader
{
    public static async Task<Playlist> LoadAsync(SourceSettings source, CancellationToken ct)
    {
        switch (source.Kind)
        {
            case SourceKind.Server:
            {
                var client = CreateXtreamClient(source);
                return await client.LoadAsync(source.IncludeMovies, source.IncludeSeries, ct).ConfigureAwait(false);
            }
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
