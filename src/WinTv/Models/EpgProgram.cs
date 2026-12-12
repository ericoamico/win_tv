namespace WinTv.Models;

public sealed class EpgProgram
{
    public required DateTimeOffset Start { get; init; }
    public required DateTimeOffset Stop { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }

    public bool IsOnAirAt(DateTimeOffset moment) => Start <= moment && moment < Stop;
}
