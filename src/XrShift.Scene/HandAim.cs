using System.Numerics;

namespace XrShift.Scene;

/// <summary>
/// How the glasses' camera sees: turns a spot in its picture into a direction from the eyes. Head axes: X right,
/// Y up, -Z straight ahead. The camera sits between the eyes looking ahead, so a direction from it is (near
/// enough) a direction from the eyes.
/// </summary>
/// <param name="HorizontalFovDeg">How wide the camera sees, in degrees.</param>
/// <param name="Aspect">Picture width over height.</param>
/// <param name="UpsideDown">The picture arrives turned half round.</param>
/// <param name="YawOffsetDeg">The camera looks this far left of straight ahead (+ = left).</param>
/// <param name="PitchOffsetDeg">...and this far up.</param>
public sealed record HandCamera(float HorizontalFovDeg = 70f, float Aspect = 504f / 378f, bool UpsideDown = false,
    float YawOffsetDeg = 0f, float PitchOffsetDeg = 0f)
{
    const float DegToRad = MathF.PI / 180f;

    /// <param name="picture">x right, y down, 0..1 across the picture.</param>
    public Vector3 Direction(Vector2 picture)
    {
        if (UpsideDown) picture = new Vector2(1 - picture.X, 1 - picture.Y);
        float tanH = MathF.Tan(HorizontalFovDeg * DegToRad / 2f), tanV = tanH / Aspect;
        var d = Vector3.Normalize(new Vector3((picture.X * 2 - 1) * tanH, -(picture.Y * 2 - 1) * tanV, -1));
        if (YawOffsetDeg != 0 || PitchOffsetDeg != 0)
            d = Vector3.Transform(d, Quaternion.CreateFromYawPitchRoll(YawOffsetDeg * DegToRad, PitchOffsetDeg * DegToRad, 0));
        return d;
    }

    /// <summary>The angle across the picture's width, radians, for a distance measured in picture widths.</summary>
    public float Angle(float pictureWidths) => pictureWidths * HorizontalFovDeg * DegToRad;
}

/// <summary>Where a hand points, as worked out from one camera picture.</summary>
/// <param name="Tracking">A hand is in view.</param>
/// <param name="Origin">Where the ray starts: the hand, in head axes (metres).</param>
/// <param name="Direction">Which way it points, in head axes (unit length).</param>
/// <param name="Closeness">0 = thumb and index well apart, 1 = touching: for the cursor ring that closes with the fingers.</param>
public readonly record struct HandRay(bool Tracking, Vector3 Origin, Vector3 Direction, bool Pinching, bool PinchStarted, bool PinchEnded,
    float Closeness, bool MiddlePinching, bool RightHand);

/// <summary>
/// Aim and pinch, the way XR headsets and glasses do it. A ray runs from your shoulder through your hand, so you
/// point at a screen with your hand rather than move a pointer like on a touchpad, and the cursor at its end stays
/// visible beside your hand instead of behind it. Touching thumb and index finger together is a pinch.
/// Steadied the way headsets do it: smoothing that is heavy while the hand is nearly still and light while it moves,
/// and the ray held where it was a moment before a pinch starts, because closing the fingers tugs the hand (without
/// this, clicks land a little off what you aimed at).
/// </summary>
public sealed class HandAim
{
    /// <summary>Thumb tip to index tip, as a share of the hand's size, below which the hand counts as pinching.</summary>
    public float PinchAt { get; init; } = 0.30f;
    /// <summary>...and above which it counts as open again.</summary>
    public float ReleaseAt { get; init; } = 0.48f;
    /// <summary>How long the ray is held still as a pinch starts or ends, seconds.</summary>
    public float FreezeSeconds { get; init; } = 0.12f;
    /// <summary>How far back to look for where the ray was before the fingers started to close, seconds.</summary>
    public float LookBackSeconds { get; init; } = 0.10f;
    /// <summary>Wrist to the middle finger's knuckle on an adult hand, metres: tells how far away the hand is.</summary>
    public float HandLength { get; init; } = 0.095f;
    /// <summary>
    /// The camera's hand labels are made for a mirrored (selfie) picture; the glasses' camera is not mirrored, so a
    /// right hand comes labelled "Left".
    /// </summary>
    public bool MirroredLabels { get; init; } = true;
    /// <summary>Smoothing at rest, Hz: lower is steadier.</summary>
    public float MinCutoffHz { get; init; } = 1.2f;
    /// <summary>How quickly the smoothing lets go as the hand moves, per radian a second.</summary>
    public float SpeedGain { get; init; } = 0.8f;
    /// <summary>
    /// How much the ray turns for a turn of the arm: 1 points exactly along shoulder-to-hand; more lets a small
    /// movement of the hand sweep a whole screen (a 65-inch screen 2 m away took a 35 cm sweep at 1).
    /// </summary>
    public float Gain { get; set; } = 1.6f;
    /// <summary>Where a relaxed raised hand points, degrees below straight ahead: the ray turns about this.</summary>
    public float RestPitchDeg { get; init; } = 15f;
    /// <summary>...and how far inwards, degrees: a hand pointing ahead sits in front of the chest, inside its shoulder.</summary>
    public float RestInwardDeg { get; init; } = 12f;
    /// <summary>How quickly the shown ray catches up between camera pictures, seconds (the camera gives only 15 a second).</summary>
    public float GlideSeconds { get; init; } = 0.035f;
    /// <summary>How far ahead the shown ray is carried on the hand's own speed, at most, seconds.</summary>
    public float LeadSeconds { get; init; } = 0.07f;

    Vector3? _smoothed;
    double _lastTime;
    readonly Queue<(double Time, Vector3 Direction)> _history = new();
    Vector3 _pinchOffset;
    double _frozenUntil = -1;
    Vector3 _frozen;
    bool _middle;
    // Between camera pictures: the latest ray, its speed, and the ray shown, which glides after it at display rate.
    Vector3 _target, _velocity, _shown;
    double _targetTime, _shownTime;
    bool _hasTarget;
    HandRay _last;
    public bool Pinching { get; private set; }

    /// <summary>Where the shoulder of a hand is from the eyes, head axes (metres).</summary>
    public static Vector3 Shoulder(bool rightHand) => new(rightHand ? 0.17f : -0.17f, -0.24f, 0.06f);

    /// <param name="points">The 21 hand points from the hand tracker (x, y 0..1 across the picture), or null.</param>
    /// <param name="side">The tracker's label for the hand ("Left", "Right" or empty).</param>
    public HandRay Step(IReadOnlyList<Vector3>? points, string side, double time, HandCamera camera)
    {
        if (points is null || points.Count < 21)
        {
            bool was = Pinching;
            Reset();
            return new HandRay(false, Vector3.Zero, -Vector3.UnitZ, false, false, was, 0, false, true);
        }

        // x runs over the picture's width, y over its height (504 x 378): put both in widths, so distances mean the
        // same whichever way the hand is turned. z is the tracker's depth, in the same units as x.
        float aspect = 1f / camera.Aspect;
        Vector2 Flat(Vector3 p) => new(p.X, p.Y * aspect);
        Vector3 Solid(Vector3 p) => new(p.X, p.Y * aspect, p.Z);
        float size = Vector2.Distance(Flat(points[0]), Flat(points[9]));
        if (size < 0.015f) return new HandRay(false, Vector3.Zero, -Vector3.UnitZ, Pinching, false, false, 0, false, true);

        // Which hand: the tracker's label, or failing that the side of the picture it is on.
        bool right = side switch
        {
            "Left" => MirroredLabels,
            "Right" => !MirroredLabels,
            _ => points[0].X > 0.5f,
        };

        // How far away the hand is, from how big it looks.
        float distance = Math.Clamp(HandLength / MathF.Tan(MathF.Max(camera.Angle(size), 1e-3f)), 0.15f, 0.9f);
        // Aim from between the knuckles of the thumb and index finger: they barely move when the fingers pinch.
        Vector2 aimPoint = new((points[2].X + points[5].X) / 2f, (points[2].Y + points[5].Y) / 2f);
        Vector3 hand = camera.Direction(aimPoint) * distance;
        Vector3 raw = Amplify(Vector3.Normalize(hand - Shoulder(right)), right);

        // Steady: one euro filter on the direction.
        double dt = _smoothed is null ? 0 : Math.Clamp(time - _lastTime, 1e-3, 0.5);
        _lastTime = time;
        Vector3 smooth;
        if (_smoothed is not { } before) smooth = raw;
        else
        {
            float speed = MathF.Acos(Math.Clamp(Vector3.Dot(before, raw), -1f, 1f)) / (float)dt;
            float cutoff = MinCutoffHz + SpeedGain * speed;
            float tau = 1f / (2f * MathF.PI * cutoff);
            float alpha = 1f / (1f + tau / (float)dt);
            smooth = Vector3.Normalize(Vector3.Lerp(before, raw, alpha));
        }
        _smoothed = smooth;
        _history.Enqueue((time, smooth));
        while (_history.Count > 0 && time - _history.Peek().Time > 0.5) _history.Dequeue();

        // Pinch, with two thresholds so a hand on the edge does not chatter.
        // In 3D: seen from the back of the hand, thumb and index tips overlap in the picture while still apart.
        float pinch = Vector3.Distance(Solid(points[4]), Solid(points[8])) / size;
        float closeness = Math.Clamp((ReleaseAt * 1.6f - pinch) / (ReleaseAt * 1.6f - PinchAt), 0f, 1f);
        bool started = false, ended = false;
        if (!Pinching && pinch < PinchAt)
        {
            Pinching = started = true;
            // Back to where the ray was before the fingers moved, and keep that offset while the pinch lasts.
            Vector3 earlier = smooth;
            foreach ((double t, Vector3 d) in _history)
                if (t <= time - LookBackSeconds) earlier = d;
            _pinchOffset = earlier - smooth;
            _frozen = earlier;
            _frozenUntil = time + FreezeSeconds;
        }
        else if (Pinching && pinch > ReleaseAt)
        {
            Pinching = false;
            ended = true;
            _frozen = Vector3.Normalize(smooth + _pinchOffset);
            _frozenUntil = time + FreezeSeconds;
            _pinchOffset = Vector3.Zero;
        }

        // Thumb to the middle fingertip: a second kind of pinch (scrolling).
        float middle = Vector3.Distance(Solid(points[4]), Solid(points[12])) / size;
        if (!_middle && middle < PinchAt && pinch > ReleaseAt) _middle = true;
        else if (_middle && middle > ReleaseAt) _middle = false;

        bool frozen = time < _frozenUntil;
        Vector3 direction = frozen ? _frozen : Vector3.Normalize(smooth + _pinchOffset);
        // The speed it is turning at, for carrying the shown ray on between pictures; none while held for a pinch.
        double gap = time - _targetTime;
        _velocity = frozen || !_hasTarget || gap <= 1e-3 || gap > 0.25 ? Vector3.Zero : (direction - _target) / (float)gap;
        // A pinch clicks where the pointer was before the fingers moved: the shown ray goes straight there, so the
        // glide catching up cannot be taken for a drag.
        if (!_hasTarget || started) { _shown = direction; _shownTime = time; }
        _hasTarget = true;
        _target = direction;
        _targetTime = time;
        _last = new HandRay(true, hand, direction, Pinching, started, ended, Pinching ? 1f : closeness, _middle, right);
        return _last with { Direction = Glide(time) };
    }

    /// <summary>
    /// The ray to show now, between camera pictures: the latest one carried on a little at the hand's speed, eased
    /// into so it moves at display rate instead of jumping 15 times a second. No pinch starts or ends here.
    /// </summary>
    public HandRay Now(double time)
    {
        if (!_last.Tracking) return _last;
        return _last with { Direction = Glide(time), PinchStarted = false, PinchEnded = false };
    }

    Vector3 Glide(double time)
    {
        float ahead = (float)Math.Clamp(time - _targetTime, 0, LeadSeconds);
        Vector3 goal = Vector3.Normalize(_target + _velocity * ahead);
        float dt = (float)Math.Clamp(time - _shownTime, 0, 0.1);
        _shownTime = time;
        float k = 1f - MathF.Exp(-dt / MathF.Max(GlideSeconds, 1e-3f));
        _shown = Vector3.Normalize(Vector3.Lerp(_shown, goal, k));
        return _shown;
    }

    /// <summary>Turns a shoulder-to-hand direction further from where a relaxed hand points, by <see cref="Gain"/>.</summary>
    Vector3 Amplify(Vector3 d, bool right)
    {
        if (MathF.Abs(Gain - 1f) < 1e-3f) return d;
        const float DegToRad = MathF.PI / 180f;
        float yaw = MathF.Atan2(d.X, -d.Z), pitch = MathF.Asin(Math.Clamp(d.Y, -1f, 1f));
        float rest = -RestPitchDeg * DegToRad, inward = (right ? -RestInwardDeg : RestInwardDeg) * DegToRad, limit = 80f * DegToRad;
        yaw = Math.Clamp(inward + (yaw - inward) * Gain, -limit, limit);
        pitch = Math.Clamp(rest + (pitch - rest) * Gain, -limit, limit);
        return new Vector3(MathF.Cos(pitch) * MathF.Sin(yaw), MathF.Sin(pitch), -MathF.Cos(pitch) * MathF.Cos(yaw));
    }

    public void Reset()
    {
        _smoothed = null;
        _history.Clear();
        _pinchOffset = Vector3.Zero;
        _frozenUntil = -1;
        _middle = false;
        Pinching = false;
        _targetTime = _shownTime = 0;
        _hasTarget = false;
        _velocity = Vector3.Zero;
        _last = default;
    }
}

/// <summary>What a pinch means for the mouse, worked out the way touchscreens do it.</summary>
public enum PinchEvent { None, Click, RightClick, DragStart, DragEnd }

/// <summary>
/// Turns pinches into clicks like a touchscreen: a quick pinch is a click (on letting go), pinching and moving is
/// a drag (the button goes down once the hand has moved a little), and pinching and holding still is a right click.
/// So a click never drags by accident, and nothing happens until the wearer means it.
/// </summary>
public sealed class PinchClicks
{
    /// <summary>Moving the ray further than this (degrees) while pinching starts a drag.</summary>
    public float DragDeg { get; init; } = 2.0f;
    /// <summary>Holding a pinch still this long is a right click, seconds.</summary>
    public float HoldSeconds { get; init; } = 0.75f;

    Vector3 _start;
    double _since;
    bool _down, _dragging, _held;

    public bool Dragging => _dragging;

    public PinchEvent Step(HandRay ray, double time)
    {
        if (ray.PinchStarted)
        {
            _down = true;
            _dragging = _held = false;
            _start = ray.Direction;
            _since = time;
            return PinchEvent.None;
        }
        if (!_down) return PinchEvent.None;
        if (ray.PinchEnded || !ray.Tracking)
        {
            _down = false;
            if (_dragging) { _dragging = false; return PinchEvent.DragEnd; }
            return _held ? PinchEvent.None : PinchEvent.Click;
        }
        if (_dragging || _held) return PinchEvent.None;
        float moved = MathF.Acos(Math.Clamp(Vector3.Dot(_start, ray.Direction), -1f, 1f)) * 180f / MathF.PI;
        if (moved > DragDeg) { _dragging = true; return PinchEvent.DragStart; }
        if (time - _since > HoldSeconds) { _held = true; return PinchEvent.RightClick; }
        return PinchEvent.None;
    }

    public void Reset() => _down = _dragging = _held = false;
}
