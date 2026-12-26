using Avalonia.Controls;
using Avalonia.Interactivity;

namespace WrAssistent.App.Ansichten;

public partial class StartfehlerAnsicht : UserControl
{
    public StartfehlerAnsicht() => InitializeComponent();

    public Action? NochmalsVersuchen { get; init; }

    public Action? Beenden { get; init; }

    private void Nochmals_Click(object? sender, RoutedEventArgs e) => NochmalsVersuchen?.Invoke();

    private void Beenden_Click(object? sender, RoutedEventArgs e) => Beenden?.Invoke();
}
