namespace NeutrinoUI;

public sealed partial class MainViewModel
{
    // ───────────── Menü ─────────────

    void OpenMainMenu()
    {
        InfoBarVisible = false;
        _menu.Clear();
        PushMenu("menu_main", MainRows);
        Mode = UiMode.Menu;
    }

    /// <summary>Neue Menüebene; Titel (Schlüssel) und Zeilen werden beim Sprachwechsel neu aufgebaut.</summary>
    void PushMenu(string titleKey, Func<List<Row>> build)
    {
        if (_menu.Count > 0) _menu.Peek().Index = MenuPager.Index;
        var level = new MenuLevel { TitleKey = titleKey, Build = build, Title = Loc.T(titleKey), Rows = build() };
        _menu.Push(level);
        MenuTitle = level.Title;
        MenuPager.Load(level.Rows, 0);
    }

    /// <summary>Sprachwechsel: alle Anzeigetexte neu lesen und ein offenes Menü neu aufbauen.</summary>
    void OnLanguageChanged()
    {
        SyncFavoritesBouquet();
        Raise(string.Empty);                       // alle gebundenen Texte neu abfragen
        if (_menu.Count == 0) return;

        int index = MenuPager.Index;
        foreach (var level in _menu)
        {
            level.Title = Loc.T(level.TitleKey);
            level.Rows = level.Build();
        }
        var top = _menu.Peek();
        top.Index = index;
        MenuTitle = top.Title;
        MenuPager.Load(top.Rows, index);
    }

    void MenuBack()
    {
        if (_menu.Count <= 1) { CloseMenu(); return; }
        _menu.Pop();
        var top = _menu.Peek();
        MenuTitle = top.Title;
        MenuPager.Load(top.Rows, top.Index);
    }

    void CloseMenu()
    {
        _menu.Clear();
        Mode = UiMode.Tv;
    }

    int _savedMenuIndex;
    public void SaveMenuSelection() => _savedMenuIndex = MenuPager.Index;
    public void ReopenMainMenu()
    {
        if (Mode != UiMode.Menu) ToggleMenu();
        if (_savedMenuIndex >= 0 && _savedMenuIndex < MenuPager.AllRows.Count)
            MenuPager.Move(_savedMenuIndex - MenuPager.Index);
    }


    List<Row> MainRows() => new()
    {
        new Row { Left = "1", Title = Loc.T("menu_tv"), Action = CloseMenu },
        new Row { Left = "2", Title = Loc.T("menu_settings"), Right = "›", Action = () => PushMenu("menu_settings", SettingsRows) },
        new Row { Left = "3", Title = Loc.T("menu_receiver"), Right = "›", Action = () => PushMenu("menu_receiver", ReceiverRows) },
        new Row { Left = "4", Title = Loc.T("menu_keys"), Right = "›", Action = () => PushMenu("menu_keys", KeyRows) },
        new Row { Left = "5", Title = Loc.T("menu_restart_playback"), Action = () => { CloseMenu(); RestartPlayback(); } },
        new Row
        {
            Left = "6", Title = Loc.T("menu_reload_lists"),
            Right = _cacheSavedAt?.ToString("g", Loc.Culture) ?? "",      // Stand der lokalen Kopie
            Action = () => { CloseMenu(); _ = ReloadChannelListsAsync(); },
        },
        new Row { Left = "7", Title = Loc.T("menu_version"), Right = AppInfo.Version },
        new Row { Left = "0", Title = Loc.T("menu_quit"), Action = () => ExitRequested?.Invoke() },
    };

    Row Cycle(string key, string title, string[] options, int slot, Action? changed = null)
    {
        var row = new Row { Left = key, Title = title, Tag = slot };
        void Update() => row.Right = $"‹ {options[_settingSlots[slot]]} ›";
        Update();
        row.LeftAction = () => { _settingSlots[slot] = (_settingSlots[slot] - 1 + options.Length) % options.Length; Update(); changed?.Invoke(); };
        row.Action = () =>
        {
            _settingSlots[slot] = (_settingSlots[slot] + 1) % options.Length;
            Update();
            changed?.Invoke();
        };
        return row;
    }

    /// <summary>Menüeintrag: Uhr oben rechts ein/aus (wie der Klick auf die Uhr).</summary>
    Row ClockRow(string key)
    {
        var row = new Row { Left = key, Title = Loc.T("menu_clock") };
        void Update() => row.Right = $"‹ {Loc.T(_settings.ShowClock ? "opt_on" : "opt_off")} ›";
        Update();
        row.Action = () =>
        {
            ToggleClock();
            Update();
        };
        return row;
    }

    /// <summary>Menüeintrag: Restlaufzeit (3. Zeile beim Hover über dem TV-Bild) ein/aus.</summary>
    Row RemainingRow(string key)
    {
        var row = new Row { Left = key, Title = Loc.T("menu_remaining") };
        void Update() => row.Right = $"‹ {Loc.T(_settings.ShowRemaining ? "opt_on" : "opt_off")} ›";
        Update();
        row.Action = () =>
        {
            _settings.ShowRemaining = !_settings.ShowRemaining;
            _settings.Save();
            Raise(nameof(TopRemainingVisible));
            Update();
        };
        return row;
    }

    /// <summary>Menüeintrag: Anzeigesprache wechseln (Sprachen aus <see cref="Loc.Available"/>).</summary>
    Row LanguageRow(string key)
    {
        var row = new Row { Left = key, Title = Loc.T("menu_language"), Right = $"‹ {Loc.Current.Name} ›" };
        row.Action = () =>
        {
            var next = Loc.Next();
            _settings.Language = next.Code;
            _settings.Save();
            Loc.SetLanguage(next.Code);   // löst OnLanguageChanged aus (Menü wird neu aufgebaut)
        };
        return row;
    }

    static readonly string[] VideoBackends = { "", "mpv" };

    /// <summary>Menüeintrag (Desktop): Video-Backend LibVLC oder libmpv (Prototyp); gilt nach einem Neustart der App.</summary>
    Row VideoBackendRow(string key)
    {
        var row = new Row { Left = key, Title = Loc.T("menu_video_backend") };
        void Update() => row.Right = $"‹ {(_settings.VideoBackend == "mpv" ? "mpv" : "LibVLC")} ›";
        Update();
        row.Action = () =>
        {
            int i = Array.IndexOf(VideoBackends, _settings.VideoBackend);
            _settings.VideoBackend = VideoBackends[(i + 1) % VideoBackends.Length];
            _settings.Save();
            Update();
            Notify(Loc.T("msg_restart_needed"));
        };
        return row;
    }

    static readonly string[] AudioOutputs = { "", "opensles", "audiotrack" };

    /// <summary>Menüeintrag (nur Android): Audioausgabe von LibVLC wählen; gilt nach einem Neustart der App.</summary>
    Row AudioOutputRow(string key)
    {
        string Label(string v) => v switch { "opensles" => "OpenSL ES", "audiotrack" => "AudioTrack", _ => Loc.T("opt_auto") };
        var row = new Row { Left = key, Title = Loc.T("menu_audio_output") };
        void Update() => row.Right = $"‹ {Label(_settings.AudioOutput)} ›";
        Update();
        row.Action = () =>
        {
            int i = Array.IndexOf(AudioOutputs, _settings.AudioOutput);
            _settings.AudioOutput = AudioOutputs[(i + 1) % AudioOutputs.Length];
            _settings.Save();
            Update();
            Notify(Loc.T("msg_restart_needed"));
        };
        return row;
    }

    List<Row> SettingsRows() => new List<Row>
    {
        Cycle("1", Loc.T("menu_infobar_dur"), new[] { "3 s", "5 s", "8 s", "10 s" }, 0),
        Cycle("8", Loc.T("menu_chanlist_timeout"), new[] { "10 s", "15 s", "20 s", "30 s", Loc.T("opt_off_never") }, 3, () => { _settings.ChannelListTimeout = _settingSlots[3]; _settings.Save(); }),
        Cycle("2", Loc.T("menu_transparency"), new[] { "0 %", "20 %", "40 %", "60 %" }, 2, () =>
        {
            UpdateBrushes();
            _settings.Transparency = _settingSlots[2];
            _settings.Save();
        }),
        ClockRow("3"),
        RemainingRow("4"),
        Cycle("5", Loc.T("menu_sort"), new[] { Loc.T("opt_number"), Loc.T("opt_name") }, 1, () =>
        {
            _sortByName = _settingSlots[1] == 1;
            Raise(nameof(SortText));
        }),
        LanguageRow("6"),
        new Row { Left = "8", Title = Loc.T("menu_add_language"), Right = "›", Action = () => { SaveMenuSelection(); CloseMenu(); AddLanguageRequested?.Invoke(); } },
    }.Concat(OperatingSystem.IsAndroid() ? new[] { AudioOutputRow("7") } : new[] { VideoBackendRow("7") }).ToList();

    List<Row> ReceiverRows() => new()
    {
        new Row { Left = "1", Title = Loc.T("menu_standby"), Action = () => _ = PowerAsync(5, Loc.T("msg_standby")) },
        new Row { Left = "2", Title = Loc.T("menu_wake"), Action = () => _ = PowerAsync(4, Loc.T("msg_waking")) },
        new Row { Left = "3", Title = Loc.T("menu_restart_gui"), Action = () => _ = PowerAsync(3, Loc.T("msg_restarting")) },
        new Row { Left = "4", Title = Loc.T("menu_receiver_info"), Right = "›", Action = () => PushMenu("menu_receiver_info", InfoRows) },
        new Row { Left = "5", Title = Loc.T("menu_connection"), Action = () => { CloseMenu(); RequestConnectionDialog(); } },
    };

    async Task PowerAsync(int newState, string message)
    {
        if (_api == null) { Notify(Loc.T("msg_not_connected")); return; }
        try
        {
            await _api.PowerAsync(newState);
            Notify(message);
        }
        catch (Exception ex) { Notify(Loc.T("msg_failed", Short(ex))); }
    }

    List<Row> InfoRows() => new()
    {
        new Row { Title = Loc.T("info_model"), Right = _about?.Model ?? "–" },
        new Row { Title = "Image", Right = _about?.Image ?? "–" },
        new Row { Title = "OpenWebif", Right = _about?.WebIf ?? "–" },
        new Row { Title = "Kernel", Right = _about?.Kernel ?? "–" },
        new Row { Title = Loc.T("info_address"), Right = $"{_settings.Host}:{_settings.Port}" },
    };

    List<Row> KeyRows() => new()
    {
        new Row { Title = Loc.T("k_zap"), Right = "↑ / ↓" },
        new Row { Title = Loc.T("k_volume"), Right = Loc.T("k_volume_r") },
        new Row { Title = Loc.T("k_mute"), Right = Loc.T("k_mute_r") },
        new Row { Title = Loc.T("k_chanlist"), Right = "Enter" },
        new Row { Title = Loc.T("bouquet_all"), Right = Loc.T("k_allchan_r") },
        new Row { Title = Loc.T("menu_main"), Right = Loc.T("k_mainmenu_r") },
        new Row { Title = Loc.T("k_infobar"), Right = "I" },
        new Row { Title = "EPG", Right = "E" },
        new Row { Title = Loc.T("k_direct"), Right = Loc.T("k_direct_r") },
        new Row { Title = Loc.T("k_colors"), Right = "F1 / F2 / F3 / F4" },
        new Row { Title = Loc.T("k_fullscreen"), Right = "F11" },
        new Row { Title = Loc.T("menu_quit"), Right = Loc.T("k_quit_r") },
        new Row { Title = Loc.T("k_mouse"), Right = Loc.T("k_mouse_r") },
        new Row { Title = Loc.T("k_mouse_right"), Right = Loc.T("k_mouse_right_r") },
        new Row { Title = Loc.T("k_mouse_mid"), Right = Loc.T("k_mouse_mid_r") },
        new Row { Title = Loc.T("k_clock"), Right = Loc.T("k_clock_r") },
    };
}
