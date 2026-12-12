using WinTv.Models;

namespace WinTv.ViewModels;

public sealed class ChannelItem : ObservableObject
{
    private IReadOnlyList<EpgProgram>? _programs;
    private bool _isPlaying;

    public ChannelItem(Channel channel, int number)
    {
        Channel = channel;
        Number = number;
    }

    public Channel Channel { get; }
    public int Number { get; }
    public string Name => Channel.Name;

    public bool IsPlaying
    {
        get => _isPlaying;
        set
        {
            if (Set(ref _isPlaying, value))
                OnPropertyChanged(nameof(AutomationName));
        }
    }

    public IReadOnlyList<EpgProgram>? Programs
    {
        get => _programs;
        set
        {
            _programs = value;
            Refresh();
        }
    }

    public EpgProgram? Current => FindCurrent(_programs, DateTimeOffset.Now, out _);

    public EpgProgram? Next
    {
        get
        {
            FindCurrent(_programs, DateTimeOffset.Now, out var next);
            return next;
        }
    }

    public string KindLabel => Channel.Kind switch
    {
        ContentKind.Movie => "Filme",
        ContentKind.Series => "Série",
        ContentKind.Episode => "Episódio",
        _ => string.Empty,
    };

    /// <summary>Linha secundária exibida abaixo do nome.</summary>
    public string Subtitle
    {
        get
        {
            if (Channel.Kind == ContentKind.Series)
                return "Série – pressione Enter para ver os episódios";
            if (!Channel.IsLive)
                return KindLabel;
            var current = Current;
            return current is null ? string.Empty : $"Agora: {current.Title}";
        }
    }

    public bool HasSubtitle => Subtitle.Length > 0;

    public string AutomationName
    {
        get
        {
            var text = Name;
            if (IsPlaying)
                text += ", em reprodução";
            var sub = Subtitle;
            if (sub.Length > 0)
                text += ". " + sub;
            return text;
        }
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(HasSubtitle));
        OnPropertyChanged(nameof(AutomationName));
    }

    public static EpgProgram? FindCurrent(IReadOnlyList<EpgProgram>? programs, DateTimeOffset now, out EpgProgram? next)
    {
        next = null;
        if (programs is null || programs.Count == 0)
            return null;

        // Busca binária pelo primeiro programa que termina depois de agora.
        int lo = 0, hi = programs.Count - 1, found = programs.Count;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (programs[mid].Stop > now)
            {
                found = mid;
                hi = mid - 1;
            }
            else
            {
                lo = mid + 1;
            }
        }
        if (found >= programs.Count)
            return null;

        var candidate = programs[found];
        if (candidate.IsOnAirAt(now))
        {
            next = found + 1 < programs.Count ? programs[found + 1] : null;
            return candidate;
        }
        next = candidate;
        return null;
    }

    public override string ToString() => AutomationName;
}
