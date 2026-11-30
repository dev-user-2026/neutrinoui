namespace NeutrinoUI;

public sealed record EpgEvent(DateTime Start, TimeSpan Duration, string Title, string Description)
{
    public DateTime End => Start + Duration;
    public double ProgressAt(DateTime t) => Math.Clamp((t - Start) / Duration, 0, 1) * 100;
}

public sealed record Bouquet(string Ref, string Name);

public sealed class Channel
{
    public int Number { get; init; }
    public string Name { get; init; } = "";
    public string Ref { get; init; } = "";
    public string BouquetRef { get; init; } = "";   // Bouquet, aus dem dieser Eintrag stammt

    public List<EpgEvent> Events { get; } = new();
    public bool EpgLoaded { get; set; }
    public DateTime EpgLoadedAt { get; set; }

    public EpgEvent? Now(DateTime t) => Events.FirstOrDefault(e => e.Start <= t && t < e.End);

    public EpgEvent? Next(DateTime t)
    {
        var after = Now(t)?.End ?? t;
        return Events.FirstOrDefault(e => e.Start >= after);
    }
}

public static class ServiceRef
{
    /// <summary>Vergleichbare Form einer Service-Referenz (Groß/Klein, abschließender Doppelpunkt).</summary>
    public static string Norm(string s) => s.TrimEnd(':').ToUpperInvariant();

    /// <summary>
    /// Schlüssel zum Wiedererkennen eines Dienstes. Bei DVB-Diensten (1:0:Typ:SID:TSID:ONID:Namespace:0:0:0)
    /// bleibt der Diensttyp unberücksichtigt: Bouquets speichern oft Typ 1, der Receiver meldet für denselben
    /// Sender aber z. B. Typ 19 (HD) – die vollständigen Referenzen wären dann ungleich, der laufende Sender
    /// würde in der Liste nie gefunden (und es wäre immer der erste Eintrag markiert).
    /// </summary>
    public static string Key(string s)
    {
        var parts = s.TrimEnd(':').Split(':');
        if (parts.Length >= 7 && parts.Length <= 10 && parts[0] == "1")
            return $"{parts[3]}:{parts[4]}:{parts[5]}:{parts[6]}".ToUpperInvariant();
        return Norm(s);
    }

    /// <summary>Marker/Trenner in Bouquets haben das Flag 64 im zweiten Feld.</summary>
    public static bool IsMarker(string s)
    {
        var parts = s.Split(':');
        return parts.Length > 1 && int.TryParse(parts[1], out var flags) && (flags & 64) != 0;
    }
}

/// <summary>Universelle Listenzeile für Kanalliste, Menü und EPG.</summary>
public sealed class Row : ViewModelBase
{
    string _left = "", _title = "", _right = "";
    double _progress;
    bool _showProgress, _selected, _hovered, _showStar, _isFavorite, _isPlaying, _isGrabbed;

    public string Left { get => _left; set => Set(ref _left, value); }
    public string Title { get => _title; set => Set(ref _title, value); }
    public string Right { get => _right; set => Set(ref _right, value); }
    public double Progress { get => _progress; set => Set(ref _progress, value); }
    public bool ShowProgress { get => _showProgress; set => Set(ref _showProgress, value); }
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
    public bool IsPlaying { get => _isPlaying; set => Set(ref _isPlaying, value); }
    public bool ShowStar { get => _showStar; set => Set(ref _showStar, value); }
    public bool IsGrabbed { get => _isGrabbed; set => Set(ref _isGrabbed, value); }
    public bool IsFavorite { get => _isFavorite; set { if (Set(ref _isFavorite, value)) Raise(nameof(StarBrush)); } }
    public Avalonia.Media.IBrush StarBrush => _isFavorite ? Avalonia.Media.Brushes.Gold : new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#FF9AA8C7"));

    /// <summary>Hover-Markierung (bleibt stehen, solange der Hover-Sender gilt – auch wenn die Maus im EPG-Fenster ist).</summary>
    public bool IsHovered { get => _hovered; set => Set(ref _hovered, value); }

    public Action? Action { get; set; }
    public Action? LeftAction { get; set; }
    public object? Tag { get; set; }
}
