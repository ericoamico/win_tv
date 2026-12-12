using System.Windows;
using System.Windows.Controls;

namespace WinTv.Views;

/// <summary>Lista de atalhos de teclado em um texto que pode ser lido linha a linha.</summary>
public sealed class ShortcutsWindow : Window
{
    private const string Text =
        "Navegação\n" +
        "Ctrl+1: ir para as categorias\n" +
        "Ctrl+2: ir para a lista de canais\n" +
        "Ctrl+3: ir para o guia de programação\n" +
        "Ctrl+4: ir para os controles do player\n" +
        "Ctrl+F: buscar canal\n" +
        "Enter na lista de canais: assistir o canal selecionado\n" +
        "Enter em uma série: mostrar os episódios\n" +
        "Backspace na lista de episódios: voltar\n" +
        "\n" +
        "Reprodução\n" +
        "Ctrl+P: pausar ou continuar\n" +
        "Ctrl+S: parar\n" +
        "Ctrl+Page Down: próximo canal\n" +
        "Ctrl+Page Up: canal anterior\n" +
        "Ctrl+Seta para cima: aumentar o volume\n" +
        "Ctrl+Seta para baixo: diminuir o volume\n" +
        "Ctrl+M: ativar ou desativar o som\n" +
        "F11 ou clique duplo no vídeo: tela cheia\n" +
        "Esc: sair da tela cheia\n" +
        "Ctrl+I: ouvir o que está passando agora e o próximo programa\n" +
        "\n" +
        "Lista\n" +
        "Ctrl+O: configurar a lista\n" +
        "Ctrl+Shift+O: abrir um arquivo de lista\n" +
        "F5: atualizar a lista de canais\n" +
        "Ctrl+F5: atualizar o guia de programação\n" +
        "F1: mostrar esta ajuda";

    public ShortcutsWindow()
    {
        Title = "Atalhos de teclado";
        Width = 520;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var box = new TextBox
        {
            Text = Text,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(6),
            IsReadOnlyCaretVisible = true,
        };
        System.Windows.Automation.AutomationProperties.SetName(box, "Atalhos de teclado");

        var close = new Button
        {
            Content = "_Fechar",
            IsCancel = true,
            IsDefault = true,
            Padding = new Thickness(16, 4, 16, 4),
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0),
        };
        close.Click += (_, _) => Close();

        var panel = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(close, Dock.Bottom);
        panel.Children.Add(close);
        panel.Children.Add(box);
        Content = panel;

        Loaded += (_, _) => box.Focus();
    }
}
