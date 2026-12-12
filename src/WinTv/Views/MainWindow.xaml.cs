using System.Reflection;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using WinTv.Models;
using WinTv.Services;
using WinTv.ViewModels;

namespace WinTv.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly string? _startupFile;

    private bool _isFullScreen;
    private WindowState _savedState;
    private WindowStyle _savedStyle;
    private ResizeMode _savedResize;
    private GridLength _savedCategoriesWidth, _savedChannelsWidth, _savedGuideHeight;
    private double _savedCategoriesMin, _savedChannelsMin, _savedGuideMin;

    public MainWindow(string? startupFile = null)
    {
        InitializeComponent();
        _startupFile = startupFile;

        var settings = SettingsService.Load();
        _vm = new MainViewModel(settings);
        DataContext = _vm;

        Width = Math.Max(MinWidth, settings.WindowWidth);
        Height = Math.Max(MinHeight, settings.WindowHeight);
        if (settings.WindowMaximized)
            WindowState = WindowState.Maximized;

        _vm.Announced += RaiseLiveRegion;
        _vm.ErrorOccurred += msg => MessageBox.Show(this, msg, "Win TV", MessageBoxButton.OK, MessageBoxImage.Warning);

        RegisterCommands();
        Loaded += OnLoaded;
        Closing += OnClosing;
        PreviewKeyDown += OnPreviewKeyDown;
        Drop += OnDrop;
        DragOver += OnDragOver;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        VideoView.MediaPlayer = _vm.Player.MediaPlayer;

        if (_startupFile is not null)
        {
            await UseFileAsync(_startupFile);
        }
        else if (!_vm.HasSource)
        {
            Announce("Bem-vindo ao Win TV. Configure sua lista para começar.");
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await ShowSourceDialogAsync();
        }
        else
        {
            await _vm.InitializeAsync();
        }

        FocusChannels();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_isFullScreen)
            ToggleFullScreen();
        var s = _vm.Settings;
        s.WindowMaximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal)
        {
            s.WindowWidth = Width;
            s.WindowHeight = Height;
        }
        else
        {
            s.WindowWidth = RestoreBounds.Width;
            s.WindowHeight = RestoreBounds.Height;
        }
        _vm.SaveSettings();
        VideoView.MediaPlayer = null;
        _vm.Dispose();
    }

    // ---------- Comandos ----------

    private void RegisterCommands()
    {
        Bind(AppCommands.ConfigureSource, async () => await ShowSourceDialogAsync());
        Bind(AppCommands.OpenFile, async () => await OpenFileAsync());
        Bind(AppCommands.RefreshPlaylist, async () => await _vm.RefreshPlaylistAsync(userInitiated: true), () => _vm.HasSource);
        Bind(AppCommands.RefreshEpg, async () => await _vm.RefreshEpgAsync(userInitiated: true), () => _vm.HasSource);
        Bind(AppCommands.Exit, Close);
        Bind(AppCommands.PlaySelected, async () => await PlaySelectedAsync(), () => _vm.SelectedChannel is not null);
        Bind(AppCommands.TogglePause, _vm.TogglePause, () => _vm.HasNowPlaying);
        Bind(AppCommands.Stop, async () => await _vm.StopAsync(), () => _vm.HasNowPlaying);
        Bind(AppCommands.NextChannel, async () => await _vm.PlayAdjacentAsync(+1), () => _vm.Channels.Count > 0);
        Bind(AppCommands.PreviousChannel, async () => await _vm.PlayAdjacentAsync(-1), () => _vm.Channels.Count > 0);
        Bind(AppCommands.ToggleMute, () =>
        {
            _vm.IsMuted = !_vm.IsMuted;
            Announce(_vm.IsMuted ? "Som desativado." : "Som ativado.");
        });
        Bind(AppCommands.VolumeUp, () => { _vm.ChangeVolume(+5); Announce($"Volume {_vm.Volume}%."); });
        Bind(AppCommands.VolumeDown, () => { _vm.ChangeVolume(-5); Announce($"Volume {_vm.Volume}%."); });
        Bind(AppCommands.ToggleFullScreen, ToggleFullScreen);
        Bind(AppCommands.WhatsOn, _vm.AnnounceNowPlaying);
        Bind(AppCommands.FocusSearch, () => { if (_isFullScreen) ToggleFullScreen(); SearchBox.Focus(); SearchBox.SelectAll(); });
        Bind(AppCommands.FocusCategories, FocusCategories);
        Bind(AppCommands.FocusChannels, FocusChannels);
        Bind(AppCommands.FocusGuide, FocusGuide);
        Bind(AppCommands.FocusPlayer, () => { if (_isFullScreen) ToggleFullScreen(); PrevButton.Focus(); });
        Bind(AppCommands.Shortcuts, () => new ShortcutsWindow { Owner = this }.ShowDialog());
        Bind(AppCommands.About, ShowAbout);
        Bind(AppCommands.OpenDataFolder, () =>
        {
            Directory.CreateDirectory(Log.Folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{Log.Folder}\"") { UseShellExecute = true });
        });
    }

    private void Bind(RoutedCommand command, Action execute, Func<bool>? canExecute = null)
    {
        CommandBindings.Add(new CommandBinding(command,
            (_, e) => { execute(); e.Handled = true; },
            (_, e) => { e.CanExecute = canExecute?.Invoke() ?? true; e.Handled = true; }));
    }

    /// <summary>Faz os atalhos funcionarem mesmo quando a lista, a árvore ou o controle de volume estão com o foco.</summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _isFullScreen)
        {
            ToggleFullScreen();
            e.Handled = true;
            return;
        }

        foreach (var command in AppCommands.Global)
        {
            foreach (InputGesture gesture in command.InputGestures)
            {
                if (!gesture.Matches(this, e))
                    continue;
                if (command.CanExecute(null, this))
                    command.Execute(null, this);
                e.Handled = true;
                return;
            }
        }
    }

    // ---------- Lista de canais e categorias ----------

    private void CategoryTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is CategoryNode node)
            _vm.SelectedCategory = node;
    }

    private void CategoryTree_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            FocusChannels();
            e.Handled = true;
        }
    }

    private async void ChannelList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await PlaySelectedAsync();
        }
        else if (e.Key == Key.Back && _vm.IsShowingEpisodes)
        {
            e.Handled = true;
            await _vm.CloseSeriesAsync();
            FocusChannels();
        }
    }

    private async void ChannelList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(ChannelList, d) is ListBoxItem)
            await PlaySelectedAsync();
    }

    private async Task PlaySelectedAsync()
    {
        var item = _vm.SelectedChannel;
        if (item is null)
            return;
        var wasSeries = item.Channel.Kind == ContentKind.Series;
        await _vm.PlayAsync(item);
        if (wasSeries)
            FocusChannels();
    }

    private async void BackButton_Click(object sender, RoutedEventArgs e)
    {
        await _vm.CloseSeriesAsync();
        FocusChannels();
    }

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Down or Key.Enter)
        {
            e.Handled = true;
            if (_vm.Channels.Count > 0 && _vm.SelectedChannel is null)
                _vm.SelectedChannel = _vm.Channels[0];
            FocusChannels();
        }
        else if (e.Key == Key.Escape && SearchBox.Text.Length > 0)
        {
            e.Handled = true;
            SearchBox.Clear();
        }
    }

    // ---------- Foco ----------

    private void FocusChannels()
    {
        if (_isFullScreen)
            ToggleFullScreen();
        if (ChannelList.Items.Count == 0)
        {
            ChannelList.Focus();
            return;
        }
        if (ChannelList.SelectedItem is null)
            ChannelList.SelectedIndex = 0;
        ChannelList.ScrollIntoView(ChannelList.SelectedItem!);
        ChannelList.UpdateLayout();
        if (ChannelList.ItemContainerGenerator.ContainerFromItem(ChannelList.SelectedItem!) is ListBoxItem container)
            container.Focus();
        else
            ChannelList.Focus();
    }

    private void FocusGuide()
    {
        if (_isFullScreen)
            ToggleFullScreen();
        if (GuideList.Items.Count == 0)
        {
            Announce(_vm.GuideEmptyMessage);
            return;
        }
        if (GuideList.SelectedItem is null)
            GuideList.SelectedIndex = 0;
        GuideList.ScrollIntoView(GuideList.SelectedItem!);
        GuideList.UpdateLayout();
        if (GuideList.ItemContainerGenerator.ContainerFromItem(GuideList.SelectedItem!) is ListBoxItem container)
            container.Focus();
        else
            GuideList.Focus();
    }

    private void FocusCategories()
    {
        if (_isFullScreen)
            ToggleFullScreen();
        var selected = _vm.SelectedCategory;
        if (selected is not null && FindTreeItem(CategoryTree, selected) is TreeViewItem item)
        {
            item.BringIntoView();
            item.Focus();
            return;
        }
        CategoryTree.Focus();
    }

    private static TreeViewItem? FindTreeItem(ItemsControl parent, CategoryNode target)
    {
        // Abre o caminho até o item, de cima para baixo, para que ele seja criado na tela.
        var path = new Stack<CategoryNode>();
        for (var n = target; n is not null; n = n.Parent)
            path.Push(n);

        ItemsControl current = parent;
        TreeViewItem? found = null;
        while (path.Count > 0)
        {
            var node = path.Pop();
            current.UpdateLayout();
            if (current.ItemContainerGenerator.ContainerFromItem(node) is not TreeViewItem tvi)
            {
                if (current is TreeViewItem ownerItem)
                    return ownerItem;
                return null;
            }
            if (path.Count > 0)
                tvi.IsExpanded = true;
            found = tvi;
            current = tvi;
        }
        return found;
    }

    // ---------- Tela cheia ----------

    private void VideoOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleFullScreen();
            Activate();
            e.Handled = true;
        }
    }

    private void ToggleFullScreen()
    {
        var hide = !_isFullScreen;
        var visibility = hide ? Visibility.Collapsed : Visibility.Visible;

        if (hide)
        {
            _savedState = WindowState;
            _savedStyle = WindowStyle;
            _savedResize = ResizeMode;
            _savedCategoriesWidth = CategoriesColumn.Width;
            _savedChannelsWidth = ChannelsColumn.Width;
            _savedGuideHeight = GuideRow.Height;
            _savedCategoriesMin = CategoriesColumn.MinWidth;
            _savedChannelsMin = ChannelsColumn.MinWidth;
            _savedGuideMin = GuideRow.MinHeight;

            CategoriesColumn.MinWidth = ChannelsColumn.MinWidth = 0;
            CategoriesColumn.Width = ChannelsColumn.Width = new GridLength(0);
            Splitter1Column.Width = Splitter2Column.Width = new GridLength(0);
            GuideRow.MinHeight = 0;
            GuideRow.Height = new GridLength(0);
            GuideSplitterRow.Height = new GridLength(0);
            ContentGrid.Margin = new Thickness(0);

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            if (WindowState == WindowState.Maximized)
                WindowState = WindowState.Normal;
            WindowState = WindowState.Maximized;
        }
        else
        {
            CategoriesColumn.Width = _savedCategoriesWidth;
            ChannelsColumn.Width = _savedChannelsWidth;
            CategoriesColumn.MinWidth = _savedCategoriesMin;
            ChannelsColumn.MinWidth = _savedChannelsMin;
            Splitter1Column.Width = Splitter2Column.Width = new GridLength(6);
            GuideRow.Height = _savedGuideHeight;
            GuideRow.MinHeight = _savedGuideMin;
            GuideSplitterRow.Height = new GridLength(6);
            ContentGrid.Margin = new Thickness(6);

            WindowStyle = _savedStyle;
            ResizeMode = _savedResize;
            WindowState = WindowState.Normal;
            WindowState = _savedState;
        }

        MainMenu.Visibility = visibility;
        StatusArea.Visibility = visibility;
        CategoriesPanel.Visibility = visibility;
        ChannelsPanel.Visibility = visibility;
        Splitter1.Visibility = visibility;
        Splitter2.Visibility = visibility;
        NowPlayingPanel.Visibility = visibility;
        ControlsPanel.Visibility = visibility;
        GuideSplitter.Visibility = visibility;
        GuidePanel.Visibility = visibility;

        _isFullScreen = hide;
        if (hide)
        {
            Keyboard.Focus(this);
            Announce("Tela cheia. Pressione Esc para sair.");
        }
        else
        {
            Announce("Tela cheia desativada.");
        }
    }

    // ---------- Lista: configuração e arquivos ----------

    private async Task ShowSourceDialogAsync()
    {
        if (_isFullScreen)
            ToggleFullScreen();
        var dialog = new SourceWindow(_vm.Settings) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Result is not null)
        {
            await _vm.ApplySettingsAsync(dialog.Result);
            FocusChannels();
        }
    }

    private async Task OpenFileAsync()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Abrir arquivo de lista",
            Filter = "Listas de canais (*.m3u; *.m3u8)|*.m3u;*.m3u8|Todos os arquivos (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dlg.ShowDialog(this) == true)
            await UseFileAsync(dlg.FileName);
    }

    private async Task UseFileAsync(string path)
    {
        var settings = CloneSettings(_vm.Settings);
        settings.Source.Kind = SourceKind.M3uFile;
        settings.Source.M3uFilePath = path;
        await _vm.ApplySettingsAsync(settings);
    }

    private static AppSettings CloneSettings(AppSettings s)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(s);
        return System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json)!;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = GetDroppedPlaylist(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        var file = GetDroppedPlaylist(e);
        if (file is not null)
        {
            e.Handled = true;
            await UseFileAsync(file);
        }
    }

    private static string? GetDroppedPlaylist(DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files)
            return null;
        return files.FirstOrDefault(f =>
            f.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase) ||
            f.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase));
    }

    // ---------- Outros ----------

    private void ShowAbout()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        var text = $"Win TV\nVersão {version?.ToString(3)}\n\n" +
                   "Reprodutor de listas IPTV com guia de programação.\n" +
                   "A reprodução de vídeo usa o VLC (LibVLC), distribuído sob a licença LGPL.";
        MessageBox.Show(this, text, "Sobre o Win TV", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Announce(string message) => _vm.Announce(message);

    /// <summary>Faz o leitor de tela ler a mensagem da barra de status.</summary>
    private void RaiseLiveRegion(string _)
    {
        Dispatcher.BeginInvoke(() =>
        {
            var peer = UIElementAutomationPeer.FromElement(Announcer) ?? UIElementAutomationPeer.CreatePeerForElement(Announcer);
            peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }, DispatcherPriority.Background);
    }
}
