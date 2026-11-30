using System.Text.Json;
using System.Text.Json.Serialization;

namespace NeutrinoUI;

public sealed class ConnectionSettings
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 80;
    public bool UseHttps { get; set; }
    public string User { get; set; } = "";
    public string Password { get; set; } = "";   // Hinweis: wird im Klartext gespeichert
    public string LastBouquet { get; set; } = "";
    public string LastChannel { get; set; } = "";      // zuletzt benutzter Sender (Fallback beim Start)
    public bool PlayVideo { get; set; } = true;       // Videobild per Stream (LibVLC)
    public bool UsePlaylist { get; set; } = true;      // Stream-URL aus /web/stream.m3u des Web-Interfaces
    public int StreamPort { get; set; } = 8001;        // Fallback, wenn die Playlist nicht geladen werden kann
    public bool ZapReceiver { get; set; }              // Receiver beim Umschalten mitschalten
    public List<string> Favorites { get; set; } = new();
    public Dictionary<string, string> BouquetLast { get; set; } = new();   // Bouquet-Referenz → zuletzt gewählter Sender darin
    public string VideoBackend { get; set; } = "";       // "" = LibVLC, "mpv" = libmpv (Prototyp, nur Desktop)
    public string AudioOutput { get; set; } = "";        // nur Android: LibVLC-Audioausgabe ("", "opensles", "audiotrack"); leer = Standard
    public string Language { get; set; } = "";         // Anzeigesprache (Code, z. B. "de"); leer = Sprache des Betriebssystems
    public bool ShowClock { get; set; } = true;        // Uhr oben rechts anzeigen
    public bool ShowRemaining { get; set; } = true;    // Restlaufzeit als 3. Zeile beim Hover über dem TV-Bild
        public int Transparency { get; set; } = 1;
    public int ChannelListTimeout { get; set; } = 1;
    public int? WindowX { get; set; }
    public int? WindowY { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool WindowFullScreen { get; set; }

    [JsonIgnore] public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);

    public static string FilePath => AppPaths.SettingsFile;

    public ConnectionSettings Clone() => (ConnectionSettings)MemberwiseClone();

    public static ConnectionSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<ConnectionSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { /* defekte Datei ignorieren */ }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(FilePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch { /* Speichern ist optional */ }
    }
}
