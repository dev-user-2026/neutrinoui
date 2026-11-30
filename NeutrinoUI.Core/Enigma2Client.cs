using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace NeutrinoUI;

public sealed record ReceiverInfo(string Model, string Image, string WebIf, string Kernel);
public sealed record EpgItem(string ServiceRef, EpgEvent Event);
public sealed record TransponderInfo(int FrequencyKHz, int Polarization);
public sealed record StreamInfo(string Url, IReadOnlyList<string> Options);

/// <summary>Schlanker Client für die OpenWebif-/Enigma2-HTTP-API (/api/...).</summary>
public sealed class Enigma2Client : IDisposable
{
    readonly HttpClient _http;

    public Enigma2Client(ConnectionSettings s)
    {
        var scheme = s.UseHttps ? "https" : "http";
        _http = new HttpClient
        {
            BaseAddress = new Uri($"{scheme}://{s.Host}:{s.Port}/"),
            Timeout = TimeSpan.FromSeconds(6),
        };
        if (!string.IsNullOrEmpty(s.User))
        {
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{s.User}:{s.Password}"));
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
        }
    }

    public void Dispose() => _http.Dispose();

    static string Esc(string s) => Uri.EscapeDataString(s);

    /// <summary>
    /// Wandelt HTML-Entities aus der API in normale Zeichen um (&amp;amp; -> &amp;, &amp;#39; -> ').
    /// Doppelt kodierte Texte (&amp;amp;amp;) werden bis zu dreimal aufgelöst.
    /// Nur für Anzeigetexte (Namen, Titel, Beschreibungen) – nicht für Service-Referenzen.
    /// </summary>
    /// <summary>
    /// Ersetzt Zeilenumbrüche durch echtes CRLF: auch als Text mitgelieferte Zeichenfolgen wie \n, \r\n
    /// (Backslash + n) sowie einzelne LF/CR-Zeichen.
    /// </summary>
    static string Newlines(string s)
    {
        if (s.Length == 0) return s;
        s = s.Replace("\\r\\n", "\n").Replace("\\n", "\n").Replace("\\r", "\n")   // Backslash-Sequenzen im Text
             .Replace("\r\n", "\n").Replace('\r', '\n');
        return s.Replace("\n", "\r\n");
    }

    static string Txt(string s)
    {
        if (s.IndexOf('&') < 0) return s;
        for (int i = 0; i < 3; i++)
        {
            var decoded = WebUtility.HtmlDecode(s);
            if (decoded == s) break;
            s = decoded;
        }
        return s;
    }

    async Task<JsonElement> GetAsync(string path)
    {
        using var resp = await _http.GetAsync(path);
        resp.EnsureSuccessStatusCode();
        await using var stream = await resp.Content.ReadAsStreamAsync();
        using var doc = await JsonDocument.ParseAsync(stream);
        return doc.RootElement.Clone();
    }

    /// <summary>
    /// Satellitennamen des Receivers (<c>/api/getsatellites</c>): Orbitalposition (0,1°; Westen als 3600−Position)
    /// → Name, z. B. 192 → „Astra 1KR/1L/1M/1N“.
    /// </summary>
    public async Task<Dictionary<int, string>> GetSatelliteNamesAsync()
    {
        var map = new Dictionary<int, string>();
        var root = await GetAsync("api/getsatellites");
        if (!root.TryGetProperty("satellites", out var list) || list.ValueKind != JsonValueKind.Array) return map;

        foreach (var s in list.EnumerateArray())
        {
            var service = Str(s, "service");
            var name = Txt(Str(s, "name"));
            var m = System.Text.RegularExpressions.Regex.Match(service, @"satellitePosition\s*==\s*(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success || !int.TryParse(m.Groups[1].Value, out var pos)) continue;
            foreach (var suffix in new[] { " - Services", " - New", " - Dienste", " - Neu" })
                if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) { name = name[..^suffix.Length]; break; }
            if (name.Length > 0) map.TryAdd(pos, name);
        }
        return map;
    }

    static readonly System.Text.RegularExpressions.Regex Lamedb4Head = new(@"^([0-9a-fA-F]{8}):([0-9a-fA-F]{4}):([0-9a-fA-F]{4})$");
    static readonly System.Text.RegularExpressions.Regex Lamedb4Sat = new(@"^s\s+(\d+):(\d+):(\d+)");
    static readonly System.Text.RegularExpressions.Regex Lamedb5Sat = new(@"^t:([0-9a-fA-F]{8}):([0-9a-fA-F]{4}):([0-9a-fA-F]{4}),s:(\d+):(\d+):(\d+)");

    /// <summary>Schlüssel „Namespace:TSID:ONID“ (Kleinbuchstaben, hex), wie in den Service-Referenzen.</summary>
    public static string TransponderKey(uint ns, int tsid, int onid) => $"{ns:x8}:{tsid:x4}:{onid:x4}";

    /// <summary>
    /// Frequenz und Polarisation der DVB-S-Transponder, gelesen aus der Senderdatenbank des Receivers
    /// (<c>/etc/enigma2/lamedb5</c>, sonst <c>lamedb</c>; Download über <c>/file</c>). OpenWebif liefert die Frequenz
    /// des laufenden Senders nicht direkt. Gelesen wird nur der Transponderteil am Dateianfang.
    /// </summary>
    public async Task<Dictionary<string, TransponderInfo>> GetTransponderMapAsync()
    {
        foreach (var path in new[] { "/etc/enigma2/lamedb5", "/etc/enigma2/lamedb" })
        {
            try
            {
                using var resp = await _http.GetAsync($"file?action=download&file={Esc(path)}", HttpCompletionOption.ResponseHeadersRead);
                if (!resp.IsSuccessStatusCode) continue;
                using var reader = new StreamReader(await resp.Content.ReadAsStreamAsync(), Encoding.UTF8);

                var map = new Dictionary<string, TransponderInfo>(StringComparer.OrdinalIgnoreCase);
                string? pendingKey = null;
                string? line;
                while ((line = await reader.ReadLineAsync()) != null)
                {
                    line = line.Trim();
                    var m5 = Lamedb5Sat.Match(line);
                    if (m5.Success)
                    {
                        map[$"{m5.Groups[1].Value}:{m5.Groups[2].Value}:{m5.Groups[3].Value}".ToLowerInvariant()] =
                            new TransponderInfo(int.Parse(m5.Groups[4].Value), int.Parse(m5.Groups[6].Value));
                        continue;
                    }
                    var h4 = Lamedb4Head.Match(line);
                    if (h4.Success)
                    {
                        pendingKey = $"{h4.Groups[1].Value}:{h4.Groups[2].Value}:{h4.Groups[3].Value}".ToLowerInvariant();
                        continue;
                    }
                    if (pendingKey != null)
                    {
                        var s4 = Lamedb4Sat.Match(line);
                        if (s4.Success) map[pendingKey] = new TransponderInfo(int.Parse(s4.Groups[1].Value), int.Parse(s4.Groups[3].Value));
                        if (line == "/" || s4.Success) pendingKey = null;
                        continue;
                    }
                    if (line == "services" || line.StartsWith("s:", StringComparison.Ordinal)) break;   // Transponderteil zu Ende
                }
                if (map.Count > 0) return map;
            }
            catch { /* Datei nicht lesbar: nächste Variante */ }
        }
        return new Dictionary<string, TransponderInfo>();
    }

    // ───────────── tolerante JSON-Helfer ─────────────

    static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.String => v.GetString() ?? "",
                JsonValueKind.Number => v.GetRawText(),
                _ => "",
            }
            : "";

    static double Num(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return 0;
        if (v.ValueKind == JsonValueKind.Number) return v.GetDouble();
        if (v.ValueKind == JsonValueKind.String)
        {
            var t = new string(v.GetString()!.Where(c => char.IsDigit(c) || c == '.' || c == '-').ToArray());
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;
        }
        return 0;
    }

    static bool Bool(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v)) return false;
        return v.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.String => v.GetString()?.ToLowerInvariant() is "true" or "1",
            JsonValueKind.Number => v.GetDouble() != 0,
            _ => false,
        };
    }

    static EpgEvent? ParseEvent(JsonElement e)
    {
        long begin = (long)Num(e, "begin_timestamp");
        long dur = (long)Num(e, "duration_sec");
        var title = Txt(Str(e, "title"));
        if (begin <= 0 || dur <= 0 || string.IsNullOrWhiteSpace(title)) return null;

        var longDesc = Newlines(Txt(Str(e, "longdesc")));
        var desc = string.IsNullOrWhiteSpace(longDesc) ? Newlines(Txt(Str(e, "shortdesc"))) : longDesc;
        return new EpgEvent(DateTimeOffset.FromUnixTimeSeconds(begin).LocalDateTime,
                            TimeSpan.FromSeconds(dur), title, desc);
    }

    // ───────────── API ─────────────

    public async Task<ReceiverInfo> GetAboutAsync()
    {
        var root = await GetAsync("api/about");
        var info = root.TryGetProperty("info", out var i) ? i : root;
        var model = Txt($"{Str(info, "brand")} {Str(info, "model")}".Trim());
        return new ReceiverInfo(model.Length > 0 ? model : "Enigma2",
            Txt(Str(info, "imagever")), Txt(Str(info, "webifver")), Txt(Str(info, "kernelver")));
    }

    public async Task<List<Bouquet>> GetBouquetsAsync()
    {
        var root = await GetAsync("api/bouquets?stype=tv");
        var list = new List<Bouquet>();
        if (root.TryGetProperty("bouquets", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var b in arr.EnumerateArray())
            {
                if (b.ValueKind == JsonValueKind.Array && b.GetArrayLength() >= 2)
                    list.Add(new Bouquet(b[0].GetString() ?? "", Txt(b[1].GetString() ?? "")));
                else if (b.ValueKind == JsonValueKind.Object)
                    list.Add(new Bouquet(Str(b, "servicereference"), Txt(Str(b, "servicename"))));
            }
        }
        return list.Where(b => b.Ref.Length > 0).ToList();
    }

    public async Task<List<(string Ref, string Name)>> GetServicesAsync(string bouquetRef)
    {
        var root = await GetAsync($"api/getservices?sRef={Esc(bouquetRef)}");
        var list = new List<(string, string)>();
        if (root.TryGetProperty("services", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var s in arr.EnumerateArray())
            {
                var r = Str(s, "servicereference");
                var n = Txt(Str(s, "servicename"));
                if (r.Length > 0) list.Add((r, n));
            }
        return list;
    }

    public async Task<(string Ref, string Name)?> GetCurrentAsync()
    {
        var root = await GetAsync("api/getcurrent");
        var info = root.TryGetProperty("info", out var i) ? i : root;
        var r = Str(info, "ref");
        return r.Length == 0 ? null : (r, Txt(Str(info, "name")));
    }

    /// <summary>Zuletzt/aktuell gewählter Sender laut statusinfo (Fallback, wenn getcurrent nichts liefert).</summary>
    public async Task<string?> GetStatusRefAsync()
    {
        try
        {
            var root = await GetAsync("api/statusinfo");
            var r = Str(root, "currservice_serviceref");
            return r.Length == 0 ? null : r;
        }
        catch { return null; }
    }

    /// <param name="kind">"epgnow" oder "epgnext"</param>
    public async Task<List<EpgItem>> GetEpgBulkAsync(string kind, string bouquetRef)
    {
        var root = await GetAsync($"api/{kind}?bRef={Esc(bouquetRef)}");
        return ParseEvents(root);
    }

    public async Task<List<EpgEvent>> GetEpgServiceAsync(string serviceRef)
    {
        var root = await GetAsync($"api/epgservice?sRef={Esc(serviceRef)}");
        return ParseEvents(root).Select(i => i.Event).ToList();
    }

    static List<EpgItem> ParseEvents(JsonElement root)
    {
        var list = new List<EpgItem>();
        if (root.TryGetProperty("events", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var e in arr.EnumerateArray())
            {
                var ev = ParseEvent(e);
                if (ev != null) list.Add(new EpgItem(Str(e, "sref"), ev));
            }
        return list;
    }

    async Task<string> GetTextAsync(string path)
    {
        using var resp = await _http.GetAsync(path);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsStringAsync();
    }

    /// <summary>
    /// Holt die vom Web-Interface erzeugte Playlist (/web/stream.m3u) und liest die Stream-URL daraus.
    /// Damit stimmen Port (8001/8002 transcodiert) und evtl. Anmeldedaten automatisch.
    /// </summary>
    public async Task<StreamInfo> GetStreamAsync(string serviceRef, string name)
    {
        var text = (await GetTextAsync($"web/stream.m3u?ref={Esc(serviceRef)}&name={Esc(name)}")).TrimStart('\uFEFF');

        var options = new List<string>();
        string? url = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("#EXTVLCOPT:", StringComparison.OrdinalIgnoreCase))
                options.Add(line["#EXTVLCOPT:".Length..].Trim());
            else if (!line.StartsWith('#'))
                url ??= line;
        }

        if (url == null) throw new InvalidOperationException(Loc.T("err_playlist_no_url"));
        return new StreamInfo(url, options);
    }

    public Task ZapAsync(string serviceRef) => GetAsync($"api/zap?sRef={Esc(serviceRef)}");

    public async Task<(int Volume, bool Muted)> GetVolumeAsync() => ParseVolume(await GetAsync("api/vol"));

    public async Task<(int Volume, bool Muted)> SetVolumeAsync(int volume) =>
        ParseVolume(await GetAsync($"api/vol?set=set{Math.Clamp(volume, 0, 100)}"));

    public async Task<(int Volume, bool Muted)> ToggleMuteAsync() => ParseVolume(await GetAsync("api/vol?set=mute"));

    static (int, bool) ParseVolume(JsonElement root) => ((int)Num(root, "current"), Bool(root, "ismute"));

    public async Task<(double Snr, double Agc)> GetSignalAsync()
    {
        var root = await GetAsync("api/signal");
        return (Math.Clamp(Num(root, "snr"), 0, 100), Math.Clamp(Num(root, "agc"), 0, 100));
    }

    /// <summary>0 = Standby umschalten, 3 = GUI-Neustart, 4 = Aufwecken, 5 = Standby</summary>
    /// <summary>Ist der Receiver im Standby? (<c>/api/powerstate</c>; bei Fehlern „nein“)</summary>
    public async Task<bool> GetStandbyAsync()
    {
        try { return Bool(await GetAsync("api/powerstate"), "instandby"); }
        catch { return false; }
    }

    public Task PowerAsync(int newState) => GetAsync($"api/powerstate?newstate={newState}");
}
