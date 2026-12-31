using System;
using System.Numerics;
using Ape.Posing;

namespace GrabbySlappy;

/// <summary>Where a pair of joined hands goes as whoever's held by it is pinned: up from between the two, beside their head, then over it.</summary>
internal static class PinnedHands {
    // (off the shoulder of the one held, in their arm lengths: out to that side, up, toward the one holding)
    private static readonly Vector3 Beside = new(.36f, .56f, .28f), Over = new(-.20f, .84f, .18f);
    // (how far the fingers point up from straight out, a half circle is pi: a little outward beside the head, a little inward over it)
    private const float UpBeside = 1.25f, UpOver = 1.72f;
    private const float ApartPinned = .72f;   // (centre to centre, in arm lengths: near enough to reach over the other's head)

    /// <summary>The palm, its fingers and the elbow of one of the two hands, from where FaceMeet has them to how high they're held.</summary>
    /// <param name="high">0: as FaceMeet has them, .5: beside the head, 1: over it.</param>
    /// <param name="held">Me is the one pinned, else the one holding.</param>
    internal static void Raise(float high, bool held, nint me, int mySide, nint other, int otherSide, Stance? stance, ref Vector3 palm, ref Vector3 fingers, out Vector3? elbow) {
        elbow = null;
        if(!(high > 0) || !HoldPoses.ShoulderNow(me, mySide, out var myShoulder, out var myArm, out var myForward, stance) ||
           !HoldPoses.ShoulderNow(other, otherSide, out var otherShoulder, out var otherArm, out var otherForward)) return;
        var up = Eased(high * 2);
        var over = Eased(high * 2 - 1);
        // (the same spot for both, whichever's asked: from the one held toward the one holding)
        var (shoulder, arm, by, byArm, side) = held ? (myShoulder, myArm, otherShoulder, otherArm, mySide) : (otherShoulder, otherArm, myShoulder, myArm, otherSide);
        var x = Level(otherShoulder - myShoulder, myForward);
        var toward = held ? x : -x;
        var outward = Vector3.Cross(Vector3.UnitY, toward) * (side == 0 ? 1 : -1);
        var off = x * HandInHand.PalmOff * (myArm + otherArm) / 2;
        var spot = Vector3.Lerp(Beside, Over, over) * arm;
        var meet = Vector3.Lerp(palm + off, shoulder + outward * spot.X + Vector3.UnitY * spot.Y + toward * spot.Z, up);
        meet = BodyReach.SharedPoint(meet, shoulder, arm * HoldPoses.MeetReach, by, byArm * HoldPoses.MeetReach, ordered: true);
        palm = meet - off;
        // (round by the outside, never through each other)
        var flat = Level(fingers, outward);
        var points = MathF.Atan2(fingers.Y, Vector3.Dot(fingers, flat));
        points += (UpBeside + (UpOver - UpBeside) * over - points) * up;
        fingers = flat * MathF.Cos(points) + Vector3.UnitY * MathF.Sin(points);
        // (hanging, an elbow points back. Up, it's out to the side: the one held's opens as the hands go over the head)
        var hangs = HandInHand.ElbowHangs(mySide);
        var raised = held ? new Vector3(.95f, -.55f + .75f * over, -.1f) : new Vector3(.6f, -.8f, 0);
        if(mySide != 0) raised.X = -raised.X;
        elbow = Vector3.Lerp(hangs, raised, up);
    }

    /// <summary>How high these hands hold that one's, pinned by them: 0 to 1.</summary>
    internal static float High(HandSlots hands, nint who) {
        var high = 0f;
        foreach(var h in hands) if(Holds.OnTheirHand(h, who)) high = MathF.Max(high, h!.Joined.PinShown);
        return high;
    }

    /// <summary>How far apart they stand for it: as they would holding both hands, and closer the higher.</summary>
    internal static float Apart(float natural, float high, float arm, float otherArm) =>
        MathF.Min(natural, natural + (ApartPinned * (arm + otherArm) / 2 - natural) * Eased(high * 2));

    private static Vector3 Level(Vector3 way, Vector3 orElse) {
        way.Y = orElse.Y = 0;
        return way.Length() > .05f ? Vector3.Normalize(way) : SafeNormal(orElse, Vector3.UnitZ);
    }

    private static float Eased(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
}
