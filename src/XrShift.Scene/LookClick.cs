namespace XrShift.Scene;

/// <summary>Where look-to-click is: nothing, filling the first ring, deciding, dragging, or about to let go.</summary>
public enum LookPhase { Idle, Arming, Deciding, Dragging, Releasing }

/// <summary>What look-to-click did in one step.</summary>
public enum LookEvent { None, Click, DragStart, DragEnd }

/// <summary>
/// Clicking with the head alone, for when hands are busy or not seen. Rest your gaze on something: a first ring
/// fills (arming). Then a second ring fills (deciding): stay still and it clicks; move your head instead and the
/// press becomes a drag, which ends where you hold still again. After a click the gaze must move on before the
/// next one can start, so reading a page never clicks it over and over.
/// </summary>
public sealed class LookClick
{
    /// <summary>Seconds of still gaze before the second ring starts.</summary>
    public double ArmSeconds { get; init; } = 0.8;
    /// <summary>Seconds of the second ring: still all through it is a click.</summary>
    public double DecideSeconds { get; init; } = 0.6;
    /// <summary>Seconds of stillness that end a drag (after a short settling moment).</summary>
    public double ReleaseSeconds { get; init; } = 0.7;
    /// <summary>The gaze counts as still while it stays within this many degrees.</summary>
    public float StillDeg { get; init; } = 1.0f;
    /// <summary>Moving this far while deciding turns the press into a drag.</summary>
    public float MoveDeg { get; init; } = 1.8f;
    /// <summary>After a click or a drag, the gaze must move this far before the next ring starts.</summary>
    public float RearmDeg { get; init; } = 2.5f;

    public LookPhase Phase { get; private set; }
    /// <summary>How full the ring of the current phase is, 0..1.</summary>
    public float Progress { get; private set; }
    /// <summary>Where the gaze was when the press began (yaw, pitch degrees): the spot a click lands on.</summary>
    public (float Yaw, float Pitch) PressedAt => _anchor;

    (float Yaw, float Pitch) _anchor, _last, _doneAt;
    double _since, _stillSince;
    bool _waitRearm;

    public static float Apart((float Yaw, float Pitch) a, (float Yaw, float Pitch) b)
    {
        float dy = MathF.IEEERemainder(a.Yaw - b.Yaw, 360f);
        float dp = a.Pitch - b.Pitch;
        return MathF.Sqrt(dy * dy + dp * dp);
    }

    /// <summary>Forget any ring in progress (a drag in progress is dropped: let go of the button yourself).</summary>
    public void Reset()
    {
        Phase = LookPhase.Idle;
        Progress = 0;
        _waitRearm = false;
    }

    /// <param name="yawDeg">Where the head points (yaw + = left).</param>
    /// <param name="pitchDeg">... (pitch + = up).</param>
    /// <param name="onTarget">The gaze is on something that can be clicked.</param>
    public LookEvent Step(float yawDeg, float pitchDeg, bool onTarget, double time)
    {
        var at = (yawDeg, pitchDeg);
        switch (Phase)
        {
            case LookPhase.Idle:
                Progress = 0;
                if (_waitRearm)
                {
                    if (Apart(at, _doneAt) < RearmDeg) return LookEvent.None;
                    _waitRearm = false;
                }
                if (!onTarget) return LookEvent.None;
                Start(at, time);
                return LookEvent.None;

            case LookPhase.Arming:
                if (!onTarget) { Phase = LookPhase.Idle; Progress = 0; return LookEvent.None; }
                if (Apart(at, _anchor) > StillDeg) { Start(at, time); return LookEvent.None; }
                Progress = (float)Math.Clamp((time - _since) / ArmSeconds, 0, 1);
                if (Progress >= 1)
                {
                    Phase = LookPhase.Deciding;
                    _since = time;
                    Progress = 0;
                }
                return LookEvent.None;

            case LookPhase.Deciding:
                if (Apart(at, _anchor) > MoveDeg)
                {
                    Phase = LookPhase.Dragging;
                    _last = at;
                    _stillSince = time;
                    Progress = 0;
                    return LookEvent.DragStart;
                }
                Progress = (float)Math.Clamp((time - _since) / DecideSeconds, 0, 1);
                if (Progress < 1) return LookEvent.None;
                Done(_anchor);
                return LookEvent.Click;

            default: // dragging or about to let go
                if (Apart(at, _last) > StillDeg)
                {
                    _last = at;
                    _stillSince = time;
                    Phase = LookPhase.Dragging;
                    Progress = 0;
                    return LookEvent.None;
                }
                const double settle = 0.25;
                if (time - _stillSince < settle) return LookEvent.None;
                Phase = LookPhase.Releasing;
                Progress = (float)Math.Clamp((time - _stillSince - settle) / ReleaseSeconds, 0, 1);
                if (Progress < 1) return LookEvent.None;
                Done(at);
                return LookEvent.DragEnd;
        }
    }

    void Start((float, float) at, double time)
    {
        Phase = LookPhase.Arming;
        _anchor = at;
        _since = time;
        Progress = 0;
    }

    void Done((float, float) at)
    {
        Phase = LookPhase.Idle;
        Progress = 0;
        _doneAt = at;
        _waitRearm = true;
    }
}
