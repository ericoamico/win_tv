using System.Windows.Input;

namespace WinTv;

public static class AppCommands
{
    private static RoutedUICommand Make(string text, string name, params InputGesture[] gestures) =>
        new(text, name, typeof(AppCommands), new InputGestureCollection(gestures));

    public static readonly RoutedUICommand ConfigureSource =
        Make("_Configurar lista…", nameof(ConfigureSource), new KeyGesture(Key.O, ModifierKeys.Control));

    public static readonly RoutedUICommand OpenFile =
        Make("_Abrir arquivo de lista…", nameof(OpenFile), new KeyGesture(Key.O, ModifierKeys.Control | ModifierKeys.Shift));

    public static readonly RoutedUICommand RefreshPlaylist =
        Make("Atualizar _lista", nameof(RefreshPlaylist), new KeyGesture(Key.F5));

    public static readonly RoutedUICommand RefreshEpg =
        Make("Atualizar _guia de programação", nameof(RefreshEpg), new KeyGesture(Key.F5, ModifierKeys.Control));

    public static readonly RoutedUICommand Exit = Make("_Sair", nameof(Exit));

    public static readonly RoutedUICommand PlaySelected =
        Make("_Assistir canal selecionado", nameof(PlaySelected));

    public static readonly RoutedUICommand TogglePause =
        Make("_Pausar ou continuar", nameof(TogglePause), new KeyGesture(Key.P, ModifierKeys.Control));

    public static readonly RoutedUICommand Stop =
        Make("Pa_rar", nameof(Stop), new KeyGesture(Key.S, ModifierKeys.Control));

    public static readonly RoutedUICommand NextChannel =
        Make("Próximo ca_nal", nameof(NextChannel), new KeyGesture(Key.PageDown, ModifierKeys.Control));

    public static readonly RoutedUICommand PreviousChannel =
        Make("Canal an_terior", nameof(PreviousChannel), new KeyGesture(Key.PageUp, ModifierKeys.Control));

    public static readonly RoutedUICommand ToggleMute =
        Make("Sem so_m", nameof(ToggleMute), new KeyGesture(Key.M, ModifierKeys.Control));

    public static readonly RoutedUICommand VolumeUp =
        Make("A_umentar volume", nameof(VolumeUp), new KeyGesture(Key.Up, ModifierKeys.Control));

    public static readonly RoutedUICommand VolumeDown =
        Make("_Diminuir volume", nameof(VolumeDown), new KeyGesture(Key.Down, ModifierKeys.Control));

    public static readonly RoutedUICommand ToggleFullScreen =
        Make("_Tela cheia", nameof(ToggleFullScreen), new KeyGesture(Key.F11));

    public static readonly RoutedUICommand WhatsOn =
        Make("O que está _passando agora", nameof(WhatsOn), new KeyGesture(Key.I, ModifierKeys.Control));

    public static readonly RoutedUICommand FocusSearch =
        Make("_Buscar canal", nameof(FocusSearch), new KeyGesture(Key.F, ModifierKeys.Control));

    public static readonly RoutedUICommand FocusCategories =
        Make("Ir para _categorias", nameof(FocusCategories), new KeyGesture(Key.D1, ModifierKeys.Control));

    public static readonly RoutedUICommand FocusChannels =
        Make("Ir para lista de ca_nais", nameof(FocusChannels), new KeyGesture(Key.D2, ModifierKeys.Control));

    public static readonly RoutedUICommand FocusGuide =
        Make("Ir para _guia de programação", nameof(FocusGuide), new KeyGesture(Key.D3, ModifierKeys.Control));

    public static readonly RoutedUICommand FocusPlayer =
        Make("Ir para controles do _player", nameof(FocusPlayer), new KeyGesture(Key.D4, ModifierKeys.Control));

    public static readonly RoutedUICommand Shortcuts =
        Make("_Atalhos de teclado", nameof(Shortcuts), new KeyGesture(Key.F1));

    public static readonly RoutedUICommand OpenDataFolder =
        Make("Abrir pasta de _configurações e registro", nameof(OpenDataFolder));

    public static readonly RoutedUICommand About = Make("_Sobre o Win TV", nameof(About));

    /// <summary>Comandos cujos atalhos funcionam em qualquer parte da janela.</summary>
    public static readonly RoutedUICommand[] Global =
    {
        ConfigureSource, OpenFile, RefreshPlaylist, RefreshEpg, TogglePause, Stop, NextChannel, PreviousChannel,
        ToggleMute, VolumeUp, VolumeDown, ToggleFullScreen, WhatsOn, FocusSearch, FocusCategories, FocusChannels,
        FocusGuide, FocusPlayer, Shortcuts,
    };
}
