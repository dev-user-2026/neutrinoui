using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NeutrinoUI;

/// <summary>Eingabe der Verbindungsdaten; im Desktop-Dialog (ConnectionDialog) und auf Android als Panel (MobileMainView).</summary>
public partial class ConnectionView : UserControl
{
    readonly ConnectionSettings _settings;

    /// <summary>Ergebnis: die neuen Einstellungen oder <c>null</c> bei Abbruch.</summary>
    public event Action<ConnectionSettings?>? Finished;

    public ConnectionView() : this(new ConnectionSettings()) { }

    public ConnectionView(ConnectionSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        HostBox.Text = settings.Host;
        PortBox.Text = settings.Port.ToString();
        HttpsBox.IsChecked = settings.UseHttps;
        UserBox.Text = settings.User;
        PassBox.Text = settings.Password;
        PlayVideoBox.IsChecked = settings.PlayVideo;
        PlaylistBox.IsChecked = settings.UsePlaylist;
        StreamPortBox.Text = settings.StreamPort.ToString();
        ZapReceiverBox.IsChecked = settings.ZapReceiver;
    }

    public void FocusHost() => HostBox.Focus();

    /// <summary>Abbrechen (z. B. Zurück-Taste auf Android).</summary>
    public void RaiseCancel() => Finished?.Invoke(null);

    void OnCancel(object? sender, RoutedEventArgs e) => Finished?.Invoke(null);

    void OnConnect(object? sender, RoutedEventArgs e)
    {
        var host = (HostBox.Text ?? "").Trim();
        foreach (var prefix in new[] { "http://", "https://" })
            if (host.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) host = host[prefix.Length..];
        host = host.TrimEnd('/');

        var portText = (PortBox.Text ?? "").Trim();
        int colon = host.LastIndexOf(':');
        if (colon > 0 && host.IndexOf(':') == colon)        // "host:port" eingegeben
        {
            portText = host[(colon + 1)..];
            host = host[..colon];
        }

        if (host.Length == 0) { ShowError(Loc.T("conn_err_host")); return; }
        if (!int.TryParse(portText, out var port) || port is < 1 or > 65535)
        { ShowError(Loc.T("conn_err_port")); return; }

        if (!int.TryParse((StreamPortBox.Text ?? "").Trim(), out var streamPort) || streamPort is < 1 or > 65535)
        { ShowError(Loc.T("conn_err_streamport")); return; }

        _settings.StreamPort = streamPort;
        _settings.PlayVideo = PlayVideoBox.IsChecked == true;
        _settings.UsePlaylist = PlaylistBox.IsChecked == true;
        _settings.ZapReceiver = ZapReceiverBox.IsChecked == true;
        _settings.Host = host;
        _settings.Port = port;
        _settings.UseHttps = HttpsBox.IsChecked == true;
        _settings.User = (UserBox.Text ?? "").Trim();
        _settings.Password = PassBox.Text ?? "";
        Finished?.Invoke(_settings);
    }

    void ShowError(string text)
    {
        ErrorText.Text = text;
        ErrorText.IsVisible = true;
    }
}
