using LibVLCSharp.Shared;

namespace NeutrinoUI;

/// <summary>Kapselt LibVLC: spielt den Enigma2-Stream (http://host:8001/&lt;sref&gt;).</summary>
public sealed class VideoPlayer : IVideoPlayer
{
    readonly LibVLC _libVlc;

    public MediaPlayer MediaPlayer { get; }

    /// <summary>Wird auf einem Hintergrundthread ausgelöst, wenn die Wiedergabe fehlschlägt.</summary>
    public event Action? Error;

    /// <summary>Wird ausgelöst, wenn der Ton eine Zeit lang lief und dann nicht mehr ausgegeben wird (Hintergrundthread).</summary>
    public event Action? AudioStalled;

    /// <param name="audioOutput">Nur Android: "opensles" oder "audiotrack" erzwingt die Audioausgabe; leer = Standard.</param>
    public VideoPlayer(string? audioOutput = null)
    {
        Core.Initialize();   // wirft, wenn LibVLC nicht gefunden wird
        var options = new List<string> { "--network-caching=1500", "--no-osd", "--no-video-title-show",
                                         "--no-mouse-events", "--no-keyboard-events", "--deinterlace=1", "--deinterlace-mode=yadif2x" };
        if (OperatingSystem.IsAndroid() && audioOutput is "opensles" or "audiotrack")
            options.Add("--aout=" + audioOutput);
        _libVlc = new LibVLC(options.ToArray());
        MediaPlayer = new MediaPlayer(_libVlc)
        {
            EnableMouseInput = false,   // Eingaben gehören der Oberfläche, nicht dem Videofenster
            EnableKeyInput = false,
        };
        MediaPlayer.EncounteredError += (_, _) => Error?.Invoke();
        MediaPlayer.Playing += (_, _) => { try { MediaPlayer.SetDeinterlace("yadif2x"); } catch { } ApplyAudio(); ResetWatch(); };
        _watch = new System.Threading.Timer(_ => CheckAudio(), null, 4000, 4000);
    }

    public void Play(string url, IEnumerable<string>? options = null)
    {
        using var media = new Media(_libVlc, url, FromType.FromLocation);
        media.AddOption(":deinterlace=1");
        media.AddOption(":deinterlace-mode=yadif2x");
        if (options != null)
            foreach (var o in options) media.AddOption(":" + o);   // z. B. #EXTVLCOPT:http-reconnect=true
        MediaPlayer.Play(media);
    }

    public void Stop() => MediaPlayer.Stop();

    int _volume = 50;
    bool _mute;

    /// <summary>
    /// Lautstärke 0–100. Stumm wird zusätzlich über Lautstärke 0 umgesetzt, weil LibVLCs Mute-Flag je nach
    /// Plattform/Audioausgabe wirkungslos bleiben kann. Der Zustand wird bei jedem Wiedergabestart erneut gesetzt
    /// (LibVLC übernimmt Werte, die vor dem Start gesetzt wurden, nicht zuverlässig).
    /// </summary>
    public int Volume
    {
        get => _volume;
        set { _volume = Math.Clamp(value, 0, 100); ApplyAudio(); }
    }

    public bool Mute
    {
        get => _mute;
        set { _mute = value; ApplyAudio(); }
    }

    void ApplyAudio()
    {
        try
        {
            MediaPlayer.Volume = _mute ? 0 : _volume;
            MediaPlayer.Mute = _mute;
        }
        catch { /* Player noch nicht bereit – beim Start (Playing) wird erneut gesetzt */ }
    }

    // ───────────── Wächter: Ton lief, wird aber nicht mehr ausgegeben ─────────────
    readonly System.Threading.Timer _watch;
    int _lastPlayed = -1, _lastRead = -1, _stalledChecks;
    bool _audioSeen;
    DateTime _lastStallEvent = DateTime.MinValue;

    void ResetWatch()
    {
        _lastPlayed = _lastRead = -1;
        _stalledChecks = 0;
        _audioSeen = false;
    }

    /// <summary>
    /// Alle 4 s: Der Stream liefert Daten (gelesene Bytes steigen), aber die Zahl der abgespielten Audiopuffer steigt
    /// nicht mehr, obwohl vorher Ton lief → Audioausgabe ist ausgefallen. Nach zwei solchen Prüfungen in Folge
    /// (ca. 8 s) wird <see cref="AudioStalled"/> ausgelöst, höchstens alle 30 s.
    /// </summary>
    void CheckAudio()
    {
        try
        {
            if (MediaPlayer.State != VLCState.Playing || _mute || _volume == 0) { ResetWatch(); return; }

            using var media = MediaPlayer.Media;
            if (media == null) return;
            var s = media.Statistics;

            bool streamAlive = _lastRead >= 0 && s.ReadBytes > _lastRead;
            bool audioPlayed = s.PlayedAudioBuffers > _lastPlayed;
            if (audioPlayed && _lastPlayed >= 0) _audioSeen = true;

            if (_audioSeen && streamAlive && !audioPlayed)
            {
                if (++_stalledChecks >= 2 && DateTime.Now - _lastStallEvent > TimeSpan.FromSeconds(30))
                {
                    _lastStallEvent = DateTime.Now;
                    _stalledChecks = 0;
                    AudioStalled?.Invoke();
                }
            }
            else _stalledChecks = 0;

            _lastPlayed = s.PlayedAudioBuffers;
            _lastRead = s.ReadBytes;
        }
        catch { /* Player gerade im Umbau – beim nächsten Durchlauf erneut */ }
    }

    public void Dispose()
    {
        _watch.Dispose();
        try { MediaPlayer.Stop(); } catch { }
        MediaPlayer.Dispose();
        _libVlc.Dispose();
    }
}
