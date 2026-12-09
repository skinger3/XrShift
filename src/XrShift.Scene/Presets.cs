namespace XrShift.Scene;

/// <summary>Ready-made arrangements of the screens in a layout.</summary>
public enum Arrangement
{
    /// <summary>Side by side at eye level, flat.</summary>
    Row,
    /// <summary>Side by side at eye level, each wrapped around the wearer so the row reads as one curved band.</summary>
    Curve,
    /// <summary>Two rows: one at eye level, one above it.</summary>
    TwoRows,
    /// <summary>One screen straight ahead at full size, the others smaller beside it.</summary>
    Focus,
    /// <summary>The chosen screen big, gently curved and straight ahead; every other screen hidden.</summary>
    Cinema,
    /// <summary>
    /// A room: the chosen screen ahead and one screen on each side of you, each at full size, so you turn to each
    /// rather than squeezing them into one view; every other screen hidden. The calm start for stationary mode.
    /// </summary>
    Room,
}

public static class Presets
{
    const float GapDeg = 2.5f, FocusSideScale = 0.6f, RoomSideDeg = 60f;

    /// <summary>
    /// Rearranges the shown screens; hidden ones keep their place. Screens keep their left-to-right order.
    /// </summary>
    /// <param name="pictureSize">The size in pixels of what a screen shows (a monitor's resolution, a window's size).</param>
    /// <param name="mainId">For <see cref="Arrangement.Focus"/>: the screen to put in front. Null = the one nearest straight ahead.</param>
    public static Layout Arrange(Layout layout, Arrangement how, Func<ScreenSpec, (int Width, int Height)> pictureSize, DisplayOptics optics, string? mainId = null)
    {
        // Left to right: yaw + is to the left.
        List<ScreenSpec> shown = layout.Screens.Where(s => s.Visible).OrderByDescending(s => s.YawDeg).ToList();
        if (shown.Count == 0) return layout;

        (float W, float H) Size(ScreenSpec s)
        {
            (int w, int h) = pictureSize(s);
            float wide = s.ToPanel(w, h, optics).AngularWidthDeg;
            return (wide, wide * Math.Max(h, 1) / Math.Max(w, 1));
        }

        var placed = new Dictionary<string, ScreenSpec>();
        void Row(IReadOnlyList<ScreenSpec> row, float pitch, bool curve)
        {
            float total = row.Sum(s => Size(s).W) + GapDeg * (row.Count - 1);
            float left = total / 2f;
            foreach (ScreenSpec s in row)
            {
                float w = Size(s).W;
                placed[s.Id] = s with { YawDeg = left - w / 2f, PitchDeg = pitch, TiltDeg = 0, CurveDeg = curve ? MathF.Min(w, 180f) : 0 };
                left -= w + GapDeg;
            }
        }

        switch (how)
        {
            case Arrangement.Row:
            case Arrangement.Curve:
                Row(shown, 0, how == Arrangement.Curve);
                break;

            case Arrangement.TwoRows:
            {
                // The screens nearest eye level stay down; the rest go up a row.
                int down = (shown.Count + 1) / 2;
                var lower = shown.OrderBy(s => MathF.Abs(s.PitchDeg)).ThenBy(s => MathF.Abs(s.YawDeg)).Take(down).ToHashSet();
                List<ScreenSpec> bottom = shown.Where(lower.Contains).ToList(), top = shown.Where(s => !lower.Contains(s)).ToList();
                Row(bottom, 0, false);
                if (top.Count > 0)
                {
                    float below = bottom.Max(s => Size(s).H) / 2f, above = top.Max(s => Size(s).H) / 2f;
                    Row(top, below + GapDeg + above, false);
                }
                break;
            }

            case Arrangement.Focus:
            {
                ScreenSpec main = shown.FirstOrDefault(s => s.Id == mainId)
                    ?? shown.OrderBy(s => MathF.Abs(s.YawDeg) + MathF.Abs(s.PitchDeg)).First();
                (int mw, int mh) = pictureSize(main);
                main = main with { Scale = ScreenSpec.ScaleToFit(mh, optics), YawDeg = 0, PitchDeg = 0, TiltDeg = 0, CurveDeg = 0 };
                placed[main.Id] = main;
                float half = Size(main).W / 2f;
                float right = -half, left = half; // the edges taken so far, in yaw
                int i = 0;
                // The others, smaller, alternating right and left of the main screen in their own order.
                foreach (ScreenSpec other in shown.Where(s => s.Id != main.Id))
                {
                    ScreenSpec small = other with { Scale = MathF.Min(other.Scale, FocusSideScale), PitchDeg = 0, TiltDeg = 0, CurveDeg = 0 };
                    float w = Size(small).W;
                    if (i++ % 2 == 0)
                    {
                        placed[other.Id] = small with { YawDeg = right - GapDeg - w / 2f };
                        right -= GapDeg + w;
                    }
                    else
                    {
                        placed[other.Id] = small with { YawDeg = left + GapDeg + w / 2f };
                        left += GapDeg + w;
                    }
                }
                break;
            }

            case Arrangement.Cinema:
            {
                // Like a cinema: one big screen ahead, wrapped a little so its edges are as near as its middle.
                ScreenSpec main = shown.FirstOrDefault(s => s.Id == mainId)
                    ?? shown.OrderBy(s => MathF.Abs(s.YawDeg) + MathF.Abs(s.PitchDeg)).First();
                (int mw, int mh) = pictureSize(main);
                placed[main.Id] = main with
                {
                    Scale = ScreenSpec.ScaleToFit(mh, optics), YawDeg = 0, PitchDeg = 0, TiltDeg = 0, TurnDeg = 0, CurveDeg = 25, Visible = true,
                };
                foreach (ScreenSpec other in shown.Where(s => s.Id != main.Id)) placed[other.Id] = other with { Visible = false };
                break;
            }

            case Arrangement.Room:
            {
                ScreenSpec main = shown.FirstOrDefault(s => s.Id == mainId)
                    ?? shown.OrderBy(s => MathF.Abs(s.YawDeg) + MathF.Abs(s.PitchDeg)).First();
                ScreenSpec Full(ScreenSpec s, float yaw) => s with
                {
                    Scale = ScreenSpec.ScaleToFit(pictureSize(s).Height, optics), YawDeg = yaw, PitchDeg = 0, TiltDeg = 0, TurnDeg = 0, CurveDeg = 0, Visible = true,
                };
                placed[main.Id] = Full(main, 0);
                // The two nearest the front go to the left and right, keeping which side they were on where they can.
                List<ScreenSpec> sides = shown.Where(s => s.Id != main.Id).OrderBy(s => MathF.Abs(s.YawDeg - main.YawDeg)).Take(2)
                    .OrderByDescending(s => s.YawDeg).ToList();
                if (sides.Count == 1) placed[sides[0].Id] = Full(sides[0], sides[0].YawDeg >= main.YawDeg ? RoomSideDeg : -RoomSideDeg);
                else if (sides.Count == 2)
                {
                    placed[sides[0].Id] = Full(sides[0], RoomSideDeg);
                    placed[sides[1].Id] = Full(sides[1], -RoomSideDeg);
                }
                foreach (ScreenSpec other in shown.Where(s => !placed.ContainsKey(s.Id))) placed[other.Id] = other with { Visible = false };
                break;
            }
        }

        return layout with
        {
            Screens = layout.Screens.Select(s => placed.TryGetValue(s.Id, out ScreenSpec? p) ? Layout.Clamp(p) : s).ToList(),
        };
    }

    /// <summary>
    /// Shrinks and centres the shown screens so all of them fit inside one view of the glasses, keeping their
    /// arrangement. For stationary mode, where the glasses hold one picture still in the room and everything
    /// must be inside it. A layout that already fits is only centred.
    /// </summary>
    public static Layout FitInView(Layout layout, Func<ScreenSpec, (int Width, int Height)> pictureSize, DisplayOptics optics, float marginDeg = 1.5f)
    {
        // A screen's angle does not shrink quite in step with its size, so a few passes settle it.
        for (int pass = 0; pass < 6; pass++) layout = FitOnce(layout, pictureSize, optics, marginDeg);
        return layout;
    }

    /// <summary>
    /// The screens for the mode being switched to (Follow or Stationary): the same screens as the mode being
    /// left, so no monitor has to be made or removed (that makes Windows rebuild every virtual monitor, and the
    /// screens flash and windows jump), each where this mode had it. A screen this mode has never placed takes
    /// its place from the other mode; so do all of them if this mode's screens are squeezed (all tiny, from
    /// gathering them into one view). Monitors only this mode had are dropped; its pinned windows are kept.
    /// </summary>
    /// <param name="leaving">The screens of the mode being left.</param>
    /// <param name="own">This mode's own saved screens, or null the first time.</param>
    public static Layout ForMode(Layout leaving, Layout? own)
    {
        if (own is null) return leaving;
        bool squeezed = IsSqueezed(own);
        static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        var screens = new List<ScreenSpec>();
        foreach (ScreenSpec s in leaving.Screens)
        {
            ScreenSpec? mine = own.Screens.FirstOrDefault(o => Same(o.Source, s.Source));
            screens.Add(mine is null ? s
                : squeezed ? mine with { YawDeg = s.YawDeg, PitchDeg = s.PitchDeg, Scale = s.Scale, Distance = s.Distance, TurnDeg = s.TurnDeg, CurveDeg = s.CurveDeg, TiltDeg = s.TiltDeg }
                : mine);
        }
        foreach (ScreenSpec o in own.Screens)
            if (o.DisplayName is null && !screens.Any(s => Same(s.Source, o.Source)))
                screens.Add(squeezed ? o with { Scale = MathF.Max(o.Scale, 0.85f), Distance = 2f } : o);
        return own with { Screens = screens };
    }

    /// <summary>
    /// Makes sure a screen is in front of you: if no shown screen is near straight ahead, the whole room turns so
    /// the main screen (or the first shown one) is ahead, at eye level, upright and facing you. Screens keep their
    /// places relative to each other. Returns the same object when a screen is already in front.
    /// </summary>
    public static Layout FacingYou(Layout layout, string? mainId = null, float nearDeg = 25f)
    {
        List<ScreenSpec> shown = layout.Screens.Where(s => s.Visible && !s.FollowsMe).ToList();
        if (shown.Count == 0) return layout;
        if (shown.Any(s => MathF.Abs(MathF.IEEERemainder(s.YawDeg, 360f)) <= nearDeg && MathF.Abs(s.PitchDeg) <= nearDeg)) return layout;
        ScreenSpec main = shown.FirstOrDefault(s => s.Id == mainId) ?? shown[0];
        float turn = main.YawDeg;
        var screens = layout.Screens.Select(s =>
        {
            if (s.FollowsMe) return s;
            ScreenSpec turned = s with { YawDeg = MathF.IEEERemainder(s.YawDeg - turn, 360f) };
            return s.Id == main.Id && ReferenceEquals(s, main)
                ? turned with { YawDeg = 0, PitchDeg = Math.Clamp(s.PitchDeg, -10f, 5f), TiltDeg = 0, TurnDeg = 0, CurveDeg = MathF.Min(s.CurveDeg, 20f) }
                : turned;
        }).ToList();
        return layout with { Screens = screens };
    }

    /// <summary>The shown screens are squeezed together: on average under a third of their natural size.</summary>
    public static bool IsSqueezed(Layout layout)
    {
        List<ScreenSpec> shown = layout.Screens.Where(s => s.Visible).ToList();
        return shown.Count >= 2 && shown.Average(s => s.Scale) < 0.35f;
    }

    static Layout FitOnce(Layout layout, Func<ScreenSpec, (int Width, int Height)> pictureSize, DisplayOptics optics, float marginDeg)
    {
        List<ScreenSpec> shown = layout.Screens.Where(s => s.Visible).ToList();
        if (shown.Count == 0) return layout;
        float left = float.MinValue, right = float.MaxValue, top = float.MinValue, bottom = float.MaxValue;
        foreach (ScreenSpec s in shown)
        {
            (int w, int h) = pictureSize(s);
            float wide = s.ToPanel(w, h, optics).AngularWidthDeg;
            float high = wide * Math.Max(h, 1) / Math.Max(w, 1);
            left = MathF.Max(left, s.YawDeg + wide / 2f);   // yaw + is to the left
            right = MathF.Min(right, s.YawDeg - wide / 2f);
            top = MathF.Max(top, s.PitchDeg + high / 2f);
            bottom = MathF.Min(bottom, s.PitchDeg - high / 2f);
        }
        float centreYaw = (left + right) / 2f, centrePitch = (top + bottom) / 2f;
        float fit = MathF.Min(1f, MathF.Min(
            (optics.HorizontalFovDeg - 2 * marginDeg) / MathF.Max(left - right, 1e-3f),
            (optics.VerticalFovDeg - 2 * marginDeg) / MathF.Max(top - bottom, 1e-3f)));
        return layout with
        {
            Screens = layout.Screens.Select(s => !s.Visible ? s : Layout.Clamp(s with
            {
                YawDeg = (s.YawDeg - centreYaw) * fit,
                PitchDeg = (s.PitchDeg - centrePitch) * fit,
                Scale = s.Scale * fit,
            })).ToList(),
        };
    }
}
