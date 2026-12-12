namespace WinTv.Models;

public enum SourceKind
{
    Server,
    M3uUrl,
    M3uFile,
}

public sealed class SourceSettings
{
    public SourceKind Kind { get; set; } = SourceKind.Server;

    public string ServerUrl { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;

    /// <summary>Senha protegida com a conta do Windows (DPAPI). Nunca é salva em texto puro.</summary>
    public string ProtectedPassword { get; set; } = string.Empty;

    public string M3uUrl { get; set; } = string.Empty;
    public string M3uFilePath { get; set; } = string.Empty;

    /// <summary>Endereço do guia escolhido pelo usuário. Vazio = detectar automaticamente.</summary>
    public string EpgUrl { get; set; } = string.Empty;

    public bool IncludeMovies { get; set; } = true;
    public bool IncludeSeries { get; set; } = true;

    public string UserAgent { get; set; } = string.Empty;

    public bool IsConfigured => Kind switch
    {
        SourceKind.Server => !string.IsNullOrWhiteSpace(ServerUrl) && !string.IsNullOrWhiteSpace(Username),
        SourceKind.M3uUrl => !string.IsNullOrWhiteSpace(M3uUrl),
        SourceKind.M3uFile => !string.IsNullOrWhiteSpace(M3uFilePath),
        _ => false,
    };

    public SourceSettings Clone() => (SourceSettings)MemberwiseClone();
}
