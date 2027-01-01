using System;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>How somebody who's tickled looks: doubled up, thrown from side to side, the face laughing.</summary>
// All of it from the time and who it is: every screen works out the same by itself. Always as fast, and only bigger the further gone they are: a rate
// that went with that, times hours of a clock, would run back and forth.
internal static class Laughing {
    private const double Has = 4.6, Bout = 2.3;            // (ha's a second; seconds from one breath drawn to the next)

    private static float Ease(float x) => SmoothStep(Math.Clamp(x, 0, 1));
    private static float Wave(double t, double rate, double from) => (float)Math.Sin(t * rate * Math.Tau + from);

    /// <summary>How far the mouth is open: a bout of ha-ha-ha, longer the less there's holding it back, then a breath drawn.</summary>
    internal static float Mouth(double t, uint seed, float much) {
        t += seed % 97 * .37;
        var bout = Math.Floor(t / Bout);
        var at = (float)(t / Bout - bout);
        var size = .75f + .25f * RpTipsy.Hash(seed * 31 + (uint)(long)bout);
        var laughs = Ease(at / .08f) * (1 - Ease((at - .3f - .45f * much) / .12f)) * (.55f + .45f * Wave(t, Has, 0));
        var drawn = Ease((at - .84f) / .06f) * (1 - Ease((at - .93f) / .07f));
        return Math.Clamp(laughs * size * (.3f + .6f * much) + .55f * drawn * much, 0, .95f);
    }

    /// <summary>The body, on top of whatever else sways it.</summary>
    internal static RpTipsy.Sway Body(in RpTipsy.Sway sway, double t, uint seed, float much) {
        t += seed % 97 * .37;
        // (a slow one and a quick one over each other: never quite the same)
        float side = .7f * Wave(t, .9, 0) + .3f * Wave(t, 1.56, 1), round = .7f * Wave(t, .73, 2) + .3f * Wave(t, 1.89, 4);
        float fold = much * (6 + 2 * Wave(t, .37, 0)), ha = much * 3 * Mouth(t, 0, much) * Wave(t, Has, 0);
        side *= much;
        round *= much;
        return sway with {
            Hips = sway.Hips + new Vector3(-.012f * side, -.012f * much, -.010f * much),
            Pelvis = sway.Pelvis + new Vector3(0, 2 * round, 2 * side),
            Waist = sway.Waist + new Vector3(fold, 6 * round, 7 * side),
            Chest = sway.Chest + new Vector3(1.2f * fold + ha, 10 * round, 9 * side),
            Neck = sway.Neck + new Vector3(-.6f * fold, -4 * round, -4 * side),
            Head = sway.Head + new Vector3(-1.2f * fold + ha, -7 * round, -6 * side),
        };
    }

    /// <summary>The face: over the one that's there, unless that has more of it.</summary>
    internal static SignExpression Face(SignExpression face, double t, uint seed, float much) {
        var weight = Ease(much * 4);
        if(weight <= face.Weight) return face;
        // (shut with laughing, and a look out of them now and then)
        var peeks = Ease(Wave(t, .18, seed) * 2 - 1.1f);
        return new(Gesture.None, weight, 0, 0, Math.Clamp(.15f + .7f * much, 0, .85f) * (1 - .7f * peeks), .6f + .4f * much, Mouth(t, seed, much), 0, 0, 0, 0) { Prop = true };
    }
}
