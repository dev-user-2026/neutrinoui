using Avalonia.Input;

namespace NeutrinoUI;

public sealed partial class MainViewModel
{
    // ───────────── Sender & EPG laden ─────────────

    DateTime? _cacheSavedAt;     // Zeitpunkt der lokalen Kopie der Senderlisten

    /// <summary>
    /// Senderlisten bereitstellen: Es wird immer die lokale Kopie verwendet. Nur wenn es (noch) keine gibt oder
    /// <paramref name="reload"/> gesetzt ist, werden Bouquets, deren Sender und „Alle Kanäle“ vom Receiver geladen
    /// und die Kopie neu geschrieben.
    /// </summary>
    async Task EnsureChannelListsAsync(bool reload)
    {
        if (!reload && ChannelCache.Load(_settings) is { } cache)
        {
            _bouquets = cache.Bouquets;
            _services.Clear();
            foreach (var (key, list) in cache.Services)
                _services[key] = list.Select(c => new Channel { Number = c.Number, Name = c.Name, Ref = c.Ref, BouquetRef = c.BouquetRef }).ToList();
            _cacheSavedAt = cache.SavedAt;
            SyncFavoritesBouquet();
            return;
        }

        var bouquets = await _api!.GetBouquetsAsync();
        if (bouquets.Count == 0) throw new InvalidOperationException(Loc.T("err_no_bouquets"));

        _bouquets = bouquets;
        _services.Remove(AllRef);                 // frisch vom Receiver holen
        await LoadAllBouquetsAsync();
        try { await LoadAllServicesAsync(); }
        catch { /* „Alle Kanäle“ wird dann beim ersten Öffnen geladen */ }

        _cacheSavedAt = DateTime.Now;
        ChannelCache.Save(_settings, _bouquets, _services, _cacheSavedAt.Value);
        SyncFavoritesBouquet();
    }

    /// <summary>Menü „Senderlisten neu laden“ / F2 in der Kanalliste: Listen vom Receiver holen und die lokale Kopie ersetzen.</summary>
    public async Task ReloadChannelListsAsync()
    {
        if (_api == null) { Notify(Loc.T("msg_not_connected")); return; }
        Notify(Loc.T("msg_lists_reloading"));

        var bouquetRef = _bouquets.Count > 0 ? _bouquets[Math.Min(_bouquet, _bouquets.Count - 1)].Ref : null;
        var currentRef = Current?.Ref;
        var selectedRef = (ChannelPager.Selected?.Tag as Channel)?.Ref;
        try { await EnsureChannelListsAsync(reload: true); }
        catch (Exception ex) { Notify(Loc.T("msg_list_error", Short(ex))); return; }

        _bouquet = Math.Max(0, _bouquets.FindIndex(b => b.Ref == bouquetRef));
        _detailChannel = null;
        _hoverChannel = null;
        if (currentRef != null && FindChannel(currentRef) is { } cur) Current = cur;   // Sender-Objekte stammen jetzt aus der neuen Liste
        Raise(nameof(BouquetName)); Raise(nameof(SortText));

        if (Mode == UiMode.ChannelList)
        {
            var sel = selectedRef != null ? FindChannel(selectedRef) : null;
            await ReloadListAsync(sel ?? Current, ChannelPager.Index, refreshEpg: true);
        }
        Notify(Loc.T("msg_lists_reloaded", _bouquets.Count, _services.Where(kv => kv.Key != AllRef).Sum(kv => kv.Value.Count)));
    }

    async Task<List<Channel>> GetChannelsAsync(int bouquetIndex)
    {
        var b = _bouquets[bouquetIndex];
        if (!_services.TryGetValue(b.Ref, out var cached))
        {
            await LoadAllBouquetsAsync();
            cached = _services[b.Ref];
        }
        return cached;
    }

    /// <summary>
    /// Lädt die Sender aller Bouquets und nummeriert sie durchgängig (Bouquet 1: 1…n, Bouquet 2: n+1…).
    /// Dafür müssen alle Bouquets bekannt sein, deshalb werden sie gemeinsam geladen.
    /// </summary>
    async Task LoadAllBouquetsAsync()
    {
        var api = _api!;
        var real = _bouquets.Where(b => b.Ref != AllRef).ToList();
        using var gate = new SemaphoreSlim(4);   // den Receiver nicht mit parallelen Anfragen überlasten

        var results = await Task.WhenAll(real.Select(async b =>
        {
            await gate.WaitAsync();
            try { return await api.GetServicesAsync(b.Ref); }
            catch { return new List<(string Ref, string Name)>(); }
            finally { gate.Release(); }
        }));

        _services.TryGetValue(AllRef, out var allServices);   // die Liste "Alle Kanäle" bleibt erhalten
        _services.Clear();
        if (allServices != null) _services[AllRef] = allServices;
        int number = 1;
        for (int i = 0; i < real.Count; i++)
        {
            var list = new List<Channel>();
            foreach (var (sref, name) in results[i])
            {
                if (ServiceRef.IsMarker(sref)) continue;
                list.Add(new Channel { Number = number++, Name = name, Ref = sref, BouquetRef = real[i].Ref });
            }
            _services[real[i].Ref] = list;
        }
    }

    Channel? FindChannel(string sref)
    {
        var norm = ServiceRef.Key(sref);
        if (_bouquets.Count > 0 && _services.TryGetValue(_bouquets[_bouquet].Ref, out var cur))
        {
            var f = cur.FirstOrDefault(c => ServiceRef.Key(c.Ref) == norm);
            if (f != null) return f;
        }
        return _services.Values.SelectMany(x => x).FirstOrDefault(c => ServiceRef.Key(c.Ref) == norm);
    }

    List<Channel> Sorted(List<Channel> list) =>
        (_sortByName || ViewingAll   // "Alle Kanäle" immer alphabetisch, ohne Rücksicht auf Bouquets
            ? list.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Number)
            : list.OrderBy(c => c.Number)).ToList();

    Task LoadBulkEpgAsync(int bouquetIndex) => LoadBulkEpgForAsync(bouquetIndex);

    /// <summary>"Alle Kanäle": Jetzt/Nächste aller Bouquets laden (höchstens 3 Anfragen parallel).</summary>
    async Task LoadBulkEpgAllAsync()
    {
        if (_api == null || !_services.TryGetValue(AllRef, out var list)) return;
        try { await LoadBulkEpgAsync(AllServicesRef, list); }
        catch { /* ohne EPG-Daten bleiben die Balken leer */ }
        _lastBulk = DateTime.Now;
    }

    async Task<List<Channel>> GetAllChannelsAsync()
    {
        if (!_services.TryGetValue(AllRef, out var cached))
        {
            await LoadAllServicesAsync();
            cached = _services[AllRef];
        }
        return cached;
    }

    /// <summary>Lädt alle Dienste des Receivers (kann einige tausend Einträge enthalten).</summary>
    async Task LoadAllServicesAsync()
    {
        var items = await _api!.GetServicesAsync(AllServicesRef);
        var list = new List<Channel>(items.Count);
        int number = 1;
        foreach (var (sref, name) in items)
        {
            if (ServiceRef.IsMarker(sref) || string.IsNullOrWhiteSpace(name)) continue;
            list.Add(new Channel { Number = number++, Name = name, Ref = sref });   // ohne Bouquet-Zuordnung
        }
        _services[AllRef] = list;
    }

    async Task LoadBulkEpgForAsync(int bouquetIndex)
    {
        if (_api == null) return;
        var list = await GetChannelsAsync(bouquetIndex);
        await LoadBulkEpgAsync(_bouquets[bouquetIndex].Ref, list);
    }

    async Task LoadBulkEpgAsync(string bRef, List<Channel> list)
    {
        if (_api == null) return;

        var items = (await _api.GetEpgBulkAsync("epgnow", bRef))
            .Concat(await _api.GetEpgBulkAsync("epgnext", bRef))
            .GroupBy(i => ServiceRef.Key(i.ServiceRef))
            .ToDictionary(g => g.Key, g => g.Select(i => i.Event).OrderBy(e => e.Start).ToList());

        foreach (var c in list)
        {
            if (c.EpgLoaded) continue;
            if (!items.TryGetValue(ServiceRef.Key(c.Ref), out var events)) continue;
            c.Events.Clear();
            c.Events.AddRange(events);
        }

        _lastBulk = DateTime.Now;
    }

    async Task LoadEpgAsync(Channel c)
    {
        if (_api == null) return;
        try
        {
            var events = await _api.GetEpgServiceAsync(c.Ref);
            if (events.Count > 0)
            {
                c.Events.Clear();
                c.Events.AddRange(events.OrderBy(e => e.Start));
                c.EpgLoaded = true;
            }
        }
        catch { /* EPG ist optional */ }
        c.EpgLoadedAt = DateTime.Now;

        if (Current != null && ServiceRef.Key(Current.Ref) == ServiceRef.Key(c.Ref)) RefreshInfo();
        if (Mode == UiMode.Epg && ReferenceEquals(_epgChannel, c)) BuildEpgRows(c);
        if (Mode == UiMode.ChannelList && (ReferenceEquals(_detailChannel, c) || ReferenceEquals(_hoverChannel, c))) RefreshDetail();
    }
}
