using System.Windows;
using System.Windows.Automation.Peers;
using Microsoft.Win32;
using WinTv.Models;
using WinTv.Services;

namespace WinTv.Views;

public partial class SourceWindow : Window
{
    private readonly AppSettings _original;
    private CancellationTokenSource? _testCts;

    public AppSettings? Result { get; private set; }

    public SourceWindow(AppSettings current)
    {
        InitializeComponent();
        _original = current;

        var s = current.Source;
        ServerBox.Text = s.ServerUrl;
        UserBox.Text = s.Username;
        PasswordBox.Password = SettingsService.Unprotect(s.ProtectedPassword);
        M3uUrlBox.Text = s.M3uUrl;
        FileBox.Text = s.M3uFilePath;
        EpgBox.Text = s.EpgUrl;
        UserAgentBox.Text = s.UserAgent;
        IncludeMoviesCheck.IsChecked = s.IncludeMovies;
        IncludeSeriesCheck.IsChecked = s.IncludeSeries;

        PlaylistIntervalCombo.ItemsSource = RefreshInterval.All;
        EpgIntervalCombo.ItemsSource = RefreshInterval.All;
        PlaylistIntervalCombo.SelectedItem = Closest(current.PlaylistRefreshMinutes);
        EpgIntervalCombo.SelectedItem = Closest(current.EpgRefreshMinutes);

        switch (s.Kind)
        {
            case SourceKind.M3uUrl: KindUrl.IsChecked = true; break;
            case SourceKind.M3uFile: KindFile.IsChecked = true; break;
            default: KindServer.IsChecked = true; break;
        }
        UpdatePanels();

        Loaded += (_, _) =>
        {
            if (KindServer.IsChecked == true && string.IsNullOrEmpty(ServerBox.Text))
                FullLinkBox.Focus();
            else
                (KindServer.IsChecked == true ? KindServer : KindUrl.IsChecked == true ? KindUrl : KindFile).Focus();
        };
        Closed += (_, _) => _testCts?.Cancel();
    }

    private static RefreshInterval Closest(int minutes) =>
        RefreshInterval.All.OrderBy(i => Math.Abs(i.Minutes - minutes)).First();

    private SourceKind SelectedKind =>
        KindUrl.IsChecked == true ? SourceKind.M3uUrl :
        KindFile.IsChecked == true ? SourceKind.M3uFile : SourceKind.Server;

    private void Kind_Checked(object sender, RoutedEventArgs e) => UpdatePanels();

    private void UpdatePanels()
    {
        if (ServerGroup is null)
            return;
        var kind = SelectedKind;
        ServerGroup.Visibility = kind == SourceKind.Server ? Visibility.Visible : Visibility.Collapsed;
        UrlGroup.Visibility = kind == SourceKind.M3uUrl ? Visibility.Visible : Visibility.Collapsed;
        FileGroup.Visibility = kind == SourceKind.M3uFile ? Visibility.Visible : Visibility.Collapsed;
        LinkGroup.Visibility = kind == SourceKind.M3uFile ? Visibility.Collapsed : Visibility.Visible;
    }

    private string Password => ShowPasswordCheck.IsChecked == true ? PasswordVisibleBox.Text : PasswordBox.Password;

    private void ShowPassword_Changed(object sender, RoutedEventArgs e)
    {
        if (ShowPasswordCheck.IsChecked == true)
        {
            PasswordVisibleBox.Text = PasswordBox.Password;
            PasswordVisibleBox.Visibility = Visibility.Visible;
            PasswordBox.Visibility = Visibility.Collapsed;
        }
        else
        {
            PasswordBox.Password = PasswordVisibleBox.Text;
            PasswordBox.Visibility = Visibility.Visible;
            PasswordVisibleBox.Visibility = Visibility.Collapsed;
        }
    }

    private void FillFromLink_Click(object sender, RoutedEventArgs e)
    {
        var link = FullLinkBox.Text.Trim();
        if (link.Length == 0)
        {
            ShowResult("Cole o link completo no campo antes de preencher.");
            FullLinkBox.Focus();
            return;
        }

        var looksLikeM3u = link.Contains(".m3u", StringComparison.OrdinalIgnoreCase) &&
                           !link.Contains("username=", StringComparison.OrdinalIgnoreCase);
        if (!looksLikeM3u && XtreamCredentials.TryParseText(link, out var cred, out var serverOnly) && cred is not null)
        {
            KindServer.IsChecked = true;
            ServerBox.Text = cred.Server;
            if (!serverOnly)
            {
                UserBox.Text = cred.Username;
                PasswordBox.Password = cred.Password;
                PasswordVisibleBox.Text = cred.Password;
            }

            if (UserBox.Text.Length == 0)
            {
                ShowResult("Endereço do servidor preenchido. Agora informe o usuário e a senha.");
                UserBox.Focus();
            }
            else if (Password.Length == 0)
            {
                ShowResult("Servidor e usuário preenchidos. Agora informe a senha.");
                (ShowPasswordCheck.IsChecked == true ? (UIElement)PasswordVisibleBox : PasswordBox).Focus();
            }
            else
            {
                ShowResult("Servidor, usuário e senha preenchidos. Clique em Testar conexão para conferir.");
                TestButton.Focus();
            }
        }
        else if (Uri.TryCreate(link.Trim(), UriKind.Absolute, out var uri) &&
                 (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            KindUrl.IsChecked = true;
            M3uUrlBox.Text = link;
            ShowResult("O link foi reconhecido como uma lista M3U.");
            M3uUrlBox.Focus();
        }
        else
        {
            ShowResult("Não foi possível reconhecer esse link. Verifique se ele foi copiado por completo.");
            FullLinkBox.Focus();
        }
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Escolher arquivo de lista",
            Filter = "Listas de canais (*.m3u; *.m3u8)|*.m3u;*.m3u8|Todos os arquivos (*.*)|*.*",
            CheckFileExists = true,
        };
        if (dlg.ShowDialog(this) == true)
            FileBox.Text = dlg.FileName;
    }

    /// <summary>Monta as configurações a partir do formulário, validando os campos obrigatórios.</summary>
    private AppSettings? BuildSettings()
    {
        var kind = SelectedKind;
        var source = _original.Source.Clone();
        source.Kind = kind;
        source.ServerUrl = XtreamCredentials.NormalizeServer(ServerBox.Text);
        source.Username = XtreamCredentials.Clean(UserBox.Text);
        source.ProtectedPassword = SettingsService.Protect(XtreamCredentials.Clean(Password));
        source.M3uUrl = XtreamCredentials.Clean(M3uUrlBox.Text);
        source.M3uFilePath = FileBox.Text.Trim();
        source.EpgUrl = XtreamCredentials.Clean(EpgBox.Text);
        source.UserAgent = UserAgentBox.Text.Trim();
        source.IncludeMovies = IncludeMoviesCheck.IsChecked == true;
        source.IncludeSeries = IncludeSeriesCheck.IsChecked == true;

        switch (kind)
        {
            case SourceKind.Server:
                if (source.ServerUrl.Length == 0)
                    return Invalid("Informe o endereço do servidor.", ServerBox);
                if (!Uri.TryCreate(source.ServerUrl, UriKind.Absolute, out _))
                    return Invalid("O endereço do servidor não é válido. Exemplo: http://servidor.com:8080", ServerBox);
                if (source.Username.Length == 0)
                    return Invalid("Informe o usuário.", UserBox);
                break;
            case SourceKind.M3uUrl:
                if (!Uri.TryCreate(source.M3uUrl, UriKind.Absolute, out var u) ||
                    (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps))
                    return Invalid("Informe um endereço de lista válido, começando com http:// ou https://.", M3uUrlBox);
                break;
            case SourceKind.M3uFile:
                if (source.M3uFilePath.Length == 0 || !File.Exists(source.M3uFilePath))
                    return Invalid("Escolha um arquivo de lista existente.", FileBox);
                break;
        }

        if (source.EpgUrl.Length > 0 && !Http.IsLocalFile(source.EpgUrl) &&
            !Uri.TryCreate(source.EpgUrl, UriKind.Absolute, out _))
            return Invalid("O endereço do guia de programação não é válido.", EpgBox);

        var settings = new AppSettings
        {
            Source = source,
            PlaylistRefreshMinutes = (PlaylistIntervalCombo.SelectedItem as RefreshInterval)?.Minutes ?? 360,
            EpgRefreshMinutes = (EpgIntervalCombo.SelectedItem as RefreshInterval)?.Minutes ?? 720,
            Volume = _original.Volume,
            Muted = _original.Muted,
            LastChannelKey = _original.LastChannelKey,
            LastCategoryPath = _original.LastCategoryPath,
            WindowWidth = _original.WindowWidth,
            WindowHeight = _original.WindowHeight,
            WindowMaximized = _original.WindowMaximized,
        };
        return settings;
    }

    private AppSettings? Invalid(string message, UIElement focus)
    {
        ShowResult(message);
        focus.Focus();
        return null;
    }

    private async void TestButton_Click(object sender, RoutedEventArgs e)
    {
        var settings = BuildSettings();
        if (settings is null)
            return;

        _testCts?.Cancel();
        var cts = _testCts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        TestButton.IsEnabled = false;
        ShowResult("Testando a conexão…");
        try
        {
            var playlist = await Task.Run(() => PlaylistLoader.LoadAsync(settings.Source, cts.Token));
            var count = playlist.Channels.Count;
            var where = string.Empty;
            if (playlist.ResolvedServer is { } resolved &&
                !string.Equals(resolved, settings.Source.ServerUrl, StringComparison.OrdinalIgnoreCase))
            {
                ServerBox.Text = resolved;
                where = $" O servidor respondeu em {resolved}, e o endereço foi corrigido.";
            }
            if (playlist.ResolvedUserAgent is { } ua && UserAgentBox.Text.Trim().Length == 0)
                UserAgentBox.Text = ua;
            ShowResult((count == 0
                ? "Conexão bem-sucedida, mas a lista está vazia."
                : $"Conexão bem-sucedida: {count:N0} itens encontrados.") + where);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            if (IsLoaded)
                ShowResult("O servidor demorou muito para responder.");
        }
        catch (Exception ex)
        {
            Log.Error("Testar conexão", ex);
            ShowResult(ErrorMessages.From(ex, "Falha na conexão"));
        }
        finally
        {
            TestButton.IsEnabled = true;
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        var settings = BuildSettings();
        if (settings is null)
            return;
        Result = settings;
        DialogResult = true;
    }

    private void ShowResult(string message)
    {
        ResultText.Text = message;
        var peer = UIElementAutomationPeer.FromElement(ResultText) ?? UIElementAutomationPeer.CreatePeerForElement(ResultText);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
