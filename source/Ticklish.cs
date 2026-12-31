using System;

namespace GrabbySlappy;

/// <summary>Where a body's ticklish, and how the fingers that lie there go about it.</summary>
internal static class Ticklish {
    private const float Side = .45f;                       // (how much the skin has to face sideways to be a flank: the belly's edge to the back's)
    private const double Runs = 15;                        // (radians a second: each finger digs in a good two times. Always as fast: how hard is how far they lift)
    private const float Lifts = .42f;                      // (of a curl: some 18 degrees a joint)

    /// <summary>The feet, the belly, the sides from the hips up to under the arms.</summary>
    internal static bool Is(SkinVertex at) => at.Area == TouchArea.Feet || at.Kind == ZoneKind.Belly || at.Kind == ZoneKind.Body && MathF.Abs(at.RestNormal.X) > Side;

    /// <summary>How far that finger's off the skin this moment, of a curl. Never into it: down again it's back where it touches.</summary>
    /// <param name="hard">0 to 1.</param>
    internal static float Lift(float hard, int finger, int side, double now) =>
        hard <= 0 ? 0 : Lifts * (.4f + .6f * hard) * MathF.Min(1, hard * 4) * (.5f + .5f * (float)Math.Sin(now * Runs - finger * 1.35 + side * 2.1));
}
