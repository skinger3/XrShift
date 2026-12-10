using System.Numerics;

namespace XrShift.Scene;

/// <summary>Ready-made ways to share the picture the glasses hold still (stationary) between screens.</summary>
public enum CanvasPreset
{
    /// <summary>One screen as big as fits; the others hidden.</summary>
    One,
    /// <summary>Two screens side by side, each half the picture.</summary>
    Two,
    /// <summary>Three screens side by side, a third each.</summary>
    Three,
    /// <summary>A main screen on two thirds of the picture, up to two more stacked beside it.</summary>
    MainAndSide,
    /// <summary>Four screens, two above two.</summary>
    Grid,
}

/// <summary>
/// Stationary mode, done the way the glasses' own makers do it: the glasses hold one flat picture still in the
/// room (16:9, or 32:9 in their UltraWide mode) and XrShift lays its screens out on that picture like windows on a
/// monitor. Nothing glides or turns, so screens never move by themselves, and each is a sharp, flat rectangle.
/// Places are kept as directions (yaw + = left, pitch + = up) so looking, pointing and hands all agree with what
/// you see; this class turns them into pixels on the picture and back.
/// </summary>
public static class CanvasLayout
{
    /// <summary>Gap between screens, and the margin kept along the picture's edges, in its pixels.</summary>
    public const float Gap = 16f, Margin = 10f;
    const float DegToRad = MathF.PI / 180f;

    /// <summary>A screen's place on the held picture, in its pixels from the middle: X right, Y up; W, H its size.</summary>
    public readonly record struct Box(float X, float Y, float W, float H)
    {
        public float Left => X - W / 2f;
        public float Right => X + W / 2f;
        public float Top => Y + H / 2f;
        public float Bottom => Y - H / 2f;
        public bool Contains(Vector2 p) => p.X >= Left && p.X <= Right && p.Y >= Bottom && p.Y <= Top;
    }

    /// <summary>
    /// How XrShift draws the held picture: always with the One Pro's own pixel size (its default 171 inches at 4 m
    /// over 1920 pixels), whatever the picture's shape (16:9, 21:9, 32:9, 16:18). So screens, bars and messages
    /// keep the same size on the picture whatever the glasses' menu says; that menu only changes how big the whole
    /// picture looks, as it does for Windows' own desktop. Its numbers only line up looking and pointing (see Gaze).
    /// </summary>
    public static readonly float NominalFocal = 960f / (171f * 0.0254f * 16f / MathF.Sqrt(337f) / 8f);

    /// <summary>The held picture as XrShift draws it, for a picture of this many pixels.</summary>
    public static DisplayOptics Held(int width, int height) =>
        DisplayOptics.HeldCanvas(width, height, 2f * MathF.Atan(width / 2f / NominalFocal) / DegToRad);

    /// <summary>
    /// Where you look, on the picture as XrShift draws it. 'gain' is how much bigger a pixel of the picture is
    /// than XrShift's own (1 with the glasses' menu at its default); a gaze 10 degrees right then lands on the
    /// pixel you really see there. Roll is kept.
    /// </summary>
    public static Quaternion Gaze(Quaternion look, float gain)
    {
        if (MathF.Abs(gain - 1f) < 1e-3f) return look;
        Vector3 ahead = Vector3.Transform(-Vector3.UnitZ, look);
        Vector3 to = Gaze(ahead, gain);
        Vector3 axis = Vector3.Cross(ahead, to);
        if (axis.LengthSquared() < 1e-12f) return look;
        return Quaternion.Normalize(new Quaternion(axis, 1f + Vector3.Dot(ahead, to))) * look;
    }

    /// <summary>The same for a direction.</summary>
    public static Vector3 Gaze(Vector3 direction, float gain)
    {
        if (MathF.Abs(gain - 1f) < 1e-3f || direction.Z > -0.05f) return direction;
        float along = -direction.Z;
        return Vector3.Normalize(new Vector3(direction.X / along * gain, direction.Y / along * gain, -1f));
    }

    /// <summary>Where a direction meets the held picture, in pixels from its middle (X right, Y up).</summary>
    public static Vector2 PixelOf(float yawDeg, float pitchDeg, DisplayOptics canvas)
    {
        float f = canvas.FocalPixels;
        float yaw = Math.Clamp(yawDeg, -85f, 85f) * DegToRad, pitch = Math.Clamp(pitchDeg, -85f, 85f) * DegToRad;
        return new Vector2(-f * MathF.Tan(yaw), f * MathF.Tan(pitch) / MathF.Cos(yaw));
    }

    /// <summary>The direction to a spot on the held picture, from its pixels from the middle.</summary>
    public static (float Yaw, float Pitch) AnglesOf(Vector2 pixel, DisplayOptics canvas)
    {
        float f = canvas.FocalPixels;
        float yaw = MathF.Atan(-pixel.X / f);
        return (yaw / DegToRad, MathF.Atan(pixel.Y * MathF.Cos(yaw) / f) / DegToRad);
    }

    /// <summary>The whole held picture, less its margin.</summary>
    public static Box Whole(DisplayOptics canvas) => new(0, 0, canvas.Width - 2 * Margin, canvas.Height - 2 * Margin);

    /// <summary>Where a screen is on the held picture.</summary>
    public static Box BoxOf(ScreenSpec s, int pictureWidth, int pictureHeight, DisplayOptics canvas)
    {
        Vector2 at = PixelOf(s.YawDeg, s.PitchDeg, canvas);
        return new Box(at.X, at.Y, s.Scale * Math.Max(pictureWidth, 1), s.Scale * Math.Max(pictureHeight, 1));
    }

    /// <summary>The screen moved so its middle is at a spot on the held picture, same size.</summary>
    public static ScreenSpec MoveTo(ScreenSpec s, Vector2 middle, DisplayOptics canvas)
    {
        (float yaw, float pitch) = AnglesOf(middle, canvas);
        return s with { YawDeg = yaw, PitchDeg = pitch };
    }

    /// <summary>The screen as big as fits inside a box (keeping its shape), in the middle of it.</summary>
    public static ScreenSpec Fill(ScreenSpec s, Box box, int pictureWidth, int pictureHeight, DisplayOptics canvas)
    {
        float scale = MathF.Min(box.W / Math.Max(pictureWidth, 1), box.H / Math.Max(pictureHeight, 1));
        return MoveTo(s, new Vector2(box.X, box.Y), canvas) with { Scale = Math.Clamp(scale, 0.2f, 3f), Visible = true };
    }

    /// <summary>
    /// The screen pulled onto the held picture: no bigger than it, and moved in from the edge just enough to be
    /// wholly on it. A screen half off the picture would be cut off, since the glasses show nothing beyond it.
    /// </summary>
    public static ScreenSpec Within(ScreenSpec s, int pictureWidth, int pictureHeight, DisplayOptics canvas)
    {
        Box all = Whole(canvas), box = BoxOf(s, pictureWidth, pictureHeight, canvas);
        float shrink = MathF.Min(1f, MathF.Min(all.W / box.W, all.H / box.H));
        if (shrink < 1f) box = box with { W = box.W * shrink, H = box.H * shrink };
        float x = Math.Clamp(box.X, all.Left + box.W / 2f, all.Right - box.W / 2f);
        float y = Math.Clamp(box.Y, all.Bottom + box.H / 2f, all.Top - box.H / 2f);
        if (shrink >= 1f && MathF.Abs(x - box.X) < 0.5f && MathF.Abs(y - box.Y) < 0.5f) return s;
        return MoveTo(s, new Vector2(x, y), canvas) with { Scale = Math.Clamp(s.Scale * shrink, 0.2f, 3f) };
    }

    /// <summary>Every shown screen wholly on the held picture. Returns the same object when nothing had to move.</summary>
    public static Layout KeepOn(Layout layout, Func<ScreenSpec, (int Width, int Height)> pictureSize, DisplayOptics canvas)
    {
        bool changed = false;
        var screens = layout.Screens.Select(s =>
        {
            if (!s.Visible || s.FollowsMe) return s;
            (int w, int h) = pictureSize(s);
            ScreenSpec on = Within(s, w, h, canvas);
            changed |= !ReferenceEquals(on, s);
            return on;
        }).ToList();
        return changed ? layout with { Screens = screens } : layout;
    }

    /// <summary>
    /// The held picture's angle changed (its size or distance in the glasses' menu): every screen keeps its place
    /// and size on the picture, which is what you see, rather than its direction.
    /// </summary>
    public static Layout Rescaled(Layout layout, DisplayOptics from, DisplayOptics to) =>
        from == to ? layout : layout with
        {
            Screens = layout.Screens.Select(s =>
            {
                (float yaw, float pitch) = AnglesOf(PixelOf(s.YawDeg, s.PitchDeg, from), to);
                return s with { YawDeg = yaw, PitchDeg = pitch };
            }).ToList(),
        };

    /// <summary>The places a preset makes, in the order the screens fill them (the main screen first).</summary>
    public static IReadOnlyList<Box> Slots(CanvasPreset preset, DisplayOptics canvas)
    {
        Box all = Whole(canvas);
        List<Box> Columns(int n)
        {
            float w = (all.W - Gap * (n - 1)) / n;
            return Enumerable.Range(0, n).Select(i => new Box(all.Left + w / 2f + i * (w + Gap), 0, w, all.H)).ToList();
        }
        switch (preset)
        {
            case CanvasPreset.One:
                return [all];
            case CanvasPreset.Two:
                return Columns(2);
            case CanvasPreset.Three:
            {
                List<Box> three = Columns(3);
                return [three[1], three[0], three[2]]; // the main screen in the middle
            }
            case CanvasPreset.MainAndSide:
            {
                float mainW = (all.W - Gap) * 2f / 3f, sideW = all.W - Gap - mainW, sideH = (all.H - Gap) / 2f;
                float sideX = all.Right - sideW / 2f;
                return
                [
                    new Box(all.Left + mainW / 2f, 0, mainW, all.H),
                    new Box(sideX, all.Top - sideH / 2f, sideW, sideH),
                    new Box(sideX, all.Bottom + sideH / 2f, sideW, sideH),
                ];
            }
            default:
            {
                float w = (all.W - Gap) / 2f, h = (all.H - Gap) / 2f;
                return
                [
                    new Box(all.Left + w / 2f, all.Top - h / 2f, w, h),
                    new Box(all.Right - w / 2f, all.Top - h / 2f, w, h),
                    new Box(all.Left + w / 2f, all.Bottom + h / 2f, w, h),
                    new Box(all.Right - w / 2f, all.Bottom + h / 2f, w, h),
                ];
            }
        }
    }

    /// <summary>
    /// Lays the screens out on the held picture. The main screen (or the one nearest the middle) takes the first
    /// place, the rest follow left to right; hidden screens are brought back to fill empty places, and screens left
    /// over are hidden (not removed). Screens that follow you are left alone.
    /// </summary>
    public static Layout Arrange(Layout layout, CanvasPreset preset, Func<ScreenSpec, (int Width, int Height)> pictureSize,
        DisplayOptics canvas, string? mainId = null)
    {
        List<ScreenSpec> roomy = layout.Screens.Where(s => !s.FollowsMe).ToList();
        if (roomy.Count == 0) return layout;
        IReadOnlyList<Box> slots = Slots(preset, canvas);
        ScreenSpec main = roomy.FirstOrDefault(s => s.Id == mainId && s.Visible)
            ?? roomy.Where(s => s.Visible).OrderBy(s => MathF.Abs(s.YawDeg) + MathF.Abs(s.PitchDeg)).FirstOrDefault()
            ?? roomy.FirstOrDefault(s => s.Id == mainId) ?? roomy[0];
        List<ScreenSpec> order =
        [
            main,
            .. roomy.Where(s => s.Id != main.Id && s.Visible).OrderByDescending(s => s.YawDeg),
            .. roomy.Where(s => s.Id != main.Id && !s.Visible),
        ];
        // Places in the order they are on the picture, left to right, for the screens after the main one.
        List<Box> rest = slots.Skip(1).OrderBy(b => b.X).ThenByDescending(b => b.Y).ToList();
        var placed = new Dictionary<string, ScreenSpec>();
        for (int i = 0; i < order.Count; i++)
        {
            ScreenSpec s = order[i];
            if (i >= slots.Count) { placed[s.Id] = s with { Visible = false }; continue; }
            Box box = i == 0 ? slots[0] : rest[i - 1];
            (int w, int h) = pictureSize(s);
            placed[s.Id] = Fill(s, box, w, h, canvas);
        }
        return layout with { Screens = layout.Screens.Select(s => placed.TryGetValue(s.Id, out ScreenSpec? p) ? p : s).ToList() };
    }

    /// <summary>The preset after this one, for "next layout"; a single screen skips the ones that need more.</summary>
    public static CanvasPreset Next(CanvasPreset now, int screens) =>
        screens <= 1 ? CanvasPreset.One : (CanvasPreset)(((int)now + 1) % (screens >= 4 ? 5 : screens >= 3 ? 4 : 2));

    /// <summary>
    /// Snapping while a screen is dragged on the held picture: its edges and middle line up with the picture's
    /// middle and edges and with the other screens' edges, when within <paramref name="reach"/> pixels.
    /// </summary>
    public static Vector2 Snap(Box moving, IEnumerable<Box> others, DisplayOptics canvas, float reach, out bool snapped)
    {
        Box all = Whole(canvas);
        var xs = new List<float> { 0, all.Left, all.Right };
        var ys = new List<float> { 0, all.Top, all.Bottom };
        foreach (Box o in others)
        {
            xs.AddRange([o.Left - Gap, o.Right + Gap, o.X, o.Left, o.Right]);
            ys.AddRange([o.Top + Gap, o.Bottom - Gap, o.Y, o.Top, o.Bottom]);
        }
        float Best(float centre, float half, List<float> lines)
        {
            float bestShift = 0, bestDistance = reach;
            foreach (float line in lines)
                foreach (float edge in new[] { centre - half, centre, centre + half })
                {
                    float d = MathF.Abs(line - edge);
                    if (d < bestDistance) { bestDistance = d; bestShift = line - edge; }
                }
            return bestShift;
        }
        float dx = Best(moving.X, moving.W / 2f, xs), dy = Best(moving.Y, moving.H / 2f, ys);
        snapped = dx != 0 || dy != 0;
        return new Vector2(moving.X + dx, moving.Y + dy);
    }
}

/// <summary>
/// Anti-shake for Follow mode, like the glasses' own Stabilizer: the tiny, constant movements of a head at rest
/// (and the sensor's own jitter) are not followed, so screens sit still in front of you; a real turn is followed at
/// once. In between it blends, and after a small movement the view settles back over about half a second.
/// </summary>
public sealed class Steadier
{
    Quaternion? _held;

    /// <summary>Movements up to about this many degrees are smoothed away; 0 is off.</summary>
    public float Degrees { get; set; }

    public Quaternion Step(Quaternion raw, float dt)
    {
        if (Degrees <= 0 || _held is not { } held)
        {
            _held = raw;
            return raw;
        }
        float dot = MathF.Min(1f, MathF.Abs(Quaternion.Dot(held, raw)));
        float apart = 2f * MathF.Acos(dot) * 180f / MathF.PI;
        float x = Math.Clamp(apart / (2f * Degrees), 0f, 1f);
        float weight = MathF.Max(x * x * (3f - 2f * x), MathF.Min(1f, dt * 2f));
        Quaternion next = Quaternion.Normalize(Quaternion.Slerp(held, raw, weight));
        _held = next;
        return next;
    }

    public void Reset() => _held = null;
}
