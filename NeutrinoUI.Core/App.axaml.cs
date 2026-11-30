using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace NeutrinoUI;

public partial class App : Application
{
    /// <summary>Desktop: erzeugt das Hauptfenster (wird von NeutrinoUI.Desktop gesetzt).</summary>
    public static Func<Window>? MainWindowFactory { get; set; }

    /// <summary>Android (Einzelansicht): erzeugt die Hauptansicht (wird von NeutrinoUI.Android gesetzt).</summary>
    public static Func<Control>? MainViewFactory { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // Fehler aus Layout-/Render-Durchläufen landen im Log (ändert das Verhalten nicht)
        Dispatcher.UIThread.UnhandledException += (_, e) => AppLog.Write(e.Exception);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (MainWindowFactory != null) desktop.MainWindow = MainWindowFactory();
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            if (MainViewFactory != null) single.MainView = MainViewFactory();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
