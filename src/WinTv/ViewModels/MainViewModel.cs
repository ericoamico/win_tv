using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Threading;
using WinTv.Models;
using WinTv.Services;

namespace WinTv.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private static readonly CompareInfo Compare = CultureInfo.GetCultureInfo("pt-BR").CompareInfo;
    private const CompareOptions SearchOptions = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _playlistTimer;
    private readonly DispatcherTimer _epgTimer;
    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _searchTimer;
    private readonly DispatcherTimer _reconnectTimer;

    private Playlist? _playlist;
    private EpgData _epg = EpgData.Empty;
    private Dictionary<Channel, IReadOnlyList<EpgProgram>?> _epgIndex = new();
    private string? _loadedEpgUrl;

    private CancellationTokenSource? _playlistCts;
    private CancellationTokenSource? _epgCts;
    private int _listVersion;

    private ObservableCollection<CategoryNode> _categories = new();
    private CategoryNode? _selectedCategory;
    private ObservableCollection<ChannelItem> _channels = new();
    private ChannelItem? _selectedChannel;
    private ChannelItem? _nowPlaying;
    private ChannelItem? _seriesItem;
    private string _searchText = string.Empty;
    private string _channelListTitle = "Canais";
    private bool _isPlaylistLoading;
    private bool _isEpgLoading;
    private string _statusMessage = string.Empty;
    private string _updateInfo = string.Empty;
    private DateTime? _lastPlaylistUpdate;
    private DateTime? _lastEpgUpdate;
    private ObservableCollection<ProgramItem> _guide = new();
    private ProgramItem? _selectedProgram;
    private string _guideTitle = "Guia de programação";
    private EpgProgram? _guideCurrent;
    private PlaybackState _playbackState = PlaybackState.Idle;
    private int _volume;
    private bool _isMuted;
    private int _reconnectAttempts;

    public MainViewModel(AppSettings settings)
    {
        Settings = settings;
        _dispatcher = Dispatcher.CurrentDispatcher;
        Player = new PlayerService();
        Player.StateChanged += state => _dispatcher.BeginInvoke(() => OnPlaybackState(state));

        _volume = Math.Clamp(settings.Volume, 0, 100);
        _isMuted = settings.Muted;
        Player.SetVolume(_volume);
        Player.SetMute(_isMuted);

        _playlistTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher);
        _playlistTimer.Tick += async (_, _) => await RefreshPlaylistAsync(userInitiated: false);
        _epgTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher);
        _epgTimer.Tick += async (_, _) => await RefreshEpgAsync(userInitiated: false, force: true);
        _clockTimer = new DispatcherTimer(TimeSpan.FromSeconds(20), DispatcherPriority.Background, (_, _) => OnClockTick(), _dispatcher);
        _searchTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(350), DispatcherPriority.Background, (_, _) =>
        {
            _searchTimer!.Stop();
            _ = RebuildChannelListAsync(keepSelectionKey: null);
        }, _dispatcher);
        _searchTimer.Stop();
        _reconnectTimer = new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Normal, (_, _) => Reconnect(), _dispatcher);
        _reconnectTimer.Stop();

        ApplyTimers();
        _clockTimer.Start();
    }

    // ---------- Eventos para a janela ----------

    /// <summary>Mensagem que deve ser anunciada pelo leitor de tela.</summary>
    public event Action<string>? Announced;

    /// <summary>Erro que deve ser mostrado em uma caixa de diálogo.</summary>
    public event Action<string>? ErrorOccurred;

    // ---------- Propriedades ----------

    public AppSettings Settings { get; private set; }
    public PlayerService Player { get; }

    public bool HasSource => Settings.Source.IsConfigured;

    public ObservableCollection<CategoryNode> Categories
    {
        get => _categories;
        private set => Set(ref _categories, value);
    }

    public CategoryNode? SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            if (!Set(ref _selectedCategory, value))
                return;
            if (value is not null)
                Settings.LastCategoryPath = value.PathKey.Split('\u001f').ToList();
            _seriesItem = null;
            OnPropertyChanged(nameof(IsShowingEpisodes));
            if (_searchText.Length > 0)
            {
                _searchText = string.Empty;
                OnPropertyChanged(nameof(SearchText));
            }
            _ = RebuildChannelListAsync(keepSelectionKey: null);
        }
    }

    public ObservableCollection<ChannelItem> Channels
    {
        get => _channels;
        private set
        {
            if (Set(ref _channels, value))
            {
                OnPropertyChanged(nameof(IsChannelListEmpty));
                OnPropertyChanged(nameof(EmptyListMessage));
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool IsChannelListEmpty => _channels.Count == 0;

    public string EmptyListMessage
    {
        get
        {
            if (!HasSource)
                return "Nenhuma lista configurada. Para começar, informe os dados do seu provedor IPTV ou abra um arquivo de lista.";
            if (_isPlaylistLoading && _playlist is null)
                return "Carregando a lista de canais…";
            if (_searchText.Trim().Length > 0)
                return "Nenhum canal encontrado com esse nome.";
            return "Nenhum canal nesta categoria.";
        }
    }

    public string ChannelListTitle
    {
        get => _channelListTitle;
        private set => Set(ref _channelListTitle, value);
    }

    public ChannelItem? SelectedChannel
    {
        get => _selectedChannel;
        set
        {
            if (Set(ref _selectedChannel, value))
                UpdateGuide();
        }
    }

    public ChannelItem? NowPlaying
    {
        get => _nowPlaying;
        private set
        {
            if (_nowPlaying is not null)
                _nowPlaying.IsPlaying = false;
            if (Set(ref _nowPlaying, value))
            {
                if (value is not null)
                {
                    value.IsPlaying = true;
                    foreach (var item in _channels)
                        item.IsPlaying = item.Channel.Key == value.Channel.Key;
                }
                else
                {
                    foreach (var item in _channels)
                        item.IsPlaying = false;
                }
                OnPropertyChanged(nameof(HasNowPlaying));
                UpdateNowPlayingInfo();
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool HasNowPlaying => _nowPlaying is not null;

    public string SearchText
    {
        get => _searchText;
        set
        {
            value ??= string.Empty;
            if (!Set(ref _searchText, value))
                return;
            _seriesItem = null;
            OnPropertyChanged(nameof(IsShowingEpisodes));
            _searchTimer.Stop();
            _searchTimer.Start();
        }
    }

    public bool IsShowingEpisodes => _seriesItem is not null;

    public bool IsPlaylistLoading
    {
        get => _isPlaylistLoading;
        private set
        {
            if (Set(ref _isPlaylistLoading, value))
            {
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(EmptyListMessage));
            }
        }
    }

    public bool IsEpgLoading
    {
        get => _isEpgLoading;
        private set
        {
            if (Set(ref _isEpgLoading, value))
                OnPropertyChanged(nameof(IsBusy));
        }
    }

    public bool IsBusy => _isPlaylistLoading || _isEpgLoading;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => Set(ref _statusMessage, value);
    }

    public string UpdateInfo
    {
        get => _updateInfo;
        private set => Set(ref _updateInfo, value);
    }

    public ObservableCollection<ProgramItem> Guide
    {
        get => _guide;
        private set
        {
            if (Set(ref _guide, value))
                OnPropertyChanged(nameof(HasGuide));
        }
    }

    public bool HasGuide => _guide.Count > 0;

    public ProgramItem? SelectedProgram
    {
        get => _selectedProgram;
        set
        {
            if (Set(ref _selectedProgram, value))
                OnPropertyChanged(nameof(SelectedProgramDetails));
        }
    }

    public string SelectedProgramDetails => _selectedProgram?.Details ?? string.Empty;

    public string GuideTitle
    {
        get => _guideTitle;
        private set => Set(ref _guideTitle, value);
    }

    public string GuideEmptyMessage
    {
        get
        {
            if (_selectedChannel is null)
                return "Selecione um canal para ver a programação.";
            if (!_selectedChannel.Channel.IsLive)
                return "Não há guia de programação para filmes e séries.";
            if (_isEpgLoading && _epg.IsEmpty)
                return "Carregando o guia de programação…";
            if (_epg.IsEmpty)
                return "O guia de programação não está disponível para esta lista.";
            return "Sem programação disponível para este canal.";
        }
    }

    public string NowPlayingTitle => _nowPlaying?.Name ?? "Nenhum canal em reprodução";

    public string NowProgramText { get; private set; } = string.Empty;
    public string NextProgramText { get; private set; } = string.Empty;
    public double ProgramProgress { get; private set; }
    public bool HasProgramProgress { get; private set; }

    public PlaybackState PlaybackState
    {
        get => _playbackState;
        private set
        {
            if (Set(ref _playbackState, value))
            {
                OnPropertyChanged(nameof(IsPaused));
                OnPropertyChanged(nameof(PauseButtonText));
            }
        }
    }

    public bool IsPaused => _playbackState == PlaybackState.Paused;
    public string PauseButtonText => IsPaused ? "Continuar" : "Pausar";

    public int Volume
    {
        get => _volume;
        set
        {
            value = Math.Clamp(value, 0, 100);
            if (!Set(ref _volume, value))
                return;
            Settings.Volume = value;
            Player.SetVolume(value);
            OnPropertyChanged(nameof(VolumeText));
            if (_isMuted && value > 0)
                IsMuted = false;
        }
    }

    public string VolumeText => $"{_volume}%";

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (!Set(ref _isMuted, value))
                return;
            Settings.Muted = value;
            Player.SetMute(value);
            OnPropertyChanged(nameof(MuteButtonText));
        }
    }

    public string MuteButtonText => _isMuted ? "Ativar som" : "Sem som";

    // ---------- Inicialização e configurações ----------

    public async Task InitializeAsync()
    {
        UpdateUpdateInfo();
        if (HasSource)
            await RefreshPlaylistAsync(userInitiated: false, restoreLastSession: true);
        else
            StatusMessage = "Nenhuma lista configurada.";
    }

    public async Task ApplySettingsAsync(AppSettings newSettings)
    {
        var sourceChanged = !SameSource(Settings.Source, newSettings.Source);
        Settings = newSettings;
        SettingsService.Save(Settings);
        OnPropertyChanged(nameof(HasSource));
        OnPropertyChanged(nameof(EmptyListMessage));
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        ApplyTimers();

        if (sourceChanged)
        {
            _epg = EpgData.Empty;
            _epgIndex = new();
            _loadedEpgUrl = null;
            _lastEpgUpdate = null;
            await RefreshPlaylistAsync(userInitiated: true);
        }
    }

    private static bool SameSource(SourceSettings a, SourceSettings b) =>
        a.Kind == b.Kind && a.ServerUrl == b.ServerUrl && a.Username == b.Username &&
        SettingsService.Unprotect(a.ProtectedPassword) == SettingsService.Unprotect(b.ProtectedPassword) &&
        a.M3uUrl == b.M3uUrl && a.M3uFilePath == b.M3uFilePath && a.EpgUrl == b.EpgUrl &&
        a.IncludeMovies == b.IncludeMovies && a.IncludeSeries == b.IncludeSeries && a.UserAgent == b.UserAgent;

    private void ApplyTimers()
    {
        Configure(_playlistTimer, Settings.PlaylistRefreshMinutes);
        Configure(_epgTimer, Settings.EpgRefreshMinutes);

        static void Configure(DispatcherTimer timer, int minutes)
        {
            timer.Stop();
            if (minutes > 0)
            {
                timer.Interval = TimeSpan.FromMinutes(minutes);
                timer.Start();
            }
        }
    }

    // ---------- Atualização da lista ----------

    public async Task RefreshPlaylistAsync(bool userInitiated, bool restoreLastSession = false)
    {
        if (!HasSource)
            return;

        _playlistCts?.Cancel();
        var cts = _playlistCts = new CancellationTokenSource();
        var ct = cts.Token;
        var source = Settings.Source.Clone();
        var firstLoad = _playlist is null;

        IsPlaylistLoading = true;
        SetStatus(firstLoad ? "Carregando a lista de canais…" : "Atualizando a lista de canais…", announce: userInitiated || firstLoad);

        try
        {
            var (playlist, roots) = await Task.Run(async () =>
            {
                var p = await PlaylistLoader.LoadAsync(source, ct).ConfigureAwait(false);
                var tree = CategoryNode.BuildTree(p.Channels);
                return (p, tree);
            }, ct);

            if (ct.IsCancellationRequested)
                return;

            if (playlist.ResolvedServer is { } resolved && Settings.Source.Kind == SourceKind.Server &&
                !string.Equals(resolved, Settings.Source.ServerUrl, StringComparison.OrdinalIgnoreCase))
            {
                Settings.Source.ServerUrl = resolved;
                SettingsService.Save(Settings);
            }
            if (playlist.ResolvedUserAgent is { } ua && Settings.Source.Kind == SourceKind.Server &&
                string.IsNullOrWhiteSpace(Settings.Source.UserAgent))
            {
                Settings.Source.UserAgent = ua;
                SettingsService.Save(Settings);
            }

            ApplyPlaylist(playlist, roots, restoreLastSession);
            _lastPlaylistUpdate = DateTime.Now;
            UpdateUpdateInfo();

            var count = playlist.Channels.Count;
            SetStatus(count == 0
                ? "A lista foi carregada, mas não contém canais."
                : $"Lista carregada com {Describe(count, "item", "itens")}.", announce: userInitiated || firstLoad);

            // Recarrega o guia se ainda não foi carregado ou se o endereço mudou.
            var epgUrl = PlaylistLoader.ResolveEpgUrl(Settings.Source, playlist);
            if (epgUrl != _loadedEpgUrl || _epg.IsEmpty)
                _ = RefreshEpgAsync(userInitiated: false, force: true);
            else
                await RebuildEpgIndexAsync();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Log.Error("Carregar lista", ex);
            var msg = ErrorMessages.From(ex, firstLoad ? "Não foi possível carregar a lista" : "Não foi possível atualizar a lista");
            SetStatus(msg, announce: true);
            if (userInitiated || firstLoad)
                ErrorOccurred?.Invoke(msg);
        }
        finally
        {
            if (_playlistCts == cts)
            {
                IsPlaylistLoading = false;
                _playlistCts = null;
            }
            cts.Dispose();
        }
    }

    private void ApplyPlaylist(Playlist playlist, List<CategoryNode> roots, bool restoreLastSession)
    {
        // Guarda o estado atual da árvore para restaurar depois da atualização.
        var expanded = new HashSet<string>(_categories.SelectMany(r => r.SelfAndDescendants())
            .Where(n => n.IsExpanded).Select(n => n.PathKey));
        var selectedPath = _selectedCategory?.PathKey;
        if (selectedPath is null && restoreLastSession && Settings.LastCategoryPath is { Count: > 0 } last)
            selectedPath = string.Join('\u001f', last);
        var selectedChannelKey = _selectedChannel?.Channel.Key;
        if (selectedChannelKey is null && restoreLastSession && !string.IsNullOrEmpty(Settings.LastChannelKey))
            selectedChannelKey = playlist.Channels.FirstOrDefault(c => HashKey(c.Key) == Settings.LastChannelKey)?.Key;
        var seriesKey = _seriesItem?.Channel.Key;

        _playlist = playlist;

        var allNodes = roots.SelectMany(r => r.SelfAndDescendants()).ToList();
        foreach (var node in allNodes)
            node.IsExpanded = expanded.Contains(node.PathKey);

        CategoryNode? toSelect = null;
        if (selectedPath is not null)
            toSelect = allNodes.FirstOrDefault(n => n.PathKey == selectedPath);
        toSelect ??= roots.FirstOrDefault();
        if (toSelect is not null)
        {
            for (var p = toSelect.Parent; p is not null; p = p.Parent)
                p.IsExpanded = true;
            toSelect.IsSelected = true;
        }

        Categories = new ObservableCollection<CategoryNode>(roots);
        _selectedCategory = toSelect;
        OnPropertyChanged(nameof(SelectedCategory));

        // Mantém o canal em reprodução apontando para o item atualizado, sem interromper o vídeo.
        if (_nowPlaying is not null)
        {
            var updated = playlist.Channels.FirstOrDefault(c => c.Key == _nowPlaying.Channel.Key);
            if (updated is not null && _seriesItem is null)
            {
                _nowPlaying.IsPlaying = false;
                _nowPlaying = new ChannelItem(updated, _nowPlaying.Number) { IsPlaying = true };
                OnPropertyChanged(nameof(NowPlaying));
            }
        }

        if (seriesKey is null)
        {
            _seriesItem = null;
            OnPropertyChanged(nameof(IsShowingEpisodes));
            _ = RebuildChannelListAsync(selectedChannelKey);
        }
    }

    // ---------- Lista de canais ----------

    private async Task RebuildChannelListAsync(string? keepSelectionKey)
    {
        if (_seriesItem is not null)
            return;

        var version = ++_listVersion;
        keepSelectionKey ??= _selectedChannel?.Channel.Key;
        var search = _searchText.Trim();
        var category = _selectedCategory;
        var playlist = _playlist;
        var epgIndex = _epgIndex;
        var playingKey = _nowPlaying?.Channel.Key;

        if (playlist is null)
        {
            Channels = new ObservableCollection<ChannelItem>();
            ChannelListTitle = "Canais";
            return;
        }

        var (items, title) = await Task.Run(() =>
        {
            IEnumerable<Channel> source;
            string t;
            if (search.Length > 0)
            {
                source = playlist.Channels.Where(c => Compare.IndexOf(c.Name, search, SearchOptions) >= 0);
                t = "Resultados da busca";
            }
            else if (category is not null)
            {
                source = category.AllChannels();
                t = category.Name;
            }
            else
            {
                source = playlist.Channels;
                t = "Canais";
            }

            var list = new List<ChannelItem>();
            var n = 0;
            foreach (var c in source)
            {
                var item = new ChannelItem(c, ++n)
                {
                    IsPlaying = playingKey is not null && c.Key == playingKey,
                };
                if (epgIndex.TryGetValue(c, out var programs))
                    item.Programs = programs;
                list.Add(item);
            }
            return (list, t);
        });

        if (version != _listVersion)
            return;

        Channels = new ObservableCollection<ChannelItem>(items);
        ChannelListTitle = $"{title} ({items.Count})";

        var keep = keepSelectionKey is null ? null : items.FirstOrDefault(i => i.Channel.Key == keepSelectionKey);
        SelectedChannel = keep;
    }

    public async Task OpenSeriesAsync(ChannelItem series)
    {
        if (series.Channel.Kind != ContentKind.Series || Settings.Source.Kind != SourceKind.Server)
            return;

        SetStatus($"Carregando episódios de {series.Name}…", announce: true);
        try
        {
            var client = PlaylistLoader.CreateXtreamClient(Settings.Source);
            var episodes = await Task.Run(() => client.LoadEpisodesAsync(series.Channel, CancellationToken.None));
            if (episodes.Count == 0)
            {
                SetStatus($"Nenhum episódio encontrado para {series.Name}.", announce: true);
                return;
            }

            ++_listVersion;
            _seriesItem = series;
            OnPropertyChanged(nameof(IsShowingEpisodes));
            var playingKey = _nowPlaying?.Channel.Key;
            Channels = new ObservableCollection<ChannelItem>(
                episodes.Select((e, i) => new ChannelItem(e, i + 1) { IsPlaying = e.Key == playingKey }));
            ChannelListTitle = $"Episódios de {series.Name} ({episodes.Count})";
            SelectedChannel = Channels.FirstOrDefault();
            SetStatus($"{Describe(episodes.Count, "episódio", "episódios")} de {series.Name}.", announce: true);
        }
        catch (Exception ex)
        {
            SetStatus(ErrorMessages.From(ex, "Não foi possível carregar os episódios"), announce: true);
        }
    }

    public async Task CloseSeriesAsync()
    {
        var series = _seriesItem;
        if (series is null)
            return;
        _seriesItem = null;
        OnPropertyChanged(nameof(IsShowingEpisodes));
        await RebuildChannelListAsync(series.Channel.Key);
    }

    // ---------- Guia de programação ----------

    public async Task RefreshEpgAsync(bool userInitiated, bool force = false)
    {
        var url = PlaylistLoader.ResolveEpgUrl(Settings.Source, _playlist);
        if (url is null)
        {
            if (userInitiated)
                SetStatus("Esta lista não informa um guia de programação. Você pode indicar um endereço de guia nas configurações da lista.", announce: true);
            return;
        }
        if (!force && !userInitiated && url == _loadedEpgUrl && !_epg.IsEmpty)
            return;

        _epgCts?.Cancel();
        var cts = _epgCts = new CancellationTokenSource();
        var ct = cts.Token;
        IsEpgLoading = true;
        OnPropertyChanged(nameof(GuideEmptyMessage));
        if (userInitiated)
            SetStatus("Atualizando o guia de programação…", announce: true);

        try
        {
            var data = await Task.Run(() => EpgService.LoadAsync(url, Settings.Source.UserAgent, ct), ct);
            if (ct.IsCancellationRequested)
                return;

            _epg = data;
            _loadedEpgUrl = url;
            _lastEpgUpdate = DateTime.Now;
            UpdateUpdateInfo();
            await RebuildEpgIndexAsync();

            if (userInitiated)
                SetStatus(data.IsEmpty
                    ? "O guia de programação foi carregado, mas está vazio."
                    : $"Guia de programação atualizado com {Describe(data.ChannelCount)}.", announce: true);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Log.Error("Carregar guia de programação", ex);
            var msg = ErrorMessages.From(ex, "Não foi possível carregar o guia de programação");
            SetStatus(msg, announce: userInitiated);
        }
        finally
        {
            if (_epgCts == cts)
            {
                IsEpgLoading = false;
                _epgCts = null;
            }
            cts.Dispose();
            OnPropertyChanged(nameof(GuideEmptyMessage));
        }
    }

    private async Task RebuildEpgIndexAsync()
    {
        var playlist = _playlist;
        var epg = _epg;
        if (playlist is null)
            return;

        var index = await Task.Run(() =>
        {
            var dict = new Dictionary<Channel, IReadOnlyList<EpgProgram>?>(ReferenceEqualityComparer.Instance);
            if (epg.IsEmpty)
                return dict;
            foreach (var c in playlist.Channels)
            {
                var programs = epg.Find(c);
                if (programs is not null)
                    dict[c] = programs;
            }
            return dict;
        });

        if (!ReferenceEquals(playlist, _playlist))
            return;

        _epgIndex = index;
        foreach (var item in _channels)
            item.Programs = index.TryGetValue(item.Channel, out var p) ? p : null;
        if (_nowPlaying is not null)
            _nowPlaying.Programs = FindPrograms(_nowPlaying.Channel);

        _guideCurrent = null;
        UpdateGuide();
        UpdateNowPlayingInfo();
    }

    private IReadOnlyList<EpgProgram>? FindPrograms(Channel channel) =>
        _epgIndex.TryGetValue(channel, out var p) ? p : _epg.Find(channel);

    private void UpdateGuide()
    {
        var item = _selectedChannel;
        var now = DateTimeOffset.Now;
        IReadOnlyList<EpgProgram>? programs = item is null ? null : FindPrograms(item.Channel);

        GuideTitle = item is null ? "Guia de programação" : $"Programação de {item.Name}";

        var previousSelection = _selectedProgram?.Program;
        var list = new ObservableCollection<ProgramItem>();
        if (programs is not null)
        {
            foreach (var p in programs)
            {
                if (p.Stop <= now)
                    continue;
                list.Add(new ProgramItem(p, now));
                if (list.Count >= 300)
                    break;
            }
        }
        _guideCurrent = ChannelItem.FindCurrent(programs, now, out _);
        Guide = list;
        SelectedProgram = list.FirstOrDefault(p => ReferenceEquals(p.Program, previousSelection)) ?? list.FirstOrDefault();
        OnPropertyChanged(nameof(GuideEmptyMessage));
    }

    private void UpdateNowPlayingInfo()
    {
        var item = _nowPlaying;
        var now = DateTimeOffset.Now;
        string nowText = string.Empty, nextText = string.Empty;
        double progress = 0;
        var hasProgress = false;

        if (item is not null)
        {
            var programs = FindPrograms(item.Channel);
            var current = ChannelItem.FindCurrent(programs, now, out var next);
            if (current is not null)
            {
                nowText = $"Agora: {current.Title} ({current.Start.ToLocalTime():HH:mm} – {current.Stop.ToLocalTime():HH:mm})";
                var total = (current.Stop - current.Start).TotalSeconds;
                progress = total > 0 ? Math.Clamp((now - current.Start).TotalSeconds / total * 100, 0, 100) : 0;
                hasProgress = true;
            }
            if (next is not null)
                nextText = $"A seguir: {next.Title} às {next.Start.ToLocalTime():HH:mm}";
        }

        NowProgramText = nowText;
        NextProgramText = nextText;
        ProgramProgress = progress;
        HasProgramProgress = hasProgress;
        OnPropertyChanged(nameof(NowPlayingTitle));
        OnPropertyChanged(nameof(NowProgramText));
        OnPropertyChanged(nameof(NextProgramText));
        OnPropertyChanged(nameof(ProgramProgress));
        OnPropertyChanged(nameof(HasProgramProgress));
    }

    private void OnClockTick()
    {
        UpdateNowPlayingInfo();

        var now = DateTimeOffset.Now;
        if (_selectedChannel is not null)
        {
            var current = ChannelItem.FindCurrent(FindPrograms(_selectedChannel.Channel), now, out _);
            if (!ReferenceEquals(current, _guideCurrent))
                UpdateGuide();
        }

        if (_epgIndex.Count > 0)
        {
            foreach (var item in _channels)
                if (item.Programs is not null)
                    item.Refresh();
        }

        UpdateUpdateInfo();
    }

    /// <summary>Texto com o que está passando no canal atual, para leitura em voz alta.</summary>
    public void AnnounceNowPlaying()
    {
        if (_nowPlaying is null)
        {
            Announce("Nenhum canal em reprodução.");
            return;
        }
        var text = _nowPlaying.Name + ".";
        if (NowProgramText.Length > 0)
            text += " " + NowProgramText.Replace("–", "até") + ".";
        else if (_nowPlaying.Channel.IsLive)
            text += " Sem informações de programação.";
        if (NextProgramText.Length > 0)
            text += " " + NextProgramText + ".";
        Announce(text);
    }

    // ---------- Reprodução ----------

    public async Task PlayAsync(ChannelItem item)
    {
        if (item.Channel.Kind == ContentKind.Series)
        {
            await OpenSeriesAsync(item);
            return;
        }
        if (string.IsNullOrWhiteSpace(item.Channel.StreamUrl))
            return;

        _reconnectTimer.Stop();
        _reconnectAttempts = 0;
        item.Programs ??= FindPrograms(item.Channel);
        NowPlaying = item;
        Settings.LastChannelKey = HashKey(item.Channel.Key);
        SetStatus($"Conectando a {item.Name}…", announce: false);

        try
        {
            await Player.PlayAsync(item.Channel.StreamUrl, Settings.Source.UserAgent, item.Channel.IsLive);
        }
        catch (Exception)
        {
            SetStatus($"Não foi possível abrir {item.Name}. O endereço do canal parece inválido.", announce: true);
        }
    }

    public async Task StopAsync()
    {
        _reconnectTimer.Stop();
        await Player.StopAsync();
        var name = _nowPlaying?.Name;
        NowPlaying = null;
        PlaybackState = PlaybackState.Stopped;
        if (name is not null)
            SetStatus("Reprodução parada.", announce: true);
    }

    public void TogglePause()
    {
        if (_nowPlaying is null)
            return;
        Player.TogglePause();
    }

    public async Task PlayAdjacentAsync(int delta)
    {
        if (_channels.Count == 0)
            return;
        var reference = _nowPlaying?.Channel.Key ?? _selectedChannel?.Channel.Key;
        var index = reference is null ? -1 : IndexOf(reference);
        var start = index;
        // Pula séries, que não podem ser reproduzidas diretamente.
        for (var i = 0; i < _channels.Count; i++)
        {
            index = index < 0 ? (delta > 0 ? 0 : _channels.Count - 1) : (index + delta + _channels.Count) % _channels.Count;
            var candidate = _channels[index];
            if (candidate.Channel.Kind != ContentKind.Series)
            {
                SelectedChannel = candidate;
                await PlayAsync(candidate);
                return;
            }
            if (index == start)
                break;
        }
    }

    private int IndexOf(string key)
    {
        for (var i = 0; i < _channels.Count; i++)
            if (_channels[i].Channel.Key == key)
                return i;
        return -1;
    }

    public void ChangeVolume(int delta) => Volume += delta;

    private void OnPlaybackState(PlaybackState state)
    {
        var item = _nowPlaying;
        if (item is null && state is not (PlaybackState.Stopped or PlaybackState.Idle))
            return;

        var previous = _playbackState;
        if (state == PlaybackState.Buffering && previous is PlaybackState.Playing or PlaybackState.Paused)
            return;

        PlaybackState = state;
        switch (state)
        {
            case PlaybackState.Opening:
                SetStatus($"Conectando a {item!.Name}…", announce: false);
                break;
            case PlaybackState.Buffering:
                SetStatus($"Carregando {item!.Name}…", announce: false);
                break;
            case PlaybackState.Playing:
                _reconnectAttempts = 0;
                Player.SetVolume(_volume);
                Player.SetMute(_isMuted);
                SetStatus($"Reproduzindo {item!.Name}.", announce: true);
                break;
            case PlaybackState.Paused:
                SetStatus("Pausado.", announce: true);
                break;
            case PlaybackState.Ended:
                if (item!.Channel.IsLive && TryScheduleReconnect())
                    break;
                SetStatus(item.Channel.IsLive ? $"A transmissão de {item.Name} foi encerrada." : "Reprodução concluída.", announce: true);
                break;
            case PlaybackState.Error:
                Log.Info($"Erro de reprodução em {item!.Channel.StreamUrl}");
                if (item!.Channel.IsLive && TryScheduleReconnect())
                    break;
                SetStatus($"Não foi possível reproduzir {item.Name}. O canal pode estar fora do ar ou indisponível no momento.", announce: true);
                break;
        }
    }

    private bool TryScheduleReconnect()
    {
        if (_reconnectAttempts >= 2)
            return false;
        _reconnectAttempts++;
        SetStatus($"A conexão caiu. Tentando reconectar a {_nowPlaying!.Name}…", announce: true);
        _reconnectTimer.Stop();
        _reconnectTimer.Start();
        return true;
    }

    private void Reconnect()
    {
        _reconnectTimer.Stop();
        var item = _nowPlaying;
        if (item is null)
            return;
        _ = Player.PlayAsync(item.Channel.StreamUrl, Settings.Source.UserAgent, item.Channel.IsLive);
    }

    // ---------- Utilidades ----------

    private void SetStatus(string message, bool announce)
    {
        StatusMessage = message;
        if (announce)
            Announced?.Invoke(message);
    }

    public void Announce(string message) => SetStatus(message, announce: true);

    private void UpdateUpdateInfo()
    {
        var parts = new List<string>();
        if (_lastPlaylistUpdate is { } p)
            parts.Add($"Lista atualizada {Relative(p)}");
        if (_lastEpgUpdate is { } e)
            parts.Add($"Guia atualizado {Relative(e)}");
        UpdateInfo = string.Join("  ·  ", parts);

        static string Relative(DateTime t) =>
            t.Date == DateTime.Today ? $"às {t:HH:mm}" : $"em {t:dd/MM} às {t:HH:mm}";
    }

    /// <summary>O endereço do canal pode conter usuário e senha, então só um resumo dele é salvo.</summary>
    private static string HashKey(string key) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)));

    private static string Describe(int count, string singular = "canal", string plural = "canais") =>
        count == 1 ? $"1 {singular}" : $"{count.ToString("N0", CultureInfo.GetCultureInfo("pt-BR"))} {plural}";

    public void SaveSettings() => SettingsService.Save(Settings);

    public void Dispose()
    {
        _playlistTimer.Stop();
        _epgTimer.Stop();
        _clockTimer.Stop();
        _playlistCts?.Cancel();
        _epgCts?.Cancel();
        Player.Dispose();
    }
}
