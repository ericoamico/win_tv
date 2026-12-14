namespace WinTv.Models;

public sealed class Playlist
{
    public required IReadOnlyList<Channel> Channels { get; init; }

    /// <summary>Endereço do guia de programação informado pela própria lista, quando houver.</summary>
    public string? EpgUrl { get; init; }

    /// <summary>Endereço do servidor que respondeu (pode ter porta ou protocolo diferentes do digitado).</summary>
    public string? ResolvedServer { get; init; }

    /// <summary>Identificação de aplicativo que o servidor aceitou, quando diferente da padrão.</summary>
    public string? ResolvedUserAgent { get; init; }
}
