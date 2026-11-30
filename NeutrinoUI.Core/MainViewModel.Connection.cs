using System.Net;

namespace NeutrinoUI;

public sealed partial class MainViewModel
{
    // ───────────── Start / Verbindung ─────────────

    public async Task StartAsync()
    {
        _settings = ConnectionSettings.Load();
        Loc.SetLanguage(_settings.Language);
        Raise(nameof(ClockVisible));
        _settingSlots[2] = Math.Clamp(_settings.Transparency, 0, PanelAlphas.Length - 1);
        _settingSlots[3] = Math.Clamp(_settings.ChannelListTimeout, 0, _listDurations.Length - 1);
        UpdateBrushes();
        Raise(nameof(StatusText));
        if (!_settings.IsConfigured) { RequestConnectionDialog(); return; }
        await ConnectAsync(reopenDialogOnFail: false);
    }

        public async Task ApplySettingsAsync(ConnectionSettings s)
    {
        s.WindowX = _settings.WindowX;
        s.WindowY = _settings.WindowY;
        s.WindowWidth = _settings.WindowWidth;
        s.WindowHeight = _settings.WindowHeight;
        s.WindowFullScreen = _settings.WindowFullScreen;
        _settings = s;
        _settings.Save();
        await ConnectAsync(reopenDialogOnFail: true);
    }

    void RequestConnectionDialog(bool fromMenu = false) { OpenedFromMenu = fromMenu; ConnectionDialogRequested?.Invoke(_settings.Clone()); }

    async Task ConnectAsync(bool reopenDialogOnFail)
    {
        _api?.Dispose();
        _api = null;
        _video?.Stop();
        Connected = false;
        _services.Clear();
        Raise(nameof(BackdropHint));
        Raise(nameof(SignalVisible));
        Notify(Loc.T("msg_connecting"));

        try
        {
            var api = new Enigma2Client(_settings);
            _about = await api.GetAboutAsync();
            _api = api;
            Notify(Loc.T("msg_loading_lists"));
            try { await EnsureChannelListsAsync(reload: false); }     // lokale Kopie; nur ohne Kopie vom Receiver
            catch { _api = null; api.Dispose(); throw; }

            _bouquet = Math.Max(0, _bouquets.FindIndex(b => b.Ref == _settings.LastBouquet));
            ReceiverText = _about.Model;
            _failures = 0;
            Connected = true;
            Raise(nameof(BouquetName)); Raise(nameof(SortText));

            var list = await GetChannelsAsync(_bouquet);

            var (channel, startSource) = await ResolveStartChannelAsync(api, list);
            SelectBouquetOf(channel);
            await InitVolumeAsync(api);

            if (channel != null) SetChannel(channel, fromUser: false);

            var note = _settings.PlayVideo && _videoError != null
                ? Loc.T("msg_connected_novlc", _videoError)
                : Loc.T("msg_connected", ReceiverText);
            if (startSource != StartFromReceiver)   // Hinweis, falls der laufende Sender nicht ermittelt werden konnte
                note += Loc.T("msg_start_channel", Loc.T(startSource));
            if (_backendNote != null) note += " – " + _backendNote;
            Notify(note);

            if (FollowReceiver) _ = LoadSatInfoAsync(api);   // Satellit/Frequenz neben dem Signal (optional)
        }
        catch (Exception ex)
        {
            Connected = false;
            Notify(Loc.T("msg_conn_failed", Short(ex)));
            if (reopenDialogOnFail) RequestConnectionDialog();
        }
    }

    const string StartFromReceiver = "start_receiver";   // Schlüssel (Loc), siehe msg_start_channel

    /// <summary>
    /// Startsender = der Sender, den der Receiver gerade zeigt (getcurrent, dann statusinfo).
    /// Direkt nach dem Verbinden meldet der Receiver mitunter noch nichts -> bis zu 3 Versuche.
    /// Nur wenn er gar keinen Sender nennt, gilt der zuletzt benutzte, sonst der erste Eintrag.
    /// Steht der Sender des Receivers in keinem Bouquet, wird er trotzdem übernommen.
    /// </summary>
    async Task<(Channel? Channel, string Source)> ResolveStartChannelAsync(Enigma2Client api, List<Channel> list)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (await api.GetCurrentAsync() is { } cur)
                {
                    var ch = FindChannel(cur.Ref) ?? FindChannelByName(cur.Name)
                             ?? new Channel { Number = 0, Name = cur.Name, Ref = cur.Ref };
                    return (ch, StartFromReceiver);
                }
            }
            catch { /* z. B. Receiver im Standby oder noch nicht bereit */ }

            var sref = await api.GetStatusRefAsync();
            if (!string.IsNullOrEmpty(sref) && FindChannel(sref) is { } byStatus)
                return (byStatus, StartFromReceiver);

            if (attempt < 2) await Task.Delay(500);
        }

        if (!string.IsNullOrEmpty(_settings.LastChannel) && FindChannel(_settings.LastChannel) is { } last)
            return (last, "start_last");
        return (list.FirstOrDefault(), "start_first");
    }

    static string Short(Exception ex) => ex switch
    {
        TaskCanceledException => Loc.T("err_timeout"),
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } => Loc.T("err_auth"),
        HttpRequestException h => h.Message,
        _ => ex.Message,
    };

    // ───────────── Timer / Polling ─────────────

    void OnTick()
    {
        _ticks++;
        RefreshInfo();
        if (_api == null) return;

        if (Mode == UiMode.ChannelList)
        {
            RefreshListRows();   // Fortschritt aller Kanäle läuft live mit
            if (!_bulkBusy && DateTime.Now - _lastBulk > TimeSpan.FromSeconds(AllMode ? 300 : 60)) _ = RefreshBulkAsync();
        }

        if (_ticks % 2 == 0) _ = PollSignalAsync();
        if (_ticks % 5 == 0) _ = PollAsync();

        // Sendung zu Ende -> EPG des aktuellen Senders nachladen
        if (Current != null && Current.Now(DateTime.Now) == null && !_zapTimer.IsEnabled
            && DateTime.Now - Current.EpgLoadedAt > TimeSpan.FromSeconds(30))
        {
            Current.EpgLoadedAt = DateTime.Now;
            _ = LoadEpgAsync(Current);
        }
    }

    /// <summary>Satellitennamen und Transponderdaten im Hintergrund laden; ohne sie zeigt die Infobar nur, was ableitbar ist.</summary>
    async Task LoadSatInfoAsync(Enigma2Client api)
    {
        try { _satNames = await api.GetSatelliteNamesAsync(); } catch { /* optional */ }
        try { _transponders = await api.GetTransponderMapAsync(); } catch { /* optional */ }
    }

    async Task PollSignalAsync()
    {
        if (_signalBusy || _api == null || !Connected || !SignalVisible) return;
        _signalBusy = true;
        try
        {
            var (snr, agc) = await _api.GetSignalAsync();
            Snr = snr;
            Agc = agc;
        }
        catch { /* Signal ist optional */ }
        finally { _signalBusy = false; }
    }

    async Task PollAsync()
    {
        if (_polling || _api == null) return;
        _polling = true;
        try
        {
            var cur = await _api.GetCurrentAsync();
            if (cur is { } live && live.Ref.Length > 0) _liveRef = live.Ref;
            _failures = 0;
            Connected = true;

            // Im Standby meldet der Receiver den Sender von vor dem Standby: dann nicht „mitziehen“
            _receiverStandby = await _api.GetStandbyAsync();
            if (!_receiverStandby) _standbyNotified = false;

            // Wurde per Fernbedienung umgeschaltet? Dann mitziehen.
            if (FollowReceiver && !_receiverStandby && cur is { } c && !_zapTimer.IsEnabled && DateTime.Now - _lastZapAt > TimeSpan.FromSeconds(12)
                && (Current == null || !SameService(Current, c.Ref, c.Name)))
            {
                var ch = FindChannel(c.Ref) ?? FindChannelByName(c.Name)
                         ?? new Channel { Number = 0, Name = c.Name, Ref = c.Ref };
                SetChannel(ch, fromUser: false);
            }

            if (!UseStream && !_volSendTimer.IsEnabled && !_volTimer.IsEnabled)
            {
                var (vol, muted) = await _api.GetVolumeAsync();
                Volume = vol;
                IsMuted = muted;
            }
        }
        catch
        {
            if (++_failures >= 2) Connected = false;
        }
        finally { _polling = false; }
    }
}
