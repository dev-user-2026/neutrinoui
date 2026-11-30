namespace NeutrinoUI;

public static class AppLog
{
    public static string FilePath => AppPaths.LogFile;

    public static void Write(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.AppendAllText(FilePath, $"[{DateTime.Now:s}] {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { /* Logging ist optional */ }
    }
}
