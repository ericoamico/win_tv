namespace WinTv.Models;

public enum ContentKind
{
    Live,
    Movie,
    Series,
    Episode,
}

/// <summary>Um item da lista: canal ao vivo, filme, série ou episódio.</summary>
public sealed class Channel
{
    public required string Name { get; init; }

    /// <summary>Endereço de reprodução. Vazio para séries (que abrem a lista de episódios).</summary>
    public string StreamUrl { get; init; } = string.Empty;

    public string? LogoUrl { get; init; }
    public string? EpgId { get; init; }
    public string? TvgName { get; init; }

    /// <summary>Caminho da categoria, do nível mais alto ao mais baixo.</summary>
    public IReadOnlyList<string> CategoryPath { get; init; } = Array.Empty<string>();

    public ContentKind Kind { get; init; } = ContentKind.Live;

    /// <summary>Identificador da série no servidor (somente para séries).</summary>
    public string? SeriesId { get; init; }

    public bool IsLive => Kind == ContentKind.Live;

    /// <summary>Identificador estável usado para restaurar a seleção após atualizar a lista.</summary>
    public string Key => Kind == ContentKind.Series ? "series:" + SeriesId : StreamUrl;
}
