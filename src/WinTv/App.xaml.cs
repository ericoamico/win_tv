using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using WinTv.Views;

namespace WinTv;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        var culture = CultureInfo.GetCultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));

        DispatcherUnhandledException += OnUnhandledException;
        base.OnStartup(e);

        var fileArg = e.Args.FirstOrDefault(a => File.Exists(a));
        var window = new MainWindow(fileArg);
        MainWindow = window;
        window.Show();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        MessageBox.Show(MainWindow,
            "Ocorreu um problema inesperado. Se ele se repetir, feche e abra o programa novamente.",
            "Win TV", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
