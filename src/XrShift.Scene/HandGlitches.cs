using System.Numerics;

namespace XrShift.Scene;

/// <summary>
/// Hand trackers sometimes mix up fingers for a picture or two, most of all in a dim room: the index tip lands
/// where the little finger was, or the thumb and index tips jump across the hand while the wrist stays put. A
/// pointer or a pinch built on such a picture jumps or clicks by itself. This filter keeps each hand's last good
/// points instead (moved along with the wrist) until the new shape has been seen a few pictures in a row, so a
/// real quick movement still comes through after a moment.
/// </summary>
public sealed class HandGlitches
{
    /// <summary>How far (in hand sizes, wrist to middle knuckle) a fingertip may jump more than the wrist did.</summary>
    public float JumpLimit { get; init; } = 0.7f;
    /// <summary>Pictures in a row with the new shape before it is believed.</summary>
    public int Believe { get; init; } = 3;
    /// <summary>A hand not seen for this long starts afresh.</summary>
    public double Forget { get; init; } = 0.3;

    sealed class Track
    {
        public Vector3[] Points = [];
        public int Odd;
        public double At;
    }
    readonly List<Track> _tracks = [];

    /// <summary>Glitches held back so far (for the log).</summary>
    public int Held { get; private set; }

    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.X, a.Y), new Vector2(b.X, b.Y));

    /// <summary>True when 'now' looks like a mix-up of the hand that was 'before'.</summary>
    public bool Glitch(IReadOnlyList<Vector3> before, IReadOnlyList<Vector3> now)
    {
        float size = MathF.Max(Flat(before[0], before[9]), 0.02f);
        float wrist = Flat(before[0], now[0]);
        float thumb = Flat(before[4], now[4]), index = Flat(before[8], now[8]);
        if (MathF.Max(thumb, index) - wrist > JumpLimit * size) return true;
        // The index tip now where the little finger's tip was (the fingers swapped), with the hand itself still.
        return index > 0.3f * size && Flat(now[8], before[20]) < 0.5f * index && wrist < 0.3f * size;
    }

    /// <summary>Each hand's points to use: the new ones, or the last good ones while a glitch lasts.</summary>
    public IReadOnlyList<Vector3[]> Step(IReadOnlyList<Vector3[]> hands, double time)
    {
        _tracks.RemoveAll(t => time - t.At > Forget);
        var used = new HashSet<Track>();
        var result = new List<Vector3[]>(hands.Count);
        foreach (Vector3[] hand in hands)
        {
            if (hand.Length < 21) { result.Add(hand); continue; }
            Track? track = _tracks.Where(t => !used.Contains(t))
                .OrderBy(t => Flat(t.Points[0], hand[0])).FirstOrDefault();
            if (track is not null && Flat(track.Points[0], hand[0]) > 0.25f) track = null;
            if (track is null)
            {
                track = new Track { Points = hand, At = time };
                _tracks.Add(track);
                used.Add(track);
                result.Add(hand);
                continue;
            }
            used.Add(track);
            if (Glitch(track.Points, hand) && ++track.Odd < Believe)
            {
                // Keep the last good shape, carried along with the wrist.
                Vector3 move = hand[0] - track.Points[0];
                Vector3[] kept = track.Points.Select(p => p + move).ToArray();
                track.Points = kept;
                track.At = time;
                Held++;
                result.Add(kept);
                continue;
            }
            track.Odd = 0;
            track.Points = hand;
            track.At = time;
            result.Add(hand);
        }
        return result;
    }
}
