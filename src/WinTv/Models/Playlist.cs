namespace WinTv.Models;

public sealed class Playlist
{
    public required IReadOnlyList<Channel> Channels { get; init; }

    /// <summary>Endereço do guia de programação informado pela própria lista, quando houver.</summary>
    public string? EpgUrl { get; init; }
}
