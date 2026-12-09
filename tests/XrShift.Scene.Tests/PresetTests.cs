using XrShift.Scene;

namespace XrShift.Scene.Tests;

public class PresetTests
{
    static readonly DisplayOptics Optics = DisplayOptics.OnePro;
    static (int, int) Hd(ScreenSpec _) => (1920, 1080);

    static Layout Three() => new Layout()
        .Add(new ScreenSpec { Id = "a", YawDeg = 40, PitchDeg = 10, Scale = 0.6f })
        .Add(new ScreenSpec { Id = "b", YawDeg = 0, PitchDeg = -5, Scale = 0.6f })
        .Add(new ScreenSpec { Id = "c", YawDeg = -40, Scale = 0.6f, Visible = true })
        .Add(new ScreenSpec { Id = "hidden", YawDeg = 123, Visible = false });

    static float Half(ScreenSpec s) => s.ToPanel(1920, 1080, Optics).AngularWidthDeg / 2;

    [Fact]
    public void ARowKeepsTheOrderLevelsTheScreensAndLeavesNoOverlap()
    {
        Layout row = Presets.Arrange(Three(), Arrangement.Row, Hd, Optics);
        ScreenSpec a = row.Find("a")!, b = row.Find("b")!, c = row.Find("c")!;
        Assert.True(a.YawDeg > b.YawDeg && b.YawDeg > c.YawDeg); // still left to right
        Assert.All(new[] { a, b, c }, s => Assert.Equal(0f, s.PitchDeg));
        Assert.True(a.YawDeg - Half(a) - (b.YawDeg + Half(b)) > 1f);
        Assert.Equal(0f, a.YawDeg + c.YawDeg, 2); // centred
        Assert.Equal(123f, row.Find("hidden")!.YawDeg); // hidden screens stay put
    }

    [Fact]
    public void ACurveWrapsEachScreenByItsOwnWidth()
    {
        Layout curve = Presets.Arrange(Three(), Arrangement.Curve, Hd, Optics);
        ScreenSpec b = curve.Find("b")!;
        Assert.Equal(2 * Half(new ScreenSpec { Scale = 0.6f }), b.CurveDeg, 1);
    }

    [Fact]
    public void FocusPutsTheChosenScreenAheadAtFullSizeAndTheOthersSmallerBeside()
    {
        Layout focus = Presets.Arrange(Three(), Arrangement.Focus, Hd, Optics, mainId: "c");
        ScreenSpec c = focus.Find("c")!;
        Assert.Equal((0f, 0f), (c.YawDeg, c.PitchDeg));
        Assert.Equal(ScreenSpec.ScaleToFit(1080, Optics), c.Scale);
        foreach (string id in new[] { "a", "b" })
        {
            ScreenSpec s = focus.Find(id)!;
            Assert.True(s.Scale < c.Scale);
            Assert.True(MathF.Abs(s.YawDeg) - Half(s) > Half(c)); // beside, not over it
        }
        Assert.True(focus.Find("a")!.YawDeg * focus.Find("b")!.YawDeg < 0); // one each side
    }

    [Fact]
    public void TwoRowsPutsTheTopRowClearAboveTheBottomOne()
    {
        Layout rows = Presets.Arrange(Three(), Arrangement.TwoRows, Hd, Optics);
        var pitches = rows.Screens.Where(s => s.Visible).Select(s => s.PitchDeg).Distinct().OrderBy(p => p).ToList();
        Assert.Equal(2, pitches.Count);
        Assert.Equal(0f, pitches[0]);
        float height = 2 * Half(new ScreenSpec { Scale = 0.6f }) * 1080 / 1920;
        Assert.True(pitches[1] > height);
    }

    [Fact]
    public void ZoomScalesSizesAndSpreadTogether()
    {
        Layout zoomed = Three().Zoomed(0.5f);
        ScreenSpec a = zoomed.Find("a")!;
        Assert.Equal((20f, 5f, 0.3f), (a.YawDeg, a.PitchDeg, a.Scale));
        Layout same = Three();
        Assert.Same(same, same.Zoomed(1f));
    }

    [Fact]
    public void FitInViewPutsEveryScreenInsideOneViewOfTheGlasses()
    {
        Layout fitted = Presets.FitInView(Presets.Arrange(Three(), Arrangement.Row, Hd, Optics), Hd, Optics);
        foreach (ScreenSpec s in fitted.Screens.Where(s => s.Visible))
        {
            Assert.True(MathF.Abs(s.YawDeg) + Half(s) <= Optics.HorizontalFovDeg / 2 + 0.01f, $"yaw {s.YawDeg} half {Half(s)} scale {s.Scale} fov {Optics.HorizontalFovDeg}");
            Assert.True(MathF.Abs(s.PitchDeg) + Half(s) * 1080f / 1920f <= Optics.VerticalFovDeg / 2 + 0.01f, $"pitch {s.PitchDeg} half {Half(s)} vfov {Optics.VerticalFovDeg}");
        }
        // Order kept: left to right is still decreasing yaw.
        List<float> yaws = fitted.Screens.Where(s => s.Visible).Select(s => s.YawDeg).ToList();
        Assert.Equal(yaws.OrderByDescending(y => y), yaws);
    }

    [Fact]
    public void CinemaShowsOneBigCurvedScreenAheadAndHidesTheRest()
    {
        Layout cinema = Presets.Arrange(Three(), Arrangement.Cinema, Hd, Optics, mainId: "b");
        ScreenSpec main = cinema.Find("b")!;
        Assert.True(main.Visible && main.YawDeg == 0 && main.CurveDeg > 0);
        Assert.False(cinema.Find("a")!.Visible);
        Assert.False(cinema.Find("c")!.Visible);
    }

    [Fact]
    public void ARoomPutsOneScreenAheadOneEachSideAndHidesTheRest()
    {
        Layout four = Three().Add(new ScreenSpec { Id = "far", YawDeg = -150, Scale = 0.6f });
        Layout room = Presets.Arrange(four, Arrangement.Room, Hd, Optics, mainId: "b");
        ScreenSpec main = room.Find("b")!, left = room.Find("a")!, right = room.Find("c")!;
        Assert.True(main.Visible && main.YawDeg == 0 && main.PitchDeg == 0);
        Assert.Equal(60f, left.YawDeg);   // a was on the left, stays on the left
        Assert.Equal(-60f, right.YawDeg);
        Assert.True(left.Visible && right.Visible && left.Scale > 0.6f && left.Scale == main.Scale);
        Assert.False(room.Find("far")!.Visible);
        Assert.False(room.Find("hidden")!.Visible);
    }

    [Fact]
    public void ATvSizeInInchesComesOutAsAsked()
    {
        var tv = new ScreenSpec { Distance = 2.5f }.WithDiagonalInches(55, 1920, 1080, Optics);
        Assert.InRange(tv.DiagonalInches(1920, 1080, Optics), 54.9f, 55.1f);
        // Moving it further keeps its real size.
        ScreenSpec further = tv.AtDistanceKeepingSize(4f);
        Assert.InRange(further.DiagonalInches(1920, 1080, Optics), 54.9f, 55.1f);
        Assert.True(further.Scale < tv.Scale);
    }

    [Fact]
    public void ATurnedScreenIsStillHitWhereItIsDrawn()
    {
        var panel = new Panel { Distance = 2, Width = 1.6f, Height = 0.9f, TurnDeg = 40 };
        foreach ((float s, float t) in new[] { (0f, 0f), (0.3f, 0.2f), (-0.4f, -0.3f) })
        {
            System.Numerics.Vector3 point = panel.LocalPoint(s, t);
            Assert.True(panel.TryHit(System.Numerics.Vector3.Normalize(point), out float hs, out float ht));
            Assert.InRange(hs, s - 1e-3f, s + 1e-3f);
            Assert.InRange(ht, t - 1e-3f, t + 1e-3f);
        }
        // Turned +40: the right edge is further away than the left.
        Assert.True(panel.LocalPoint(0.5f, 0).Z < panel.LocalPoint(-0.5f, 0).Z);
    }

    [Fact]
    public void SwitchingModesKeepsTheSameScreensEachWhereThatModeHadIt()
    {
        string laptop = ScreenSpec.DisplaySource(@"\?\DISPLAY#LAP#1"), extra = ScreenSpec.DisplaySource(@"\?\DISPLAY#PSCCDD0#1"), more = ScreenSpec.DisplaySource(@"\?\DISPLAY#PSCCDD0#2");
        string teams = ScreenSpec.WindowSource("Teams", "Chat"), notes = ScreenSpec.WindowSource("Notepad", "x");
        var follow = new Layout { Screens = [new ScreenSpec { Source = laptop, YawDeg = 0 }, new ScreenSpec { Source = extra, YawDeg = 50 }, new ScreenSpec { Source = teams, YawDeg = -50 }] };
        var stationary = new Layout { Screens = [new ScreenSpec { Source = laptop, YawDeg = 10, Scale = 0.9f }, new ScreenSpec { Source = more, YawDeg = 90 }, new ScreenSpec { Source = notes, YawDeg = -90 }] };
        Layout next = Presets.ForMode(follow, stationary);
        // The same monitors as the mode left (no monitor made or removed); its own window kept.
        Assert.Equal([laptop, extra, teams, notes], next.Screens.Select(s => s.Source));
        Assert.Equal(10, next.Screens[0].YawDeg);  // this mode's own place
        Assert.Equal(50, next.Screens[1].YawDeg);  // never placed here: from the other mode
        // The first time: the other mode's screens as they are.
        Assert.Same(follow, Presets.ForMode(follow, null));
    }

    [Fact]
    public void ASqueezedLayoutTakesItsPlacesFromTheOtherMode()
    {
        string a = ScreenSpec.DisplaySource("A"), b = ScreenSpec.DisplaySource("B");
        var follow = new Layout { Screens = [new ScreenSpec { Source = a, YawDeg = 0, Scale = 0.94f }, new ScreenSpec { Source = b, YawDeg = 50, Scale = 0.94f }] };
        var squeezed = new Layout { Screens = [new ScreenSpec { Source = a, YawDeg = -2, Scale = 0.2f, Distance = 3.9f }, new ScreenSpec { Source = b, YawDeg = 3, Scale = 0.2f, Distance = 4.2f, Visible = false }, new ScreenSpec { Source = b + "x", Scale = 0.2f }] };
        Assert.True(Presets.IsSqueezed(squeezed));
        Layout next = Presets.ForMode(follow, squeezed);
        Assert.All(next.Screens, s => Assert.Equal(0.94f, s.Scale));
        Assert.Equal(50, next.Screens[1].YawDeg);
        Assert.False(next.Screens[1].Visible); // hidden stays hidden
        Assert.False(Presets.IsSqueezed(next));
    }

    [Fact]
    public void StationaryRoomWithNothingAheadTurnsTheMainScreenToTheFront()
    {
        // The user's saved room (2026-12-08): the laptop 59 degrees left, a monitor 58 right, a strong curve.
        var room = new Layout { Screens = [
            new ScreenSpec { Id = "laptop", YawDeg = 58.8f, PitchDeg = -3, CurveDeg = 50.9f, TurnDeg = 10 },
            new ScreenSpec { Id = "extra", YawDeg = -58.3f, PitchDeg = 5 } ] };
        Layout front = Presets.FacingYou(room, "laptop");
        Assert.Equal(0, front.Find("laptop")!.YawDeg);
        Assert.Equal(0, front.Find("laptop")!.TurnDeg);
        Assert.True(front.Find("laptop")!.CurveDeg <= 20);
        Assert.Equal(-117.1f, front.Find("extra")!.YawDeg, 1); // keeps its place beside it
        // Already a screen ahead: nothing changes.
        Assert.Same(front, Presets.FacingYou(front, "laptop"));
    }

    [Fact]
    public void AScreenSavedTwiceIsReadOnce()
    {
        var twice = new Layout { Screens = [new ScreenSpec { Id = "a", YawDeg = 1 }, new ScreenSpec { Id = "a", YawDeg = 2 }] };
        Assert.Single(twice.Sanitized().Screens);
    }
}
