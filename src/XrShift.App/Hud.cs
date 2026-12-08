using System.Globalization;
using Windows.Media.Control;

namespace XrShift.App;

/// <summary>
/// What the heads-up strip shows: the time, the laptop's battery, what is playing, and how busy the PC is. Read on the
/// window thread once a second; the media title comes from Windows' own media controls (the same ones as the volume
/// pop-up) and is looked up in the background, so a slow answer never holds anything up.
/// </summary>
internal sealed class Hud : IDisposable
{
    readonly PerfWatch _perf;
    readonly System.Threading.Timer _media;
    GlobalSystemMediaTransportControlsSessionManager? _manager;
    volatile string _playing = "";
    bool _busy, _failed;

    public Hud(PerfWatch perf)
    {
        _perf = perf;
        _media = new System.Threading.Timer(_ => _ = ReadMedia(), null, 500, 3000);
    }

    public sealed record Reading(string Time, string Date, int? BatteryPercent, bool Charging, string Playing, double Cpu, double Gpu);

    public Reading Now()
    {
        DateTime now = DateTime.Now;
        PowerStatus power = SystemInformation.PowerStatus;
        int? battery = power.BatteryChargeStatus.HasFlag(BatteryChargeStatus.NoSystemBattery) || power.BatteryLifePercent > 1f
            ? null : (int)MathF.Round(power.BatteryLifePercent * 100f);
        return new Reading(now.ToString("t", CultureInfo.CurrentCulture), now.ToString("ddd d MMM", CultureInfo.CurrentCulture),
            battery, power.PowerLineStatus == PowerLineStatus.Online, _playing, _perf.LastCpu, _perf.LastGpu);
    }

    async Task ReadMedia()
    {
        if (_busy || _failed) return;
        _busy = true;
        try
        {
            _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            GlobalSystemMediaTransportControlsSession? session = _manager.GetCurrentSession();
            if (session is null || session.GetPlaybackInfo()?.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            {
                _playing = "";
                return;
            }
            GlobalSystemMediaTransportControlsSessionMediaProperties info = await session.TryGetMediaPropertiesAsync();
            string title = info?.Title ?? "", artist = info?.Artist ?? "";
            _playing = title.Length == 0 ? "" : artist.Length == 0 ? title : $"{title}  ·  {artist}";
        }
        catch (Exception e)
        {
            _failed = true; // Windows without media controls: the strip simply leaves it out
            Log.Line("Heads-up: what is playing is not available: " + e.Message);
        }
        finally
        {
            _busy = false;
        }
    }

    public void Dispose() => _media.Dispose();
}
