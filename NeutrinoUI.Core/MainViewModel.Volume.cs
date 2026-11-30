namespace NeutrinoUI;

public sealed partial class MainViewModel
{
    const int FallbackStreamVolume = 50;   // Startlautstärke des lokalen Players

    /// <summary>
    /// Beim Verbinden: Ohne Stream (Receiver spielt) wird dessen Lautstärke angezeigt; im Stream-Modus gilt die lokale
    /// Lautstärke des Players (Start: <see cref="FallbackStreamVolume"/>), ohne Abgleich mit dem Receiver.
    /// </summary>
    async Task InitVolumeAsync(Enigma2Client api)
    {
        if (!UseStream)
        {
            var (vol, muted) = await api.GetVolumeAsync();
            Volume = vol;
            IsMuted = muted;
            return;
        }

        // Stream-Modus: lokale Lautstärke, keine Abstimmung mit dem Receiver
        Volume = FallbackStreamVolume;
        IsMuted = false;
        _video!.Volume = FallbackStreamVolume;
        _video.Mute = false;
    }

    void ChangeVolume(int delta)
    {
        if (IsMuted) _ = MuteAsync();
        Volume = Math.Clamp(Volume + delta, 0, 100);
        ShowVolume();
        if (UseStream) { _video!.Volume = Volume; return; }
        _volSendTimer.Stop();
        _volSendTimer.Start();
    }

    async Task SendVolumeAsync()
    {
        _volSendTimer.Stop();
        if (_api == null) return;
        try { await _api.SetVolumeAsync(Volume); }
        catch (Exception ex) { Notify(Loc.T("msg_volume_err", Short(ex))); }
    }

    async Task MuteAsync()
    {
        if (_api == null) return;
        IsMuted = !IsMuted;
        ShowVolume();
        if (UseStream) { _video!.Mute = IsMuted; return; }
        try
        {
            var (_, muted) = await _api.ToggleMuteAsync();
            IsMuted = muted;
        }
        catch (Exception ex)
        {
            IsMuted = !IsMuted;
            Notify(Loc.T("msg_mute_err", Short(ex)));
        }
    }

    void ShowVolume()
    {
        VolumeVisible = true;
        _volTimer.Stop();
        _volTimer.Start();
    }
}
