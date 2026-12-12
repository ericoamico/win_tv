namespace WinTv.Models;

public sealed record RefreshInterval(int Minutes, string Label)
{
    public static IReadOnlyList<RefreshInterval> All { get; } = new[]
    {
        new RefreshInterval(0, "Nunca (somente manual)"),
        new RefreshInterval(15, "A cada 15 minutos"),
        new RefreshInterval(30, "A cada 30 minutos"),
        new RefreshInterval(60, "A cada 1 hora"),
        new RefreshInterval(180, "A cada 3 horas"),
        new RefreshInterval(360, "A cada 6 horas"),
        new RefreshInterval(720, "A cada 12 horas"),
        new RefreshInterval(1440, "A cada 24 horas"),
    };

    public override string ToString() => Label;
}
