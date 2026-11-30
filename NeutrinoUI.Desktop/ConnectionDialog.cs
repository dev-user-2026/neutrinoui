using Avalonia.Controls;
using Avalonia.Media;

namespace NeutrinoUI;

public sealed class ConnectionDialog : Window
{
    public ConnectionDialog(ConnectionSettings settings)
    {
        Width = 460;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = SolidColorBrush.Parse("#FF162036");
        Foreground = Brushes.White;

        var view = new ConnectionView(settings);
        view.Finished += result => Close(result);
        DialogChrome.Apply(this, "Enigma2-Receiver (OpenWebif)", view);
        Opened += (_, _) => view.FocusHost();
    }
}