using System.Globalization;

namespace NeutrinoUI;

public sealed partial class MainViewModel
{
    // ───────────── Bindbare Eigenschaften ─────────────

        bool _isFullScreen;
    double _viewportHeight = 742;
    public bool IsFullScreen
    {
        get => _isFullScreen;
        set { if (_isFullScreen != value) { _isFullScreen = value; Raise(); Raise(nameof(ListMargin)); Raise(nameof(EpgListWidth)); Raise(nameof(EpgDetailWidth)); } }
    }
    public double ViewportHeight
    {
        get => _viewportHeight;
        set
        {
            if (value <= 100 || Math.Abs(_viewportHeight - value) < 1) return;
            _viewportHeight = value;
            int rows = Math.Max(12, (int)Math.Floor((ListHeight - 122) / 31.5));
            ChannelPager.SetPageSize(rows);
            EpgPager.SetPageSize(rows);
            EventPager.SetPageSize(Math.Max(4, rows / 3));
            Raise(nameof(ListHeight));
        }
    }
    public Avalonia.Thickness ListMargin => _isFullScreen ? new Avalonia.Thickness(128, 0) : new Avalonia.Thickness(24, 0);
    public double ListHeight => Math.Max(500, Math.Round(_viewportHeight * 0.93));
    public double EpgListWidth => _isFullScreen ? 540 : 600;
    public double EpgDetailWidth => _isFullScreen ? 780 : 600;
        string _channelFilter = "";
    public string ChannelFilter
    {
        get => _channelFilter;
        set { if (Set(ref _channelFilter, value ?? "")) { Raise(nameof(BouquetName)); _ = ReloadListAsync(null, 0, false); } }
    }
    public bool ModalDialogOpen { get; set; }
    public bool OpenedFromMenu { get; set; }
    public ConnectionSettings Settings => _settings;
    public event Action? AddLanguageRequested;
    public UiMode Mode
    {
        get => _mode;
        private set
        {
            if (value == UiMode.Tv || value == UiMode.Menu) AllMode = false;
            if (value != UiMode.ChannelList) _pickerActive = false;
            if (value != UiMode.ChannelList) { _favMoveMode = false; _favGrabbed = false; _channelFilter = ""; }   // Bouquetliste gehört zur Kanalliste
            ClearHover();
            if (value != UiMode.Tv)
            {
                CloseInfoBar();
                _numTimer.Stop();
                NumberBuffer = "";
                NumberPadVisible = false;
            }
            if (!Set(ref _mode, value)) return;
            _listTimer.Stop();
            if (value == UiMode.ChannelList && Current != null) ResetChannelListTimer();
            foreach (var n in new[] { nameof(ChannelListVisible), nameof(MenuVisible), nameof(EpgVisible),
                                      nameof(HintVisible), nameof(ListDescription) })
                Raise(n);
            RaiseFavMoveProps();
        }
    }

    public bool ChannelListVisible => Mode == UiMode.ChannelList;
    public bool MenuVisible => Mode == UiMode.Menu;
    public bool EpgVisible => Mode == UiMode.Epg;
    public bool HintVisible => Mode == UiMode.Tv && !InfoBarVisible && _hintsActive;

    public bool InfoBarVisible
    {
        get => _infoBarVisible;
        private set
        {
            if (!Set(ref _infoBarVisible, value)) return;
            if (!value) _infoHeld = false;      // Infobar weg: kein „Halten“ mehr (Maus kann nicht mehr darüber sein)
            Raise(nameof(HintVisible));
            Raise(nameof(InfoLongVisible));
        }
    }

    public bool VolumeVisible { get => _volumeVisible; private set => Set(ref _volumeVisible, value); }
    public bool MessageVisible { get => _messageVisible; private set => Set(ref _messageVisible, value); }
    public string MessageText { get => _messageText; private set => Set(ref _messageText, value); }
    public string MenuTitle { get => _menuTitle; private set => Set(ref _menuTitle, value); }

    public string NumberBuffer
    {
        get => _numberBuffer;
        private set { if (Set(ref _numberBuffer, value)) Raise(nameof(NumberVisible)); }
    }
    public bool NumberVisible => NumberBuffer.Length > 0;

    public int Volume
    {
        get => _volume;
        private set { if (Set(ref _volume, value)) Raise(nameof(VolumeText)); }
    }

    public bool IsMuted
    {
        get => _muted;
        private set { if (Set(ref _muted, value)) Raise(nameof(VolumeText)); }
    }

    public string VolumeText => IsMuted ? Loc.T("vol_muted") : Loc.T("vol_text", Volume);

    public bool Connected
    {
        get => _connected;
        private set { if (Set(ref _connected, value)) Raise(nameof(StatusText)); }
    }

    public string ReceiverText
    {
        get => _receiverText;
        private set { if (Set(ref _receiverText, value)) Raise(nameof(StatusText)); }
    }

    public string StatusText => Connected
        ? $"● {ReceiverText} · {_settings.Host}"
        : _settings.IsConfigured ? Loc.T("status_not_connected") : Loc.T("status_not_configured");

    public double Snr { get => _snr; private set { if (Set(ref _snr, value)) Raise(nameof(SnrText)); } }
    public double Agc { get => _agc; private set { if (Set(ref _agc, value)) Raise(nameof(AgcText)); } }
    /// <summary>
    /// Rechts neben dem Signal in der Infobar: Satellit und Frequenz des laufenden Senders, z. B. „Astra 1KR/1L/1M/1N · 12551 H“.
    /// Die Position steckt im Namespace der Service-Referenz, die Frequenz kommt aus der Senderdatenbank des Receivers.
    /// </summary>
    public string SatText
    {
        get
        {
            if (!SignalVisible) return "";
            foreach (var sref in new[] { Current?.Ref, _liveRef })
            {
                var text = BuildSatText(sref);
                if (text.Length > 0) return text;
            }
            return "";
        }
    }

    string BuildSatText(string? sref)
    {
        var p = sref?.Split(':');
        if (p == null || p.Length < 7) return "";
        if (!uint.TryParse(p[6], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var ns) || ns == 0) return "";

        uint orb = ns >> 16;
        string sat;
        if (orb == 0xFFFF) sat = "DVB-C";
        else if (orb == 0xEEEE) sat = "DVB-T";
        else
        {
            int pos = (int)orb;
            if (_satNames != null && _satNames.TryGetValue(pos, out var name)) sat = name;
            else
            {
                int deg = pos > 1800 ? 3600 - pos : pos;
                sat = $"{deg / 10}.{deg % 10}° {(pos > 1800 ? "W" : "E")}";
            }
        }

        if (_transponders != null
            && int.TryParse(p[4], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var tsid)
            && int.TryParse(p[5], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var onid)
            && _transponders.TryGetValue(Enigma2Client.TransponderKey(ns, tsid, onid), out var tp))
        {
            string pol = tp.Polarization switch { 0 => "H", 1 => "V", 2 => "L", 3 => "R", _ => "" };
            return $"{sat} · {Math.Round(tp.FrequencyKHz / 1000.0):0} {pol}".TrimEnd();
        }
        return sat;
    }

    public string SnrText => $"SNR {Snr:0}%";
    public string AgcText => $"AGC {Agc:0}%";

    bool UseStream => _settings.PlayVideo && _video != null;
    bool FollowReceiver => !UseStream || _settings.ZapReceiver;   // Receiver-Sender wird mitgeführt

    public LibVLCSharp.Shared.MediaPlayer? MediaPlayer => (_video as VideoPlayer)?.MediaPlayer;

    /// <summary>Das aktive Video-Backend (für die passende Bildansicht: VideoView/SoftwareVideoView/MpvVideoView).</summary>
    public IVideoPlayer? Video => _video;
    public bool SignalVisible => FollowReceiver;
    public string BackdropHint => !_settings.PlayVideo ? Loc.T("backdrop_novideo")
        : _video == null ? Loc.T("backdrop_novlc") : Loc.T("backdrop_wait");
    public Avalonia.Media.IBrush PanelBrush => _panelBrush;
    public Avalonia.Media.IBrush HeaderBrush => _headerBrush;

    public string CurrentName => Current?.Name ?? "";
    /// <summary>Oben mittig bei Mausbewegung über dem TV-Bild: Nummer und Name des laufenden Senders.</summary>
    public string TopChannelText => Current == null ? ""
        : Current.Number > 0 ? $"{Current.Number}  {Current.Name}" : Current.Name;

    /// <summary>Dritte Zeile bei Mausbewegung über dem TV-Bild: verbleibende Laufzeit der laufenden Sendung.</summary>
    public string TopRemainingText => NowEvent is { } n
        ? Loc.T("remaining", Math.Max(0, (int)Math.Ceiling((n.End - DateTime.Now).TotalMinutes))) : "";
    public bool TopRemainingVisible => _settings.ShowRemaining && NowEvent != null;

    public string ChannelNumberText => Current is { Number: > 0 } c ? c.Number.ToString() : "–";
    public string Clock => DateTime.Now.ToString("HH:mm");
    public string ClockSeconds => DateTime.Now.ToString("HH:mm:ss");
    public bool ClockVisible => _settings.ShowClock;

    // Info: Langer EPG der laufenden Sendung (wie in der Kanalliste), erscheint über der Infobar
    public bool InfoLongVisible => InfoBarVisible && NowEvent != null;
    public string InfoLongTitle => NowEvent?.Title ?? "";
    /// <summary>
    /// Zeitzeile des Langen EPG: „Fr 20:15 – 21:00 · 45 min“; läuft die Sendung gerade, steht neben der Gesamtlaufzeit
    /// die Restlaufzeit („· noch 23 min“).
    /// </summary>
    static string TimesText(EpgEvent ev)
    {
        var now = DateTime.Now;
        var text = $"{ev.Start.ToString("ddd HH:mm", Loc.Culture)} – {ev.End:HH:mm} · {(int)ev.Duration.TotalMinutes} min";
        if (ev.Start <= now && now < ev.End)
            text += " · " + Loc.T("remaining", Math.Max(0, (int)Math.Ceiling((ev.End - now).TotalMinutes)));
        return text;
    }

    public string InfoLongTimes => NowEvent is { } n ? TimesText(n) : "";
    public string InfoLongText => NowEvent is { } n
        ? (string.IsNullOrWhiteSpace(n.Description) ? Loc.T("epg_no_desc") : n.Description) : "";
    public string DateText => DateTime.Now.ToString(Loc.T("date_long"), Loc.Culture);

    EpgEvent? NowEvent => Current?.Now(DateTime.Now);
    EpgEvent? NextEvent => Current?.Next(DateTime.Now);

    public string NowTitle => NowEvent?.Title ?? (Current == null ? "" : Loc.T("epg_none"));
    public string NowTimes => NowEvent is { } n ? $"{n.Start:HH:mm} – {n.End:HH:mm}" : "";
    public string NextTitle => NextEvent?.Title ?? "";
    public string NextTimes => NextEvent is { } n ? $"{n.Start:HH:mm} – {n.End:HH:mm}" : "";
    public double Progress => NowEvent?.ProgressAt(DateTime.Now) ?? 0;
    public string RemainingText => NowEvent is { } n
        ? $"+{Math.Max(0, (int)Math.Ceiling((n.End - DateTime.Now).TotalMinutes))} min" : "";

    public string BouquetName => (_favMoveMode ? Loc.T("fav_move_mode") : _pickerActive ? Loc.T("bouquet_picker_title") : _allMode ? Loc.T("bouquet_all") : _bouquets.Count > 0 ? _bouquets[_bouquet].Name : "–") + (_channelFilter.Length > 0 ? $"  [{_channelFilter}]" : "");
    public string SortText => ViewingAll ? "A–Z" : _sortByName ? Loc.T("opt_name") : Loc.T("opt_number");
    public string EpgChannelName => _epgChannel == null ? ""
        : _epgChannel.Number > 0 ? $"{_epgChannel.Number}  {_epgChannel.Name}" : _epgChannel.Name;

    // EPG-Bildschirm: Text der markierten Sendung (Langer EPG, volle Höhe)
    EpgEvent? SelectedEpgEvent => _epgHoverEvent ?? (EpgPager.Selected?.Tag as EpgEvent);
    public string EpgDetailTitle => SelectedEpgEvent?.Title ?? EpgPager.Selected?.Title ?? "";
    public string EpgDetailTimes => SelectedEpgEvent is { } ev ? TimesText(ev) : "";
    public string EpgDetailText => SelectedEpgEvent is { } ev
        ? (string.IsNullOrWhiteSpace(ev.Description) ? Loc.T("epg_no_desc") : ev.Description) : "";

    public string DetailChannelName => _detailChannelName;
    public string DetailTitle => _detailTitle;
    public string DetailTimes => _detailEvent is { } ev ? TimesText(ev) : "";
    public string DetailText => _detailText;

    public string ListDescription => Mode switch
    {
        UiMode.ChannelList => (ChannelPager.Selected?.Tag as Channel)?.Now(DateTime.Now)?.Description ?? "",
        UiMode.Epg => (EpgPager.Selected?.Tag as EpgEvent)?.Description ?? "",
        _ => "",
    };

    void RefreshInfo()
    {
        foreach (var n in InfoProps) Raise(n);
            RaiseFavMoveProps();
    }
}
