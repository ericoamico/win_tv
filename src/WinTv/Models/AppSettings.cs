namespace WinTv.Models;

public sealed class AppSettings
{
    public SourceSettings Source { get; set; } = new();

    /// <summary>Intervalo de atualização da lista em minutos. 0 = nunca.</summary>
    public int PlaylistRefreshMinutes { get; set; } = 360;

    /// <summary>Intervalo de atualização do guia em minutos. 0 = nunca.</summary>
    public int EpgRefreshMinutes { get; set; } = 720;

    public int Volume { get; set; } = 80;
    public bool Muted { get; set; }

    public string? LastChannelKey { get; set; }
    public List<string>? LastCategoryPath { get; set; }

    public double WindowWidth { get; set; } = 1280;
    public double WindowHeight { get; set; } = 760;
    public bool WindowMaximized { get; set; }
}
