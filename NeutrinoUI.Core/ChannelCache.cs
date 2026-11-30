using System.Text.Json;

namespace NeutrinoUI;

/// <summary>Ein Sender in der lokalen Kopie.</summary>
public sealed record CachedChannel(int Number, string Name, string Ref, string BouquetRef);

/// <summary>
/// Lokale Kopie der Senderlisten (Bouquets mit ihren Sendern und „Alle Kanäle“) je Receiver. Die App verwendet immer
/// diese Kopie; nur beim ersten Start (noch keine Kopie) und über „Senderlisten neu laden“ (Menü, F2 in der Kanalliste)
/// werden die Listen vom Receiver geholt und die Kopie neu geschrieben.
/// Datei: <c>&lt;Einstellungsordner&gt;/cache/channels-&lt;host&gt;-&lt;port&gt;.json</c>
/// </summary>
public sealed class ChannelCache
{
    const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;
    public string Host { get; set; } = "";
    public int Port { get; set; }
    public DateTime SavedAt { get; set; }
    public List<Bouquet> Bouquets { get; set; } = new();

    /// <summary>Bouquet-Referenz (bzw. „ALL“ für Alle Kanäle) → Sender in Reihenfolge.</summary>
    public Dictionary<string, List<CachedChannel>> Services { get; set; } = new();

    static string FilePathFor(ConnectionSettings s)
    {
        var host = new string(s.Host.Select(ch => char.IsLetterOrDigit(ch) || ch is '.' or '-' ? ch : '_').ToArray());
        return Path.Combine(AppPaths.CacheDirectory, $"channels-{host}-{s.Port}.json");
    }

    /// <summary>Die Kopie für diesen Receiver oder <c>null</c> (keine/defekte/fremde Kopie).</summary>
    public static ChannelCache? Load(ConnectionSettings s)
    {
        try
        {
            var path = FilePathFor(s);
            if (!File.Exists(path)) return null;
            var cache = JsonSerializer.Deserialize<ChannelCache>(File.ReadAllText(path));
            if (cache == null || cache.Version != CurrentVersion || cache.Bouquets.Count == 0) return null;
            if (!cache.Host.Equals(s.Host, StringComparison.OrdinalIgnoreCase) || cache.Port != s.Port) return null;
            return cache;
        }
        catch (Exception ex)
        {
            AppLog.Write(ex);
            return null;   // defekte Datei: wie „keine Kopie“ behandeln, sie wird neu angelegt
        }
    }

    public static void Save(ConnectionSettings s, List<Bouquet> bouquets, Dictionary<string, List<Channel>> services, DateTime savedAt)
    {
        try
        {
            var cache = new ChannelCache
            {
                Host = s.Host,
                Port = s.Port,
                SavedAt = savedAt,
                Bouquets = bouquets,
                Services = services.ToDictionary(
                    kv => kv.Key,
                    kv => kv.Value.Select(c => new CachedChannel(c.Number, c.Name, c.Ref, c.BouquetRef)).ToList()),
            };
            var path = FilePathFor(s);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(cache));
            File.Move(tmp, path, overwrite: true);   // erst fertig schreiben, dann ersetzen
        }
        catch (Exception ex) { AppLog.Write(ex); }
    }
}
