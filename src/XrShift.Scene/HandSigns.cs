using System.Numerics;

namespace XrShift.Scene;

/// <summary>A hand sign held long enough to count.</summary>
public enum HandSign { None, Palm, TwoPalms, ThumbUp, Fist }

/// <summary>
/// Hand signs, each held for a moment so a passing hand never sets one off: an open palm held still, both palms
/// open, a thumb up, a fist. A sign counts once; the hand has to change shape before it counts again. Pointing
/// with the index finger and moving it up or down scrolls (see <see cref="ScrollNotches"/>).
/// </summary>
public sealed class HandSigns
{
    public double PalmSeconds { get; init; } = 0.8;
    public double TwoPalmsSeconds { get; init; } = 0.5;
    public double ThumbSeconds { get; init; } = 0.5;
    public double FistSeconds { get; init; } = 0.6;
    /// <summary>How far an open palm may drift (picture widths) while it is held still.</summary>
    public float StillLimit { get; init; } = 0.03f;
    /// <summary>Seconds after a sign before another can count.</summary>
    public double Pause { get; init; } = 1.0;
    /// <summary>Index-tip travel (picture heights) per scroll notch.</summary>
    public float ScrollStep { get; init; } = 0.035f;
    /// <summary>Seconds the index finger must point before its movement scrolls (a deliberate stroke, not a passing finger).</summary>
    public double PointSeconds { get; init; } = 0.3;
    public bool UpsideDown { get; set; }

    /// <summary>The sign being held now (counted or not), and how near it is to counting, 0..1.</summary>
    public HandSign Holding { get; private set; }
    public float Progress { get; private set; }

    double _since, _pausedUntil = double.MinValue, _pointSince;
    bool _counted;
    Vector2 _palmFrom;
    float _scrollFrom = float.NaN;
    bool _pointing;

    /// <summary>Notches scrolled in the last step: + = the finger moved up (as dragging a page up on a phone).</summary>
    public int ScrollNotches { get; private set; }

    static Vector2 Palm(IReadOnlyList<Vector3> p) =>
        new((p[0].X + p[5].X + p[9].X + p[13].X + p[17].X) / 5f, (p[0].Y + p[5].Y + p[9].Y + p[13].Y + p[17].Y) / 5f);

    public void Reset()
    {
        Holding = HandSign.None;
        Progress = 0;
        _counted = false;
        _pointing = false;
        _scrollFrom = float.NaN;
        ScrollNotches = 0;
    }

    /// <param name="hands">Up to two hands' 21 points each (none when no hand is seen).</param>
    /// <returns>The sign that counted in this step, or None.</returns>
    public HandSign Step(IReadOnlyList<IReadOnlyList<Vector3>> hands, double time)
    {
        ScrollNotches = 0;
        var shapes = hands.Select(h => HandShapes.Of(h, UpsideDown)).ToList();

        // Pointing: the index tip's height, once it has pointed for a moment.
        int pointer = shapes.IndexOf(HandShape.Point);
        if (pointer >= 0 && shapes.Count(s => s != HandShape.None) == 1)
        {
            float y = hands[pointer][8].Y * (UpsideDown ? -1 : 1);
            if (!_pointing) { _pointing = true; _pointSince = time; _scrollFrom = float.NaN; }
            else if (time - _pointSince >= PointSeconds)
            {
                if (float.IsNaN(_scrollFrom)) _scrollFrom = y;
                int notches = (int)((_scrollFrom - y) / ScrollStep);
                if (notches != 0)
                {
                    ScrollNotches = notches;
                    _scrollFrom -= notches * ScrollStep;
                }
            }
        }
        else
        {
            _pointing = false;
            _scrollFrom = float.NaN;
        }

        HandSign now =
            shapes.Count(s => s == HandShape.Open) >= 2 ? HandSign.TwoPalms
            : shapes.Contains(HandShape.ThumbUp) ? HandSign.ThumbUp
            : shapes.Contains(HandShape.Fist) ? HandSign.Fist
            : shapes.Contains(HandShape.Open) ? HandSign.Palm
            : HandSign.None;

        bool moved = false;
        if (now == HandSign.Palm)
        {
            Vector2 palm = Palm(hands[shapes.IndexOf(HandShape.Open)]);
            moved = Holding == HandSign.Palm && Vector2.Distance(palm, _palmFrom) > StillLimit;
            if (Holding != HandSign.Palm || moved) _palmFrom = palm;
        }
        if (now != Holding || moved)
        {
            Holding = now;
            _since = time;
            _counted = false;
        }
        if (now == HandSign.None || _counted || time < _pausedUntil)
        {
            Progress = 0;
            return HandSign.None;
        }
        double need = now switch
        {
            HandSign.Palm => PalmSeconds,
            HandSign.TwoPalms => TwoPalmsSeconds,
            HandSign.ThumbUp => ThumbSeconds,
            _ => FistSeconds,
        };
        Progress = (float)Math.Clamp((time - _since) / need, 0, 1);
        if (Progress < 1) return HandSign.None;
        _counted = true;
        _pausedUntil = time + Pause;
        Progress = 0;
        return now;
    }
}
