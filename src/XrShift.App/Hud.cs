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

    /// <summary>Everything the heads-up display can show. The app fills in the glasses' state, the assistant and the timer.</summary>
    public sealed record Reading(string Time, string Date, int? BatteryPercent, bool Charging, string Playing, double Cpu, double Gpu)
    {
        public float Seconds { get; init; }
        public int Parts { get; init; } = HudParts.All;
        public string Mode { get; init; } = "";
        public string Profile { get; init; } = "";
        public double Fps { get; init; }
        public double LatencyMs { get; init; }
        public bool Listening { get; init; }
        public string Heard { get; init; } = "";
        public string Reply { get; init; } = "";
        public TimeSpan? TimerLeft { get; init; }
        public double TimerTotal { get; init; }
    }

    public Reading Now()
    {
        DateTime now = DateTime.Now;
        PowerStatus power = SystemInformation.PowerStatus;
        int? battery = power.BatteryChargeStatus.HasFlag(BatteryChargeStatus.NoSystemBattery) || power.BatteryLifePercent > 1f
            ? null : (int)MathF.Round(power.BatteryLifePercent * 100f);
        return new Reading(now.ToString("t", CultureInfo.CurrentCulture), now.ToString("ddd d MMM", CultureInfo.CurrentCulture),
            battery, power.PowerLineStatus == PowerLineStatus.Online, _playing, _perf.LastCpu, _perf.LastGpu) { Seconds = now.Second };
    }

    /// <summary>What is playing now, as last read ("" when nothing is).</summary>
    public string Playing => _playing;

    /// <summary>Asks the app that is playing to pause, play, toggle, or skip ("pause", "play", "toggle", "next", "previous").</summary>
    public async Task<bool> Media(string what)
    {
        try
        {
            _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            GlobalSystemMediaTransportControlsSession? session = _manager.GetCurrentSession();
            if (session is null) return false;
            return what switch
            {
                "pause" => await session.TryPauseAsync(),
                "play" => await session.TryPlayAsync(),
                "next" => await session.TrySkipNextAsync(),
                "previous" => await session.TrySkipPreviousAsync(),
                _ => await session.TryTogglePlayPauseAsync(),
            };
        }
        catch (Exception e)
        {
            Log.Line("Media control: " + e.Message);
            return false;
        }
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

/// <summary>The parts of the heads-up display, as flags (kept in view.txt as hudparts).</summary>
internal static class HudParts
{
    public const int Clock = 1, System = 2, Media = 4, Assistant = 8, Glasses = 16, Timer = 32;
    public const int All = Clock | System | Media | Assistant | Glasses | Timer;

    public static readonly (int Flag, string Name, string Hint)[] Named =
    [
        (Clock, "Clock", "The time with a seconds ring, and the date. Top left."),
        (System, "System", "Processor, graphics and battery as rings. Top right; they turn amber when high or low."),
        (Glasses, "Glasses", "Follow or stationary, the profile, frames per second and delay. Top centre."),
        (Media, "Now playing", "The song or video playing in any app. Bottom left."),
        (Assistant, "Assistant", "Voice: listening or not, what it heard and its answer. Bottom right."),
        (Timer, "Timer", "A countdown under the clock: say \"Shift, timer five minutes\"."),
    ];
}
