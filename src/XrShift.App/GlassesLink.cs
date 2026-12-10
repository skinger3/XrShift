using System.Globalization;

namespace XrShift.App;

/// <summary>
/// How the glasses are connected: which graphics chip their USB-C port is wired to, the picture Windows sends
/// them, and the most they offer. On a laptop with two graphics chips one USB-C port goes to the strong one and
/// another to the built-in one; the glasses work on both, but on the weak one every picture has to be copied
/// across. The glasses themselves decide their refresh rates: 120 Hz for their normal 16:9 picture, 60 Hz in
/// UltraWide and 3D (they only offer Windows 60 Hz then).
/// </summary>
internal sealed record GlassesLink(string Card, bool TwoCards, bool OnStrongCard, DisplayModes.Mode Now, int BestHzHere, int BestHz)
{
    public bool Wide => Now.Width >= Now.Height * 3;
    /// <summary>Windows runs the glasses slower than they can go at this size.</summary>
    public bool BelowBest => Now.Hz + 1 < BestHzHere;
    /// <summary>Everything is as good as this connection and this mode of the glasses allow.</summary>
    public bool Good => !BelowBest && (!TwoCards || OnStrongCard);

    public static GlassesLink? Of(DisplayInfo glasses)
    {
        if (DisplayModes.Current(glasses.DeviceName) is not { } now) return null;
        List<DisplayModes.Mode> modes = DisplayModes.Available(glasses.DeviceName);
        List<(string Adapter, string Luid, List<string> Monitors)> cards = Renderer.AdaptersAndMonitors()
            .Where(a => !a.Adapter.Contains("Basic Render", StringComparison.OrdinalIgnoreCase)).ToList();
        (string Adapter, string Luid, List<string> Monitors) mine = cards.FirstOrDefault(a =>
            a.Monitors.Contains(glasses.DeviceName, StringComparer.OrdinalIgnoreCase));
        long strong = Renderer.GameAdapterLuid();
        string strongId = string.Create(CultureInfo.InvariantCulture, $"0x{(int)(strong >> 32):x8}_0x{(uint)strong:x8}");
        bool two = cards.Select(a => a.Adapter).Distinct(StringComparer.OrdinalIgnoreCase).Count() >= 2;
        bool onStrong = mine.Luid is null || string.Equals(mine.Luid, strongId, StringComparison.OrdinalIgnoreCase)
            // The strong card can show up twice; the same name counts.
            || cards.Any(a => string.Equals(a.Luid, strongId, StringComparison.OrdinalIgnoreCase) && string.Equals(a.Adapter, mine.Adapter, StringComparison.OrdinalIgnoreCase));
        int here = modes.Where(m => m.Width == now.Width && m.Height == now.Height).Select(m => m.Hz).DefaultIfEmpty(now.Hz).Max();
        int best = modes.Select(m => m.Hz).DefaultIfEmpty(now.Hz).Max();
        return new GlassesLink(mine.Adapter ?? "an unknown graphics chip", two, onStrong, now, here, best);
    }

    /// <summary>One line for the log.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"Glasses connection: {Now} on {Card}{(TwoCards ? (OnStrongCard ? " (the strong graphics chip)" : " (the built-in graphics chip)") : "")}; they offer up to {BestHzHere} Hz at this size, {BestHz} Hz in all.");

    /// <summary>What it means, in plain words, for the settings window.</summary>
    public string Explain()
    {
        var lines = new List<string>();
        lines.Add(!TwoCards ? $"Port: wired to the {Card}."
            : OnStrongCard ? $"Right port: the {Card}, the stronger graphics chip."
            : $"Slower port: the {Card}, the built-in graphics chip; every picture is copied across. Try the other USB-C port (often the one without the Thunderbolt mark).");
        string picture = string.Create(CultureInfo.InvariantCulture, $"{Now.Width} x {Now.Height} at {Now.Hz} Hz");
        if (BelowBest)
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{picture}, though the glasses offer {BestHzHere} Hz: XrShift switches them when it starts."));
        else if (Wide)
            lines.Add($"{picture}: the most the glasses offer in UltraWide and 3D. Their normal 16:9 picture runs at 120 Hz, smoother.");
        else if (Now.Hz < 100)
            lines.Add($"{picture}: all the glasses offer on this connection; they can do 120 Hz. {(TwoCards && !OnStrongCard ? "The other USB-C port may allow it." : "Another USB-C port or a full video cable may allow it.")}");
        else
            lines.Add($"{picture}: the most the glasses can do.");
        lines.Add("Your screens update as often as the glasses refresh.");
        return string.Join("\n", lines);
    }
}
