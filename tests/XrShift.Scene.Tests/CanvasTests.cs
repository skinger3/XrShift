using System.Numerics;
using XrShift.Scene;

namespace XrShift.Scene.Tests;

public class CanvasTests
{
    static readonly DisplayOptics Wide = DisplayOptics.HeldCanvas(3840, 1080, 88f);
    static readonly DisplayOptics Normal = DisplayOptics.HeldCanvas(1920, 1080, 50.7f);
    static (int, int) Hd(ScreenSpec _) => (1920, 1080);

    [Fact]
    public void DirectionsAndPixelsOnTheHeldPictureGoBothWays()
    {
        foreach ((float yaw, float pitch) in new[] { (0f, 0f), (20f, 10f), (-35f, -12f), (40f, 18f) })
        {
            Vector2 px = CanvasLayout.PixelOf(yaw, pitch, Wide);
            (float y, float p) = CanvasLayout.AnglesOf(px, Wide);
            Assert.Equal(yaw, y, 3);
            Assert.Equal(pitch, p, 3);
        }
        Assert.True(CanvasLayout.PixelOf(20, 0, Wide).X < 0); // yaw + is to the left
        Assert.True(CanvasLayout.PixelOf(0, 10, Wide).Y > 0);
    }

    [Fact]
    public void AScreenOnTheHeldPictureIsAFlatPixelExactRectangleWhereverItIs()
    {
        // Far to the side, where a screen floating in the room would look bent and stretched.
        var spec = new ScreenSpec { YawDeg = 30, PitchDeg = 12, Scale = 0.5f, CurveDeg = 40, TurnDeg = 20 };
        Panel panel = spec.ToPanel(1920, 1080, Wide);
        Assert.Equal(0f, panel.CurveDeg);
        Assert.True(Camera.TryProject(panel.WorldPoint(-0.5f, 0.5f), Quaternion.Identity, Wide, out Vector2 topLeft));
        Assert.True(Camera.TryProject(panel.WorldPoint(-0.5f, -0.5f), Quaternion.Identity, Wide, out Vector2 bottomLeft));
        Assert.True(Camera.TryProject(panel.WorldPoint(0.5f, 0.5f), Quaternion.Identity, Wide, out Vector2 topRight));
        Assert.True(Camera.TryProject(panel.WorldPoint(0.5f, -0.5f), Quaternion.Identity, Wide, out Vector2 bottomRight));
        Assert.Equal(topLeft.X, bottomLeft.X, 1);
        Assert.Equal(topRight.X, bottomRight.X, 1);
        Assert.Equal(topLeft.Y, topRight.Y, 1);
        Assert.Equal(960f, topRight.X - topLeft.X, 1); // half of 1920 pixels: exactly the PC's pixels
        Assert.Equal(540f, bottomLeft.Y - topLeft.Y, 1);
        // Where it lands matches its box.
        CanvasLayout.Box box = CanvasLayout.BoxOf(spec, 1920, 1080, Wide);
        Assert.Equal(Wide.Width / 2f + box.Left, topLeft.X, 1);
    }

    [Fact]
    public void LookingAtAScreenOnTheHeldPictureHitsIt()
    {
        var spec = new ScreenSpec { YawDeg = 25, PitchDeg = -8, Scale = 0.4f };
        Panel panel = spec.ToPanel(1920, 1080, Wide);
        Vector3 gaze = Vector3.Transform(-Vector3.UnitZ, Quaternion.CreateFromYawPitchRoll(25 * MathF.PI / 180, -8 * MathF.PI / 180, 0));
        Assert.True(panel.TryHit(gaze, out float s, out float t));
        Assert.Equal(0f, s, 2);
        Assert.Equal(0f, t, 2);
    }

    [Fact]
    public void SideBySideOnUltraWideGivesTwoFullSizeScreensThatDoNotOverlap()
    {
        Layout layout = new Layout()
            .Add(new ScreenSpec { Id = "a", YawDeg = 60, Scale = 0.3f })
            .Add(new ScreenSpec { Id = "b", YawDeg = -70, PitchDeg = 30 });
        Layout two = CanvasLayout.Arrange(layout, CanvasPreset.Two, Hd, Wide, mainId: "b");
        CanvasLayout.Box a = CanvasLayout.BoxOf(two.Find("a")!, 1920, 1080, Wide), b = CanvasLayout.BoxOf(two.Find("b")!, 1920, 1080, Wide);
        Assert.True(a.W > 1850 && b.W > 1850); // nearly the glasses' full 1920 each
        Assert.True(b.Left >= a.Right || a.Left >= b.Right);
        CanvasLayout.Box all = CanvasLayout.Whole(Wide);
        Assert.All(new[] { a, b }, box => Assert.True(box.Left >= all.Left - 0.5f && box.Right <= all.Right + 0.5f && box.Top <= all.Top + 0.5f));
        Assert.True(b.X < a.X); // the main screen takes the first place, on the left
    }

    [Fact]
    public void APresetBringsHiddenScreensBackAndHidesTheOnesLeftOver()
    {
        Layout layout = new Layout()
            .Add(new ScreenSpec { Id = "a" })
            .Add(new ScreenSpec { Id = "b", Visible = false })
            .Add(new ScreenSpec { Id = "c", YawDeg = -30 });
        Layout two = CanvasLayout.Arrange(layout, CanvasPreset.Two, Hd, Normal, mainId: "a");
        Assert.True(two.Find("a")!.Visible && two.Find("c")!.Visible);
        Assert.False(two.Find("b")!.Visible);
        Layout one = CanvasLayout.Arrange(layout, CanvasPreset.One, Hd, Normal, mainId: "a");
        Assert.True(one.Find("a")!.Visible);
        Assert.False(one.Find("c")!.Visible);
        Assert.True(CanvasLayout.BoxOf(one.Find("a")!, 1920, 1080, Normal).W > 1880);
    }

    [Fact]
    public void AScreenOffThePictureIsPulledBackOnAndOneAlreadyOnIsLeftAlone()
    {
        var off = new ScreenSpec { Id = "off", YawDeg = 70, Scale = 0.85f };
        var on = new ScreenSpec { Id = "on", Scale = 0.5f };
        Layout layout = new Layout().Add(off).Add(on);
        Layout kept = CanvasLayout.KeepOn(layout, Hd, Normal);
        CanvasLayout.Box box = CanvasLayout.BoxOf(kept.Find("off")!, 1920, 1080, Normal), all = CanvasLayout.Whole(Normal);
        Assert.True(box.Left >= all.Left - 0.5f && box.Right <= all.Right + 0.5f);
        Assert.Same(on, kept.Find("on"));
        Assert.Same(kept, CanvasLayout.KeepOn(kept, Hd, Normal));
    }

    [Fact]
    public void ChangingTheGlassesSizeKeepsEveryScreenWhereItIsOnThePicture()
    {
        var spec = new ScreenSpec { Id = "a", YawDeg = 15, PitchDeg = 5 };
        DisplayOptics bigger = DisplayOptics.HeldCanvas(1920, 1080, 60f);
        Layout moved = CanvasLayout.Rescaled(new Layout().Add(spec), Normal, bigger);
        Vector2 before = CanvasLayout.PixelOf(15, 5, Normal), after = CanvasLayout.PixelOf(moved.Find("a")!.YawDeg, moved.Find("a")!.PitchDeg, bigger);
        Assert.Equal(before.X, after.X, 2);
        Assert.Equal(before.Y, after.Y, 2);
    }

    [Fact]
    public void ADraggedScreenSnapsToTheMiddleAndBesideOthers()
    {
        var other = new CanvasLayout.Box(-480, 0, 900, 506);
        Vector2 middle = CanvasLayout.Snap(new CanvasLayout.Box(6, 4, 400, 225), [], Normal, 12, out bool snapped);
        Assert.True(snapped);
        Assert.Equal(0f, middle.X, 2);
        Assert.Equal(0f, middle.Y, 2);
        Vector2 beside = CanvasLayout.Snap(new CanvasLayout.Box(other.Right + CanvasLayout.Gap + 200 + 5, 100, 400, 225), [other], Normal, 12, out _);
        Assert.Equal(other.Right + CanvasLayout.Gap + 200, beside.X, 2);
    }

    [Fact]
    public void NextLayoutOnlyOffersWhatTheScreensCanFill()
    {
        Assert.Equal(CanvasPreset.One, CanvasLayout.Next(CanvasPreset.One, 1));
        Assert.Equal(CanvasPreset.Two, CanvasLayout.Next(CanvasPreset.One, 2));
        Assert.Equal(CanvasPreset.One, CanvasLayout.Next(CanvasPreset.Two, 2));
        Assert.Equal(CanvasPreset.Grid, CanvasLayout.Next(CanvasPreset.MainAndSide, 4));
    }

    [Fact]
    public void AntiShakeIgnoresTinyMovementsAndFollowsARealTurn()
    {
        var steady = new Steadier { Degrees = 0.4f };
        Quaternion rest = Quaternion.Identity;
        steady.Step(rest, 1 / 120f);
        // A head at rest trembles by a few hundredths of a degree: the view hardly moves.
        var random = new Random(4);
        float worst = 0;
        for (int i = 0; i < 240; i++)
        {
            float jitter = (float)(random.NextDouble() - 0.5) * 0.1f * MathF.PI / 180f;
            Quaternion shown = steady.Step(Quaternion.CreateFromYawPitchRoll(jitter, jitter * 0.5f, 0), 1 / 120f);
            worst = MathF.Max(worst, 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(shown, rest)))) * 180f / MathF.PI);
        }
        Assert.True(worst < 0.02f, $"moved {worst:F3} degrees");
        // A real turn: 30 degrees in a quarter second is followed to within a fraction of a degree.
        Quaternion turned = rest;
        for (int i = 1; i <= 30; i++)
            turned = steady.Step(Quaternion.CreateFromYawPitchRoll(i * MathF.PI / 180f, 0, 0), 1 / 120f);
        float behind = 30f - 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(turned, rest)))) * 180f / MathF.PI;
        Assert.True(behind < 1f, $"behind by {behind:F2} degrees");
        // Off: the raw pose straight through.
        var off = new Steadier();
        Quaternion raw = Quaternion.CreateFromYawPitchRoll(0.001f, 0, 0);
        Assert.Equal(raw, off.Step(raw, 1 / 120f));
    }
}
