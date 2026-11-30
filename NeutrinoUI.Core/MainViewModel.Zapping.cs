using Avalonia.Input;

namespace NeutrinoUI;

public sealed partial class MainViewModel
{
    // ───────────── TV-Funktionen ─────────────

    Channel? _previousChannel;     // der Sender davor (für „0“ / rechten Doppelklick)

    void SetChannel(Channel c, bool fromUser = true)
    {
        if (Current != null && ServiceRef.Key(Current.Ref) != ServiceRef.Key(c.Ref)) _previousChannel = Current;
        Current = c;
        RefreshInfo();
        ShowInfoBar();

        // entprellt: nur der zuletzt gewählte Sender wird abgespielt bzw. am Receiver geschaltet
        _zapTarget = c;
        _pendingPlay = UseStream;
        _pendingZap |= fromUser && FollowReceiver;
        _zapTimer.Stop();
        _zapTimer.Start();
    }

    /// <summary>„0“ allein bzw. rechter Doppelklick im TV-Bild: zwischen den beiden letzten Sendern umschalten.</summary>
    public void ToggleLastChannel()
    {
        if (Mode != UiMode.Tv) return;
        if (_api == null) { Notify(Loc.T("msg_not_connected")); return; }
        if (_previousChannel is not { } prev) { Notify(Loc.T("msg_no_previous")); return; }
        SelectBouquetOf(prev);          // Zappen mit ↑/↓ läuft danach im Bouquet dieses Senders
        SetChannel(prev);               // merkt sich den bisherigen Sender als „letzten“ → nächstes Mal wieder zurück
    }

    bool _receiverStandby, _standbyNotified;   // Receiver im Standby / Hinweis dazu schon gezeigt

    bool _playbackPaused;

    /// <summary>Wiedergabe neu starten (Menü, App wieder im Vordergrund): neuer Player-Start, auch der Ton wird neu aufgebaut.</summary>
    public void RestartPlayback()
    {
        _playbackPaused = false;
        if (!UseStream || Current is not { } c || _api == null) return;
        _video?.Stop();
        _zapTarget = c;
        _pendingPlay = true;
        _pendingZap = false;
        _ = SendZapAsync();
    }

    /// <summary>App geht in den Hintergrund (Android): Wiedergabe beenden, damit Bild- und Tonausgabe freigegeben werden.</summary>
    public void PausePlayback()
    {
        if (!UseStream) return;
        _playbackPaused = true;
        _video?.Stop();
    }

    /// <summary>App wieder im Vordergrund: die beendete Wiedergabe neu starten.</summary>
    public void ResumePlayback()
    {
        if (_playbackPaused) RestartPlayback();
    }

    async Task SendZapAsync()
    {
        _zapTimer.Stop();
        var c = _zapTarget;
        bool play = _pendingPlay, zap = _pendingZap;
        _pendingPlay = _pendingZap = false;
        if (c == null || _api == null) return;

        bool changed = false;
        if (_settings.LastChannel != c.Ref) { _settings.LastChannel = c.Ref; changed = true; }

        // zuletzt gewählter Sender je Bouquet (für die Bouquetliste)
        if (_bouquets.Count > 0 && _bouquet < _bouquets.Count)
        {
            var bref = _bouquets[_bouquet].Ref;
            var key = ServiceRef.Key(c.Ref);
            if (bref != AllRef && _services.TryGetValue(bref, out var inBouquet) && inBouquet.Any(x => ServiceRef.Key(x.Ref) == key)
                && !(_settings.BouquetLast.TryGetValue(bref, out var old) && old == c.Ref))
            {
                _settings.BouquetLast[bref] = c.Ref;
                changed = true;
            }
        }
        if (changed) _settings.Save();

        if (play && _video != null)
        {
            string? url = null;
            IReadOnlyList<string> options = Array.Empty<string>();

            if (_settings.UsePlaylist)
            {
                try
                {
                    var info = await _api.GetStreamAsync(c.Ref, c.Name);
                    url = info.Url;
                    options = info.Options;
                }
                catch (Exception ex)
                {
                    Notify(Loc.T("msg_playlist_fallback", Short(ex)));
                }
            }

            // Während des Ladens wurde schon ein anderer Sender gewählt -> der übernimmt
            if (!ReferenceEquals(_zapTarget, c)) return;
            _video?.Play(url ?? StreamUrl(c), options);
        }

        _ = LoadEpgAsync(c);                  // unabhängig vom Umschalten des Receivers

        if (zap)
        {
            // Im Standby bewirkt „zap“ nichts Sichtbares (OpenWebif startet den Dienst nur im Hintergrund, und beim Aufwecken
            // stellt Enigma2 den Sender von vor dem Standby wieder her): nicht schalten, sondern einmal darauf hinweisen
            if (await _api.GetStandbyAsync())
            {
                _receiverStandby = true;
                if (!_standbyNotified) { _standbyNotified = true; Notify(Loc.T("msg_receiver_standby")); }
            }
            else
            {
                _receiverStandby = false;
                _lastZapAt = DateTime.Now;
                await ZapReceiverAsync(c);
            }
        }
    }

    /// <summary>
    /// Schaltet den Receiver um und prüft per getcurrent, ob er den Sender übernommen hat.
    /// Das Umschalten dauert (Tuner, Entschlüsselung): erst nach 2 s, dann bis zu 8 s lang jede Sekunde prüfen.
    /// Nur wenn der Receiver danach noch nicht auf dem Sender steht, wird der Befehl einmal wiederholt.
    /// </summary>
    async Task ZapReceiverAsync(Channel c)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (_api == null) return;

            try { await _api.ZapAsync(c.Ref); }
            catch (Exception ex) when (attempt == 1) { Notify(Loc.T("msg_zap_failed", Short(ex))); return; }
            catch { /* z. B. Zeitüberschreitung: der Receiver kann trotzdem umgeschaltet haben -> unten prüfen */ }

            for (int i = 0; i < 8; i++)
            {
                _lastZapAt = DateTime.Now;                  // Polling soll das Ergebnis nicht überschreiben
                await Task.Delay(i == 0 ? 2000 : 1000);
                if (_api == null || !ReferenceEquals(_zapTarget, c)) return;   // inzwischen anderer Sender gewählt

                try
                {
                    var reported = await _api.GetCurrentAsync();
                    if (reported is { } r && SameService(c, r.Ref, r.Name)) return;   // übernommen
                }
                catch { /* beim nächsten Durchlauf erneut */ }
            }
        }

        if (ReferenceEquals(_zapTarget, c)) Notify(Loc.T("msg_receiver_not_switching"));
    }

    static string NameKey(string name) =>
        new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    /// <summary>
    /// Ist der vom Receiver gemeldete Dienst dieser Eintrag? Erst über die Referenz, sonst über den Namen:
    /// bei Alternativen-Gruppen steht im Bouquet eine Gruppen-Referenz, der Receiver meldet aber den
    /// tatsächlich laufenden Dienst (andere Referenz, gleicher Sendername).
    /// </summary>
    static bool SameService(Channel c, string reportedRef, string reportedName)
    {
        if (ServiceRef.Key(c.Ref) == ServiceRef.Key(reportedRef)) return true;
        var a = NameKey(c.Name);
        return a.Length > 0 && a == NameKey(reportedName);
    }

    Channel? FindChannelByName(string name)
    {
        var key = NameKey(name);
        if (key.Length == 0) return null;

        if (_bouquets.Count > 0 && _services.TryGetValue(_bouquets[_bouquet].Ref, out var cur))
        {
            var f = cur.FirstOrDefault(c => NameKey(c.Name) == key);
            if (f != null) return f;
        }
        foreach (var b in _bouquets)
        {
            if (!_services.TryGetValue(b.Ref, out var list)) continue;
            var f = list.FirstOrDefault(c => NameKey(c.Name) == key);
            if (f != null) return f;
        }
        return null;
    }

    string StreamUrl(Channel c)
    {
        var auth = string.IsNullOrEmpty(_settings.User)
            ? ""
            : $"{Uri.EscapeDataString(_settings.User)}:{Uri.EscapeDataString(_settings.Password)}@";
        return $"http://{auth}{_settings.Host}:{_settings.StreamPort}/{c.Ref}";
    }

    async Task ZapAsync(int delta)
    {
        if (_api == null || _bouquets.Count == 0) return;
        try
        {
            var list = Sorted(await GetChannelsAsync(_bouquet));
            if (list.Count == 0) return;

            int i = Current == null ? -1
                : list.FindIndex(c => ServiceRef.Key(c.Ref) == ServiceRef.Key(Current.Ref));
            i = i < 0 ? (delta > 0 ? 0 : list.Count - 1) : (i + delta + list.Count) % list.Count;
            SetChannel(list[i]);
        }
        catch (Exception ex) { Notify(Loc.T("msg_list_error", Short(ex))); }
    }
}
