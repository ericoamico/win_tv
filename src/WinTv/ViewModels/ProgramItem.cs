using System.Globalization;
using WinTv.Models;

namespace WinTv.ViewModels;

public sealed class ProgramItem
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    public ProgramItem(EpgProgram program, DateTimeOffset now)
    {
        Program = program;
        IsOnAir = program.IsOnAirAt(now);
        var start = program.Start.ToLocalTime();
        var stop = program.Stop.ToLocalTime();
        var day = DayLabel(start.Date, now.LocalDateTime.Date);
        TimeRange = $"{start:HH:mm} – {stop:HH:mm}";
        DayHeader = day;
        AutomationName = $"{(day.Length > 0 ? day + ", " : "")}das {start:HH:mm} às {stop:HH:mm}, {program.Title}" +
                         (IsOnAir ? ", no ar agora" : string.Empty);
    }

    public EpgProgram Program { get; }
    public string Title => Program.Title;
    public string? Description => Program.Description;
    public string TimeRange { get; }
    public string DayHeader { get; }
    public bool IsOnAir { get; }
    public string AutomationName { get; }

    public string Details
    {
        get
        {
            var start = Program.Start.ToLocalTime();
            var header = $"{start.ToString("dddd, d 'de' MMMM", Culture)}, {TimeRange}";
            return string.IsNullOrWhiteSpace(Description)
                ? $"{Title}\n{header}"
                : $"{Title}\n{header}\n\n{Description}";
        }
    }

    private static string DayLabel(DateTime day, DateTime today)
    {
        if (day == today)
            return string.Empty;
        if (day == today.AddDays(1))
            return "Amanhã";
        if (day == today.AddDays(-1))
            return "Ontem";
        return day.ToString("ddd dd/MM", Culture);
    }

    public override string ToString() => AutomationName;
}
