using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using LibVLCSharp.Avalonia;

namespace NeutrinoUI;

public partial class MainWindow : Window
{
    readonly MainViewModel _vm = new();
    OverlayWindow? _overlay;
    // Unter Linux/X11 übernimmt der Fenstermanager Position/Größe des Overlays oft erst nach dem Anzeigen
    // (und das Hauptfenster meldet seine Position erst nach dem ersten Verschieben richtig):
    // deshalb wird das Overlay nach dem Start einige Sekunden lang nachsynchronisiert.
    readonly DispatcherTimer _syncTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly DispatcherTimer _winSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    int _syncTicks;
    bool _restoringWindow;

    public MainWindow()
    {
                InitializeComponent();
        Title = $"Neutrino – Enigma2 {AppInfo.Version}";
        DataContext = _vm;
        _restoringWindow = true; RestoreWindowPlacement();
        _winSaveTimer.Tick += (_, _) => { _winSaveTimer.Stop(); SaveWindowPlacement(); };

        _vm.ExitRequested += () => Close();
        _vm.AddLanguageRequested += async () =>
        {
            _vm.ModalDialogOpen = true;
            _overlay?.Hide();
            try
            {
                var lang = await LanguageAddDialog.ShowAsync(this);
                if (lang != null) { _vm.Settings.Language = lang.Iso2; _vm.Settings.Save(); Loc.SetLanguage(lang.Iso2); }
            }
            finally
            {
                _vm.ModalDialogOpen = false;
                Activate();
                if (_overlay != null) { _overlay.Show(this); SyncOverlay(true); } Activate(); Focus();
                _vm.ReopenMainMenu();
            }
        };
        _vm.ConnectionDialogRequested += async settings =>
        {
            // Overlay ausblenden, sonst könnte es den modalen Dialog verdecken
            _vm.ModalDialogOpen = true;
            _overlay?.Hide();
            var dialog = new ConnectionDialog(settings, fromMenu: _vm.OpenedFromMenu);
            var result = await dialog.ShowDialog<ConnectionSettings?>(this);
            _vm.ModalDialogOpen = false;
            if (_overlay != null) { _overlay.Show(this); SyncOverlay(force: true); } Activate(); Focus();
            if (result != null) await _vm.ApplySettingsAsync(result);
        };

        AddHandler(InputElement.KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        // Klicks, die im Hauptfenster statt im Overlay ankommen (z. B. Debian/X11, wenn das Overlay keine
        // Mauseingaben bekommt): dieselben Aktionen wie im Overlay – Klick = Kanalliste, Doppelklick = Vollbild,
        // Rechtsklick = Info/EPG, Mittelklick = Menü (jeweils im TV-Bild)
        PointerPressed += (_, e) =>
        {
            if (_vm.ModalDialogOpen || e.Source is TextBox) return;
            if (_vm.Mode == UiMode.Menu || _vm.FavMoveMode) { e.Handled = true; return; }
            if (_vm.Mode != UiMode.Tv)
            {
                if (e.GetCurrentPoint(this).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
                    _vm.CloseCurrentView();
                e.Handled = true;
                return;
            }
            _vm.NotifyMouseActivity();
            var kind = e.GetCurrentPoint(this).Properties.PointerUpdateKind;

            if (kind == PointerUpdateKind.MiddleButtonPressed) _vm.ToggleMenu();
            else if (kind == PointerUpdateKind.LeftButtonPressed) _overlay?.BackgroundLeftClick(e.ClickCount);
            else if (kind == PointerUpdateKind.RightButtonPressed) _overlay?.RightClick();
            else return;

            e.Handled = true;
        };
        PointerMoved += (_, _) => _vm.NotifyMouseActivity();
                PropertyChanged += (_, e) =>
        {
            if (e.Property == BoundsProperty && Bounds.Height > 100)
            {
                _vm.ViewportHeight = Bounds.Height;
                ScheduleWindowSave();
            }
            if (e.Property == WindowStateProperty)
            {
                bool expanded = WindowState is WindowState.FullScreen or WindowState.Maximized;
                _vm.IsFullScreen = expanded;
                _overlay?.SetFullscreen(expanded);
                if (!_restoringWindow)
                {
                    _vm.Settings.WindowFullScreen = WindowState == WindowState.FullScreen;
                    SaveWindowPlacement();
                }
                Dispatcher.UIThread.Post(() => SyncOverlay(force: true), DispatcherPriority.Background);
            }
        };
        PointerWheelChanged += (_, e) =>
        {
            _vm.WheelVolume(e.Delta.Y);   // Ereignisse im Hauptfenster liegen außerhalb der Oberfläche
            e.Handled = true;
        };
        PositionChanged += (_, _) => { SyncOverlay(); ScheduleWindowSave(); };
        Activated += (_, _) => SyncOverlay();
        RootGrid.LayoutUpdated += (_, _) => SyncOverlay();

                        Opened += async (_, _) =>
        {
            RestoreWindowPlacement();
            AttachVideo();
            ShowOverlay();
            if (_vm.Settings.WindowFullScreen)
                WindowState = WindowState.FullScreen;
            _restoringWindow = false;
            SyncOverlay(force: true);
            Focus();
            await _vm.StartAsync();
        };
        Closing += (_, _) => { _winSaveTimer.Stop(); SaveWindowPlacement(); };
        Closed += (_, _) => _vm.Dispose();
    }

    /// <summary>Legt den VideoView an; bei einem Fehler läuft die App ohne Videobild weiter (error.log).</summary>
    void AttachVideo()
    {
        var player = _vm.MediaPlayer;
        if (player == null) return;          // Video-Player nicht verfügbar

        VideoView? view = null;
        try
        {
            view = new VideoView { MediaPlayer = player };
            RootGrid.Children.Add(view);
        }
        catch (Exception ex)
        {
            AppLog.Write(ex);
            try { if (view != null) RootGrid.Children.Remove(view); }
            catch (Exception ex2) { AppLog.Write(ex2); }
            _vm.DisableVideo($"{ex.GetBaseException().Message} ({Loc.T("see_log", AppLog.FilePath)})");
        }
    }

    void ShowOverlay()
    {
        _overlay = new OverlayWindow(_vm);
        _overlay.AddHandler(InputElement.KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        _overlay.ToggleFullscreenRequested += ToggleFullscreen;
        _overlay.Opened += (_, _) => SyncOverlay(force: true);   // erst jetzt ist das Fenster beim Fenstermanager angemeldet

        _syncTimer.Tick += (_, _) =>
        {
            SyncOverlay();
            if (!OperatingSystem.IsLinux() && ++_syncTicks >= 20) _syncTimer.Stop();   // Windows: ca. 5 s; Linux: dauerhaft
        };

        SyncOverlay(force: true);
        _overlay.Show(this);
        SyncOverlay(force: true);
        _overlay.SetFullscreen(WindowState == WindowState.FullScreen);

        _syncTicks = 0;
        _syncTimer.Start();
    }

    /// <summary>Hält das Overlay-Fenster deckungsgleich über dem Videobereich.</summary>
    void SyncOverlay(bool force = false)
    {
        if (_overlay == null) return;

        var size = RootGrid.Bounds.Size;
        if (size.Width < 1 || size.Height < 1) return;

        // Unter X11 (Cinnamon/Muffin) ist die von Avalonia gemeldete Fensterposition bis zum ersten Verschieben
        // oft veraltet -> echte Position direkt vom X-Server lesen
        PixelPoint origin;
        if (!TryGetX11Origin(out origin))
            origin = RootGrid.PointToScreen(new Point(0, 0));

        // Mit dem tatsächlichen Zustand des Overlays vergleichen, nicht mit dem zuletzt gesetzten Wert:
        // ein vom Fenstermanager ignorierter Wert würde sonst nie erneut gesetzt.
        var pos = _overlay.Position;
        if (force || Math.Abs(pos.X - origin.X) > 1 || Math.Abs(pos.Y - origin.Y) > 1)
            _overlay.Position = origin;

        var client = _overlay.ClientSize;
        if (force || Math.Abs(client.Width - size.Width) > 1 || Math.Abs(client.Height - size.Height) > 1)
        {
            _overlay.Width = size.Width;
            _overlay.Height = size.Height;
        }
    }

    bool TryGetX11Origin(out PixelPoint origin)
    {
        origin = default;
        if (!OperatingSystem.IsLinux()) return false;

        var handle = TryGetPlatformHandle();
        return handle != null && handle.HandleDescriptor == "XID"
            && X11Native.TryGetClientOrigin(handle.Handle, out origin);
    }

        void RestoreWindowPlacement()
    {
        var s = _vm.Settings;
        if (s.WindowWidth is >= 800 and <= 7680) Width = s.WindowWidth.Value;
        if (s.WindowHeight is >= 500 and <= 4320) Height = s.WindowHeight.Value;
        if (s.WindowX is { } x && s.WindowY is { } y)
        {
            var pt = new PixelPoint(x + 40, y + 40);
            if (Screens.All.Any(sc => sc.WorkingArea.Contains(pt) || sc.Bounds.Contains(pt)))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Position = new PixelPoint(x, y);
            }
        }
    }

    void ScheduleWindowSave()
    {
        if (_restoringWindow || !IsVisible) return;
        _winSaveTimer.Stop();
        _winSaveTimer.Start();
    }

    void SaveWindowPlacement()
    {
        if (_restoringWindow) return;
        var s = _vm.Settings;
        if (WindowState == WindowState.Normal)
        {
            s.WindowX = Position.X;
            s.WindowY = Position.Y;
            if (ClientSize.Width >= 800) s.WindowWidth = ClientSize.Width;
            if (ClientSize.Height >= 500) s.WindowHeight = ClientSize.Height;
        }
        s.WindowFullScreen = WindowState == WindowState.FullScreen;
        s.Save();
    }

    void ToggleFullscreen() =>
        WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;

    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled) return;
        if (e.Key == Key.F12)
        {
            SnapshotHelper.SaveSnapshot(RootGrid, _overlay is { IsVisible: true, Content: Visual v } ? v : null);
            e.Handled = true;
            return;
        }
        if (_vm.ModalDialogOpen || e.Source is TextBox) return;
        if (e.Key == Key.F11)
            ToggleFullscreen();
        else
            _vm.OnKey(e.Key, e.KeyModifiers);
        e.Handled = true;
    }
}
