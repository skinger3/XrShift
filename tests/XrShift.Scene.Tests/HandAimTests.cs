using System.Numerics;
using XrShift.Scene;

namespace XrShift.Scene.Tests;

public class HandAimTests
{
    static readonly HandCamera Camera = new();

    // A hand seen by the camera: middle knuckle at (x, y), wrist below it, 'size' picture widths from one to the other,
    // thumb and index tips 'gap' hand sizes apart, middle fingertip 'middle' hand sizes from the thumb tip.
    static Vector3[] Hand(float x, float y, float size = 0.16f, float gap = 0.8f, float middle = 1.0f)
    {
        var p = new Vector3[21];
        for (int i = 0; i < 21; i++) p[i] = new Vector3(x, y - 0.3f * size, 0);
        p[0] = new(x, y + size, 0);                          // wrist
        p[9] = new(x, y, 0);                                 // middle knuckle
        p[2] = new(x - 0.35f * size, y + 0.55f * size, 0);   // thumb knuckle
        p[5] = new(x - 0.25f * size, y + 0.05f * size, 0);   // index knuckle
        p[17] = new(x + 0.25f * size, y + 0.12f * size, 0);  // pinky knuckle
        p[4] = new(x - 0.45f * size, y - 0.2f * size, 0);    // thumb tip
        p[8] = new(p[4].X + gap * size, p[4].Y - 0.1f * size, 0); // index tip
        p[12] = new(p[4].X + middle * size, p[4].Y - 0.4f * size, 0);
        return p;
    }

    [Fact]
    public void TheCameraMapsItsPictureToDirectionsFromTheEyes()
    {
        AssertClose(-Vector3.UnitZ, Camera.Direction(new Vector2(0.5f, 0.5f)));
        Vector3 right = Camera.Direction(new Vector2(1f, 0.5f));
        Assert.Equal(35f, MathF.Atan2(right.X, -right.Z) * 180 / MathF.PI, 1);
        Assert.True(Camera.Direction(new Vector2(0.5f, 0f)).Y > 0.3f); // the top of the picture is up
        Assert.True((Camera with { UpsideDown = true }).Direction(new Vector2(0.5f, 0f)).Y < -0.3f);
    }

    [Fact]
    public void TheRayRunsFromTheShoulderThroughTheHand()
    {
        var aim = new HandAim();
        HandRay ray = aim.Step(Hand(0.5f, 0.5f), "Left", 0, Camera); // "Left" from the camera is a right hand
        Assert.True(ray.Tracking && ray.RightHand);
        Assert.True(ray.Direction.X < -0.05f, "a right hand held straight ahead points a little inwards");
        Assert.True(ray.Direction.Y > 0.05f, "and a little up, as it starts below the eyes");
        Assert.InRange(ray.Origin.Length(), 0.2f, 0.8f);
    }

    [Fact]
    public void MovingTheHandRightTurnsTheRayRight()
    {
        float before = float.MinValue;
        for (int i = 0; i <= 4; i++)
        {
            var aim = new HandAim();
            float x = aim.Step(Hand(0.3f + i * 0.1f, 0.5f), "Left", 0, Camera).Direction.X;
            Assert.True(x > before);
            before = x;
        }
    }

    [Fact]
    public void APinchClicksWhereTheRayWasJustBeforeTheFingersClosed()
    {
        var aim = new HandAim();
        double t = 0;
        // The hand drifts right while the fingers close, as a real one does when pinching.
        float x = 0.4f;
        for (; t < 0.6; t += 1 / 15.0, x += 0.004f) aim.Step(Hand(x, 0.5f), "Left", t, Camera);
        Vector3 aimed = aim.Step(Hand(x, 0.5f), "Left", t, Camera).Direction;
        t += 1 / 15.0; x += 0.03f; // the tug of the pinch
        HandRay pinch = aim.Step(Hand(x, 0.5f, gap: 0.1f), "Left", t, Camera);
        Assert.True(pinch.PinchStarted && pinch.Pinching);
        Vector3 raw = new HandAim().Step(Hand(x, 0.5f), "Left", t, Camera).Direction;
        Assert.True(Vector3.Distance(pinch.Direction, aimed) < Vector3.Distance(raw, aimed) / 2, "the click stays near the aim, not the tugged hand");
        HandRay open = aim.Step(Hand(x, 0.5f, gap: 0.8f), "Left", t + 0.3, Camera);
        Assert.True(open.PinchEnded && !open.Pinching);
    }

    [Fact]
    public void FingersOnTheEdgeDoNotChatter()
    {
        var aim = new HandAim();
        int starts = 0;
        double t = 0;
        foreach (float gap in new[] { 0.8f, 0.25f, 0.35f, 0.28f, 0.4f, 0.3f, 0.45f, 0.29f })
            if (aim.Step(Hand(0.5f, 0.5f, gap: gap), "Left", t += 0.07, Camera).PinchStarted) starts++;
        Assert.Equal(1, starts);
    }

    [Fact]
    public void AHandThatLeavesTheViewLetsGo()
    {
        var aim = new HandAim();
        aim.Step(Hand(0.5f, 0.5f, gap: 0.1f), "Left", 0, Camera);
        HandRay gone = aim.Step(null, "", 0.1, Camera);
        Assert.True(gone.PinchEnded && !gone.Tracking);
    }

    static HandRay Ray(Vector3 direction, bool started = false, bool ended = false, bool pinching = false) =>
        new(true, Vector3.Zero, Vector3.Normalize(direction), pinching || started, started, ended, 1, false, true);

    [Fact]
    public void PinchesBecomeClicksDragsAndRightClicksLikeATouchscreen()
    {
        var clicks = new PinchClicks();
        Vector3 ahead = -Vector3.UnitZ, aside = new(0.2f, 0, -1);

        Assert.Equal(PinchEvent.None, clicks.Step(Ray(ahead, started: true), 0));
        Assert.Equal(PinchEvent.None, clicks.Step(Ray(ahead, pinching: true), 0.1));
        Assert.Equal(PinchEvent.Click, clicks.Step(Ray(ahead, ended: true), 0.2));

        clicks.Step(Ray(ahead, started: true), 1);
        Assert.Equal(PinchEvent.DragStart, clicks.Step(Ray(aside, pinching: true), 1.1));
        Assert.Equal(PinchEvent.None, clicks.Step(Ray(ahead, pinching: true), 1.2));
        Assert.Equal(PinchEvent.DragEnd, clicks.Step(Ray(ahead, ended: true), 1.3));

        clicks.Step(Ray(ahead, started: true), 2);
        Assert.Equal(PinchEvent.RightClick, clicks.Step(Ray(ahead, pinching: true), 2.9));
        Assert.Equal(PinchEvent.None, clicks.Step(Ray(ahead, ended: true), 3.0)); // no left click after a right click
    }

    static void AssertClose(Vector3 expected, Vector3 actual, float tolerance = 1e-3f) =>
        Assert.True(Vector3.Distance(expected, actual) < tolerance, $"expected {expected}, got {actual}");
}
