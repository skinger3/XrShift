using System.Numerics;
using XrShift.Scene;

namespace XrShift.Scene.Tests;

/// <summary>Look-to-click, the button bars and the hand signs.</summary>
public class HeadOnlyTests
{
    // ---- look to click --------------------------------------------------------------------------

    static LookEvent Run(LookClick look, ref double t, double seconds, Func<double, (float Yaw, float Pitch)> gaze, bool onTarget = true)
    {
        LookEvent seen = LookEvent.None;
        for (double end = t + seconds; t < end; t += 0.03)
        {
            (float y, float p) = gaze(t);
            LookEvent e = look.Step(y, p, onTarget, t);
            if (e != LookEvent.None) seen = e;
        }
        return seen;
    }

    [Fact]
    public void AStillGazeClicksOnceAndNotAgainUntilItMovesOn()
    {
        var look = new LookClick();
        double t = 0;
        Assert.Equal(LookEvent.None, Run(look, ref t, 0.7, _ => (10, 0)));
        Assert.Equal(LookPhase.Arming, look.Phase);
        Assert.Equal(LookEvent.Click, Run(look, ref t, 0.8, _ => (10, 0)));
        // Reading on: no second click while the gaze stays.
        Assert.Equal(LookEvent.None, Run(look, ref t, 3, _ => (10.3f, 0)));
        // Look elsewhere, rest again: a new click.
        Assert.Equal(LookEvent.Click, Run(look, ref t, 2, _ => (20, 5)));
    }

    [Fact]
    public void MovingWhileDecidingDragsAndHoldingStillDrops()
    {
        var look = new LookClick();
        double t = 0;
        Run(look, ref t, 0.85, _ => (0, 0));
        Assert.Equal(LookPhase.Deciding, look.Phase);
        double from = t;
        Assert.Equal(LookEvent.DragStart, Run(look, ref t, 0.2, s => ((float)(s - from) * 20, 0)));
        Assert.Equal(LookPhase.Dragging, look.Phase);
        Assert.Equal(LookEvent.None, Run(look, ref t, 1, s => ((float)(s - from) * 20, 0)));
        Assert.Equal(LookEvent.DragEnd, Run(look, ref t, 1.5, _ => (30, 0)));
        Assert.Equal(LookPhase.Idle, look.Phase);
    }

    [Fact]
    public void NothingHappensOffTargetOrWhileTheHeadWanders()
    {
        var look = new LookClick();
        double t = 0;
        Assert.Equal(LookEvent.None, Run(look, ref t, 3, _ => (0, 0), onTarget: false));
        Assert.Equal(LookEvent.None, Run(look, ref t, 3, s => ((float)s * 5, 0)));
    }

    // ---- button bars ----------------------------------------------------------------------------

    [Fact]
    public void TheControlsBarSitsJustUnderItsScreenAndFindsItsButtons()
    {
        var spec = new ScreenSpec { YawDeg = 20, PitchDeg = 0, Distance = 2 };
        Panel panel = spec.ToPanel(1920, 1080, DisplayOptics.OnePro);
        ButtonBar bar = ButtonBar.Under(spec, panel);
        float bottom = -MathF.Atan2(panel.Height / 2, panel.Distance) * 180 / MathF.PI;
        Assert.InRange(bar.PitchDeg + bar.HeightDeg / 2, bottom - 2f, bottom);
        Assert.Equal(20, bar.YawDeg);
        Assert.Equal(13, bar.Buttons.Count);

        foreach (BarButton b in bar.Buttons)
        {
            // The direction to the middle of each button finds that button.
            float halfW = MathF.Tan(bar.WidthDeg / 2 * MathF.PI / 180), halfH = MathF.Tan(bar.HeightDeg / 2 * MathF.PI / 180);
            float x = ((b.X + b.Width / 2) / bar.PictureWidth * 2 - 1) * halfW, y = (1 - (b.Y + b.Height / 2) / bar.PictureHeight * 2) * halfH;
            Vector3 dir = Vector3.Transform(Vector3.Normalize(new Vector3(x, y, -1)), bar.Rotation);
            Assert.Equal(b.Index, bar.ButtonAt(dir)?.Index);
            Assert.True(bar.Covers(dir));
        }
        Assert.False(bar.Covers(-Vector3.UnitZ)); // straight ahead is the screen's own middle, not the bar
        Assert.True(bar.Covers(Vector3.Transform(-Vector3.UnitZ, Quaternion.CreateFromYawPitchRoll(20 * MathF.PI / 180, (bar.PitchDeg + bar.HeightDeg / 2 + 1) * MathF.PI / 180, 0)), 1.5f));
    }

    [Fact]
    public void ACardWithATitleKeepsItsButtonsBelowTheTitle()
    {
        var card = new ButtonBar([["Resume", "Home"]], 24, 4, 0, 0, "Welcome back");
        Assert.Equal(2, card.Buttons.Count);
        Assert.All(card.Buttons, b => Assert.True(b.Y >= 64));
        Assert.True(card.Buttons[0].X + card.Buttons[0].Width < card.Buttons[1].X);
    }

    // ---- hand signs -----------------------------------------------------------------------------

    enum Pose { Open, Fist, ThumbUp, Point }

    /// <summary>A hand with its wrist at (x, y + 0.11): fingers up, curled, or the index alone up; the thumb out to the side or up.</summary>
    static List<Vector3> Hand(Pose pose, float x = 0.5f, float y = 0.59f)
    {
        var p = new Vector3[21];
        p[0] = new(x, y + 0.11f, 0);
        p[5] = new(x - 0.04f, y + 0.01f, 0); p[9] = new(x, y, 0); p[13] = new(x + 0.03f, y + 0.01f, 0); p[17] = new(x + 0.06f, y + 0.03f, 0);
        foreach ((int knuckle, int joint, int tip) in new[] { (5, 6, 8), (9, 10, 12), (13, 14, 16), (17, 18, 20) })
        {
            bool up = pose == Pose.Open || (pose == Pose.Point && tip == 8);
            Vector3 k = p[knuckle];
            p[joint] = k + new Vector3(0, -0.04f, 0);
            p[joint + 1] = k + new Vector3(0, up ? -0.07f : -0.03f, 0);
            p[tip] = up ? k + new Vector3(0, -0.10f, 0) : k + new Vector3(0, 0.04f, 0);
        }
        p[1] = new(x - 0.05f, y + 0.09f, 0); p[2] = new(x - 0.08f, y + 0.06f, 0);
        if (pose == Pose.ThumbUp) { p[3] = new(x - 0.07f, y - 0.03f, 0); p[4] = new(x - 0.07f, y - 0.09f, 0); }
        else { p[3] = new(x - 0.10f, y + 0.03f, 0); p[4] = new(x - 0.13f, y + 0.01f, 0); }
        return p.ToList();
    }

    [Fact]
    public void TheNewShapesAreRecognised()
    {
        Assert.Equal(HandShape.Open, HandShapes.Of(Hand(Pose.Open)));
        Assert.Equal(HandShape.Fist, HandShapes.Of(Hand(Pose.Fist)));
        Assert.Equal(HandShape.ThumbUp, HandShapes.Of(Hand(Pose.ThumbUp)));
        Assert.Equal(HandShape.Point, HandShapes.Of(Hand(Pose.Point)));
        // Upside down, a thumb "up" in the picture points down in the room: a fist.
        Assert.Equal(HandShape.Fist, HandShapes.Of(Hand(Pose.ThumbUp), upsideDown: true));
    }

    static HandSign Hold(HandSigns signs, ref double t, double seconds, params List<Vector3>[] hands)
    {
        HandSign seen = HandSign.None;
        for (double end = t + seconds; t < end; t += 1 / 15.0)
        {
            HandSign s = signs.Step(hands, t);
            if (s != HandSign.None) seen = s;
        }
        return seen;
    }

    [Fact]
    public void SignsCountOnceAfterBeingHeld()
    {
        var signs = new HandSigns();
        double t = 0;
        Assert.Equal(HandSign.None, Hold(signs, ref t, 0.6, Hand(Pose.Open)));
        Assert.Equal(HandSign.Palm, Hold(signs, ref t, 0.8, Hand(Pose.Open)));
        Assert.Equal(HandSign.None, Hold(signs, ref t, 3, Hand(Pose.Open))); // still the same palm: once only
        Hold(signs, ref t, 0.3);
        Assert.Equal(HandSign.Fist, Hold(signs, ref t, 1.3, Hand(Pose.Fist)));
        Hold(signs, ref t, 0.3);
        Assert.Equal(HandSign.ThumbUp, Hold(signs, ref t, 1, Hand(Pose.ThumbUp)));
        Hold(signs, ref t, 1.2);
        Assert.Equal(HandSign.TwoPalms, Hold(signs, ref t, 1, Hand(Pose.Open, 0.3f), Hand(Pose.Open, 0.7f)));
    }

    [Fact]
    public void AMovingPalmIsNotASign()
    {
        var signs = new HandSigns();
        double t = 0;
        HandSign seen = HandSign.None;
        for (int i = 0; i < 45; i++, t += 1 / 15.0)
        {
            HandSign s = signs.Step([Hand(Pose.Open, 0.2f + i * 0.012f)], t);
            if (s != HandSign.None) seen = s;
        }
        Assert.Equal(HandSign.None, seen);
    }

    [Fact]
    public void PointingAndMovingUpScrolls()
    {
        var signs = new HandSigns();
        double t = 0;
        int total = 0;
        for (int i = 0; i < 30; i++, t += 1 / 15.0)
        {
            float y = i < 6 ? 0.6f : 0.6f - (i - 6) * 0.01f; // point still for a moment, then move up
            signs.Step([Hand(Pose.Point, 0.5f, y)], t);
            total += signs.ScrollNotches;
        }
        Assert.InRange(total, 5, 7);
    }
}
