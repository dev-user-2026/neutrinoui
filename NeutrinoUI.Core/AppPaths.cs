namespace NeutrinoUI;

/// <summary>
/// Speicherort für Einstellungen, Log, Senderlisten-Kopie und zusätzliche Sprachdateien.
/// Standard: <c>%APPDATA%/NeutrinoUI</c> (Linux/macOS <c>~/.config/NeutrinoUI</c>). Android setzt beim Start den öffentlichen
/// Ordner <c>Documents/NeutrinoUI</c> (nach Freigabe des Speicherzugriffs), sonst einen Ordner im app-spezifischen externen
/// Speicher (<c>Android/data/&lt;App-ID&gt;/files/NeutrinoUI</c>).
/// </summary>
public static class AppPaths
{
    public static string DefaultDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NeutrinoUI");

    public static string DataDirectory { get; private set; } = DefaultDirectory;

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");
    public static string LogFile => Path.Combine(DataDirectory, "error.log");
    public static string CacheDirectory => Path.Combine(DataDirectory, "cache");
    public static string LanguagesDirectory => Path.Combine(DataDirectory, "Languages");

    /// <summary>
    /// Anderen Datenordner verwenden (vor dem ersten Zugriff auf Einstellungen/Sprachen aufrufen). Liegen im bisherigen
    /// Standardordner Daten und im neuen noch keine Einstellungen, werden sie einmalig kopiert.
    /// </summary>
    public static void UseDirectory(string directory, params string[] migrateFrom)
    {
        try
        {
            Directory.CreateDirectory(directory);
            if (!File.Exists(Path.Combine(directory, "settings.json")))
            {
                // erste Quelle mit Einstellungen: zusätzlich genannte Ordner, dann der Standardordner
                var source = migrateFrom.Append(DefaultDirectory)
                    .FirstOrDefault(d => !string.Equals(d, directory, StringComparison.Ordinal) && File.Exists(Path.Combine(d, "settings.json")));
                if (source != null) CopyDirectory(source, directory);
            }
            DataDirectory = directory;
        }
        catch (Exception ex)
        {
            // Zielordner nicht nutzbar: beim bisherigen Ordner bleiben
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    static void CopyDirectory(string from, string to)
    {
        foreach (var dir in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, dir)));
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file) == "error.log") continue;       // altes Log nicht mitnehmen
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)), overwrite: false);
        }
    }
}
