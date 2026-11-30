namespace NeutrinoUI;

/// <summary>Name und Version der App (Version aus <c>Directory.Build.props</c>).</summary>
public static class AppInfo
{
    public const string Name = "NeutrinoUI";

    /// <summary>z. B. „0.1.0.0“.</summary>
    public static string Version { get; } = typeof(AppInfo).Assembly.GetName().Version?.ToString() ?? "?";
}
