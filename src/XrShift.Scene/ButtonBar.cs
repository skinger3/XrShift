using System.Numerics;

namespace XrShift.Scene;

/// <summary>A button on a <see cref="ButtonBar"/>: its number (in reading order) and where it is, in picture pixels.</summary>
public readonly record struct BarButton(int Index, string Label, float X, float Y, float Width, float Height)
{
    public bool Contains(Vector2 p) => p.X >= X && p.X < X + Width && p.Y >= Y && p.Y < Y + Height;
}

/// <summary>
/// A flat panel of buttons standing in the room, facing the eyes: the controls that appear under a screen when you
/// look just below it, and the start card. Rows of buttons, an optional title line on top. This class is the
/// geometry only: where it stands, its buttons, and which button a direction from the eyes points at.
/// </summary>
public sealed class ButtonBar
{
    public const float PixelsPerDeg = 48f;
    const float Margin = 14, Gap = 12, TitleHeight = 64;

    public float YawDeg { get; }
    public float PitchDeg { get; }
    public float WidthDeg { get; }
    public float HeightDeg { get; }
    public string? Title { get; }
    public int PictureWidth { get; }
    public int PictureHeight { get; }
    public IReadOnlyList<BarButton> Buttons { get; }

    /// <param name="rows">Button labels, row by row.</param>
    /// <param name="rowHeightDeg">How tall one row of buttons looks.</param>
    public ButtonBar(IReadOnlyList<IReadOnlyList<string>> rows, float widthDeg, float rowHeightDeg, float yawDeg, float pitchDeg, string? title = null)
    {
        YawDeg = yawDeg;
        PitchDeg = pitchDeg;
        WidthDeg = widthDeg;
        Title = title;
        PictureWidth = (int)MathF.Round(widthDeg * PixelsPerDeg);
        float rowH = rowHeightDeg * PixelsPerDeg;
        float top = Margin + (title is null ? 0 : TitleHeight);
        PictureHeight = (int)MathF.Round(top + rows.Count * rowH + (rows.Count - 1) * Gap + Margin);
        HeightDeg = PictureHeight / PixelsPerDeg;
        var buttons = new List<BarButton>();
        int index = 0;
        for (int r = 0; r < rows.Count; r++)
        {
            IReadOnlyList<string> row = rows[r];
            if (row.Count == 0) continue;
            float w = (PictureWidth - 2 * Margin - (row.Count - 1) * Gap) / row.Count;
            for (int c = 0; c < row.Count; c++)
                buttons.Add(new BarButton(index++, row[c], Margin + c * (w + Gap), top + r * (rowH + Gap), w, rowH));
        }
        Buttons = buttons;
    }

    /// <summary>The controls bar's rows: screen controls on top, media and brightness (the cinema controls) below.</summary>
    public static readonly IReadOnlyList<IReadOnlyList<string>> ScreenRows =
    [
        ["Move", "Closer", "Farther", "Smaller", "Bigger", "Turn", "Shape", "Hide"],
        ["Play / pause", "Volume −", "Volume +", "Dimmer", "Brighter"],
    ];
    public const float ScreenBarWidthDeg = 34f, ScreenBarRowDeg = 2.4f;

    /// <summary>The controls bar just under a screen (given as the screen and the panel it makes).</summary>
    public static ButtonBar Under(ScreenSpec spec, Panel panel)
    {
        float halfHeight = MathF.Atan2(panel.Height / 2f, MathF.Max(panel.Distance, 0.05f)) * 180f / MathF.PI;
        var probe = new ButtonBar(ScreenRows, ScreenBarWidthDeg, ScreenBarRowDeg, 0, 0);
        float pitch = spec.PitchDeg - halfHeight - 0.8f - probe.HeightDeg / 2f;
        return new ButtonBar(ScreenRows, ScreenBarWidthDeg, ScreenBarRowDeg, spec.YawDeg, pitch);
    }

    /// <summary>The card shown at start when XR Home has been used: carry on with your screens, or go to Home.</summary>
    public static ButtonBar StartCard(float yawDeg, float pitchDeg) => new([["Resume", "Home"]], 26f, 3.6f, yawDeg, pitchDeg, "Welcome back");

    public Quaternion Rotation => Quaternion.CreateFromYawPitchRoll(YawDeg * MathF.PI / 180f, PitchDeg * MathF.PI / 180f, 0);

    /// <summary>Where a direction from the eyes meets the bar, in picture pixels (outside the picture if it misses), or null if it points away.</summary>
    public Vector2? Spot(Vector3 eyeDirection)
    {
        Vector3 local = Vector3.Transform(eyeDirection, Quaternion.Conjugate(Rotation));
        if (local.Z >= -1e-4f) return null;
        float halfW = MathF.Tan(WidthDeg / 2f * MathF.PI / 180f), halfH = MathF.Tan(HeightDeg / 2f * MathF.PI / 180f);
        float x = local.X / -local.Z, y = local.Y / -local.Z;
        return new Vector2((x / halfW + 1) / 2 * PictureWidth, (1 - y / halfH) / 2 * PictureHeight);
    }

    /// <summary>The direction points at the bar, or within <paramref name="marginDeg"/> of it.</summary>
    public bool Covers(Vector3 eyeDirection, float marginDeg = 0)
    {
        if (Spot(eyeDirection) is not { } p) return false;
        float m = marginDeg * PixelsPerDeg;
        return p.X >= -m && p.X <= PictureWidth + m && p.Y >= -m && p.Y <= PictureHeight + m;
    }

    /// <summary>The button a direction from the eyes points at, or null.</summary>
    public BarButton? ButtonAt(Vector3 eyeDirection) =>
        Spot(eyeDirection) is { } p ? Buttons.Cast<BarButton?>().FirstOrDefault(b => b!.Value.Contains(p)) : null;
}
