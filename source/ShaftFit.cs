using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using FFXIVClientStructs.Havok.Animation.Rig;

namespace GrabbySlappy;

// The penis grip: how thick the shaft is where the hand is, and when the hand's shape for it is worked out again.
//  - Rings along each chain are measured once per skin reading, from its points at rest: every ring's middle, which way
//    the shaft runs there, how thick it is, and the bones it hangs on. Held, only those few bones are read - posed as the
//    skin is (Customize+ and the soft / hard sizing come with them). Before, every point round the hand was read three
//    to five times a frame, for each hand.
//  - The hand's shape for that thickness (GripTables.cs) and where each finger touches (WrapFingers) are worked out again
//    only when it's changed: 3% thicker or thinner (a Customize+ come in, soft / hard, sliding along a shaft that tapers),
//    the hand moved on it, or the hand's shape still settling. Else the fingers keep their last touch.
//  - Too thick to close round (wider than the hand can wrap, like a log): the palm and fingers lie on it, the thumb isn't
//    closed onto it.
public sealed partial class Plugin {
    /// <summary>One penis chain's rings at rest (its skin's model space), evenly along it from its base.</summary>
    private sealed class ShaftRings {
        public float Step;                                  // (how far apart, as a share of the chain's length)
        public Vector3[] Centre = Array.Empty<Vector3>();
        public Vector3[] Axis = Array.Empty<Vector3>();     // (which way it runs there)
        public Vector3[] Across = Array.Empty<Vector3>();   // (a way square to that)
        public float[] Radius = Array.Empty<float>();       // (0: too few points there for a ring)
        public float[] Profile = Array.Empty<float>();      // (each ring's radius at ShapeSectors ways round, Across toward Axis x Across)
        public int[] From = Array.Empty<int>();             // (the bones each hangs on: Bones / Weights from From[k] up to From[k + 1])
        public int[] Bones = Array.Empty<int>();
        public float[] Weights = Array.Empty<float>();
    }

    private readonly ConditionalWeakTable<SkinCloud, ShaftRings[]> shaftRings = new();
    private const float ShaftRingsEnd = 1.24f;   // (past the tip, as far as a stroke's top and the line round it reach)
    private const float ShaftRingAround = 0.08f; // (which way it runs: from the ring that much before to that much after)

    /// <summary>A ring's middle as the circle through its points has it (and that circle's thickness), not their average:
    /// where the points bunch up - a seam, a ridge, a denser side - the average leans that way and the fingers float off
    /// the far side. False (keep the average) if they don't make a circle.</summary>
    private static bool CircleMiddle((int Point, float T)[] sorted, int from, Vector3[] at, float t, float band, Vector3 centre,
        Vector3 axis, Vector3 across, float radius, out Vector3 middle, out float round) {
        middle = centre; round = radius;
        var up = Vector3.Cross(axis, across);
        // (a circle u^2 + v^2 = A u + B v + C through them, least squares, each point counted as for the average)
        double uu = 0, uv = 0, vv = 0, u1 = 0, v1 = 0, w1 = 0, ru = 0, rv = 0, r1 = 0;
        for(var k = from; k < sorted.Length && sorted[k].T < t + band; k++) {
            var near = 1 - MathF.Abs(sorted[k].T - t) / band;
            if(near <= 0) continue;
            double w = near * near;
            var off = at[sorted[k].Point] - centre;
            double u = Vector3.Dot(off, across), v = Vector3.Dot(off, up), r = u * u + v * v;
            uu += w * u * u; uv += w * u * v; vv += w * v * v; u1 += w * u; v1 += w * v; w1 += w;
            ru += w * r * u; rv += w * r * v; r1 += w * r;
        }
        var det = uu * (vv * w1 - v1 * v1) - uv * (uv * w1 - v1 * u1) + u1 * (uv * v1 - vv * u1);
        if(!(Math.Abs(det) > 1e-30)) return false;
        var a = (ru * (vv * w1 - v1 * v1) - uv * (rv * w1 - v1 * r1) + u1 * (rv * v1 - vv * r1)) / det;
        var b = (uu * (rv * w1 - v1 * r1) - ru * (uv * w1 - v1 * u1) + u1 * (uv * r1 - rv * u1)) / det;
        var c = (uu * (vv * r1 - v1 * rv) - uv * (uv * r1 - rv * u1) + ru * (uv * v1 - vv * u1)) / det;
        var (cu, cv) = (a / 2, b / 2);
        var fit = c + cu * cu + cv * cv;
        // (no circle, or one off past half its thickness: a few stray points, not a shaft's cross-section)
        if(!(fit > 0) || cu * cu + cv * cv > 0.25 * radius * radius) return false;
        round = (float)Math.Sqrt(fit);
        if(!(round > 0.002f) || round > radius * 2) return false;
        middle = centre + across * (float)cu + up * (float)cv;
        return true;
    }

    /// <summary>A ring's radius all the way round (its points' distance off its middle, by which way round each is), so
    /// what's held follows the shaft's own cross-section - oval, flatter underneath - and not one circle through it. Ways
    /// round with no point near: from the ones either side; too few with points: the circle all round.</summary>
    private static void RingProfile((int Point, float T)[] sorted, int from, Vector3[] at, float t, float band, Vector3 centre, Vector3 axis,
        Vector3 across, float radius, Span<float> profile) {
        var up = Vector3.Cross(axis, across);
        Span<float> sum = stackalloc float[ShapeSectors], weight = stackalloc float[ShapeSectors];
        sum.Clear(); weight.Clear();
        for(var k = from; k < sorted.Length && sorted[k].T < t + band; k++) {
            var near = 1 - MathF.Abs(sorted[k].T - t) / band;
            if(near <= 0) continue;
            var off = at[sorted[k].Point] - centre;
            off -= axis * Vector3.Dot(off, axis);
            var r = off.Length();
            if(!(r > 1e-5f)) continue;
            // (shared between the two ways round it falls between)
            var u = MathF.Atan2(Vector3.Dot(off, up), Vector3.Dot(off, across)) * (ShapeSectors / (2 * MathF.PI));
            if(u < 0) u += ShapeSectors;
            var i = (int)u % ShapeSectors;
            var f = u - MathF.Floor(u);
            var w = near * near;
            sum[i] += r * w * (1 - f); weight[i] += w * (1 - f);
            sum[(i + 1) % ShapeSectors] += r * w * f; weight[(i + 1) % ShapeSectors] += w * f;
        }
        var filled = 0;
        for(var i = 0; i < ShapeSectors; i++) if(weight[i] > 1e-4f) filled++;
        if(filled < ShapeSectors / 4) { profile.Fill(radius); return; }
        Span<float> raw = stackalloc float[ShapeSectors];
        for(var i = 0; i < ShapeSectors; i++) {
            if(weight[i] > 1e-4f) { raw[i] = sum[i] / weight[i]; continue; }
            int back = 1, ahead = 1;
            while(weight[(i - back + ShapeSectors) % ShapeSectors] <= 1e-4f) back++;
            while(weight[(i + ahead) % ShapeSectors] <= 1e-4f) ahead++;
            var (rb, ra) = (sum[(i - back + ShapeSectors) % ShapeSectors] / weight[(i - back + ShapeSectors) % ShapeSectors], sum[(i + ahead) % ShapeSectors] / weight[(i + ahead) % ShapeSectors]);
            raw[i] = rb + (ra - rb) * back / (back + ahead);
        }
        // (a seam or a vein evened out with the ways either side: a finger lies over them)
        for(var i = 0; i < ShapeSectors; i++)
            profile[i] = (raw[(i - 1 + ShapeSectors) % ShapeSectors] + 2 * raw[i] + raw[(i + 1) % ShapeSectors]) / 4;
    }

    private ShaftRings ShaftRingsOf(SkinCloud cloud, int chain) {
        var all = shaftRings.GetValue(cloud, c => new ShaftRings[c.ChainLength.Length]);
        return all[chain] ??= MakeShaftRings(cloud, chain);
    }

    private static ShaftRings MakeShaftRings(SkinCloud cloud, int chain) {
        var row = RowOf(cloud);
        var rest = row.Points;
        var points = chain < row.Shaft.Length ? (ReadOnlySpan<(int Point, float T)>)row.Shaft[chain] : default;
        // (as the rings were read from the points as drawn: each point counts by how near it is along the shaft, fading
        // out over 2 cm either way)
        var band = 0.02f / cloud.ChainLength[chain];
        var step = Math.Clamp(band * 0.5f, 0.01f, 0.05f);
        var count = Math.Min((int)MathF.Ceiling(ShaftRingsEnd / step) + 1, 160);
        var sorted = points.ToArray();
        Array.Sort(sorted, (a, b) => a.T.CompareTo(b.T));
        int First(float t) {
            int lo = 0, hi = sorted.Length;
            while(lo < hi) { var mid = (lo + hi) >> 1; if(sorted[mid].T < t) lo = mid + 1; else hi = mid; }
            return lo;
        }
        bool Middle(float t, out Vector3 middle) {
            middle = Vector3.Zero;
            var total = 0f;
            var n = 0;
            for(var k = First(t - band); k < sorted.Length && sorted[k].T < t + band; k++) {
                var near = 1 - MathF.Abs(sorted[k].T - t) / band;
                if(near <= 0) continue;
                middle += rest.Rest[sorted[k].Point] * (near * near);
                total += near * near;
                n++;
            }
            if(n < 6 || total <= 0) return false;
            middle /= total;
            return true;
        }
        var rings = new ShaftRings {
            Step = step, Centre = new Vector3[count], Axis = new Vector3[count], Across = new Vector3[count], Radius = new float[count],
            Profile = new float[count * ShapeSectors], From = new int[count + 1],
        };
        var bones = new List<int>();
        var weights = new List<float>();
        var hangs = new Dictionary<int, float>();
        for(var s = 0; s < count; s++) {
            rings.From[s] = bones.Count;
            var t = s * step;
            if(!Middle(t, out var centre)) continue;
            var (back, ahead) = (MathF.Max(t - ShaftRingAround, 0.02f), t + ShaftRingAround);
            Vector3 axis;
            if(Middle(back, out var behind) && Middle(ahead, out var before) && Vector3.DistanceSquared(behind, before) > 1e-8f) axis = Vector3.Normalize(before - behind);
            else if(Middle(back, out behind) && Vector3.DistanceSquared(behind, centre) > 1e-8f) axis = Vector3.Normalize(centre - behind);
            else continue;
            float sum = 0, total = 0;
            hangs.Clear();
            for(var k = First(t - band); k < sorted.Length && sorted[k].T < t + band; k++) {
                var near = 1 - MathF.Abs(sorted[k].T - t) / band;
                if(near <= 0) continue;
                var w = near * near;
                var i = sorted[k].Point;
                var off = rest.Rest[i] - centre;
                sum += (off - axis * Vector3.Dot(off, axis)).Length() * w;
                total += w;
                for(var b = rest.From[i]; b < rest.From[i + 1]; b++) hangs[rest.Bones[b]] = hangs.GetValueOrDefault(rest.Bones[b]) + rest.Weights[b] * w;
            }
            if(total <= 0 || sum / total <= 0.002f) continue;
            var across = SafeNormal(Vector3.Cross(axis, MathF.Abs(axis.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX), Vector3.UnitX);
            var radius = sum / total;
            if(CircleMiddle(sorted, First(t - band), rest.Rest, t, band, centre, axis, across, radius, out var middle, out var round)) (centre, radius) = (middle, round);
            rings.Centre[s] = centre;
            rings.Axis[s] = axis;
            rings.Across[s] = across;
            rings.Radius[s] = radius;
            RingProfile(sorted, First(t - band), rest.Rest, t, band, centre, axis, across, radius, rings.Profile.AsSpan(s * ShapeSectors, ShapeSectors));
            // (the bones that carry most of it: four will do)
            var hung = 0f;
            foreach(var (bone, weight) in hangs) hung += weight;
            for(var b = 0; b < 4 && hangs.Count > 0; b++) {
                var (most, heaviest) = (-1, 0f);
                foreach(var (bone, weight) in hangs) if(weight > heaviest) (most, heaviest) = (bone, weight);
                if(most < 0 || heaviest < hung * 0.02f) break;
                bones.Add(most);
                weights.Add(heaviest);
                hangs.Remove(most);
            }
        }
        rings.From[count] = bones.Count;
        (rings.Bones, rings.Weights) = (bones.ToArray(), weights.ToArray());
        return rings;
    }

    /// <summary>How a ring's bones move it now (rest to drawn, its character's model space).</summary>
    private unsafe bool ShaftRingMove(Body body, hkaPose* pose, SkinCloud cloud, ShaftRings rings, int s, out Matrix4x4 moved) {
        moved = new Matrix4x4();
        if(rings.Radius[s] <= 0) return false;
        var total = 0f;
        for(var k = rings.From[s]; k < rings.From[s + 1]; k++) {
            var bone = rings.Bones[k];
            if((uint)bone >= (uint)cloud.FrameStamp.Length || cloud.FrameStamp[bone] != renderFrame) SkinBoneNow(body, pose, cloud, bone, out _);
            if((uint)bone >= (uint)cloud.FrameOk.Length || !cloud.FrameOk[bone]) continue;
            moved += cloud.FrameMats[bone] * rings.Weights[k];
            total += rings.Weights[k];
        }
        if(total <= 0) return false;
        moved *= 1 / total;
        return true;
    }

    /// <summary>A ring as its bones are drawn now: its middle and how thick it is (its character's model space).</summary>
    private unsafe bool ShaftRingNow(Body body, hkaPose* pose, SkinCloud cloud, ShaftRings rings, int s, out Vector3 centre, out float radius) {
        centre = default; radius = 0;
        if(!ShaftRingMove(body, pose, cloud, rings, s, out var moved)) return false;
        centre = Vector3.Transform(rings.Centre[s], moved);
        // (as thick as it's drawn across: grown or shrunk square to the shaft, not along it)
        var across = rings.Across[s];
        var other = Vector3.Cross(rings.Axis[s], across);
        radius = rings.Radius[s] * MathF.Sqrt(Vector3.TransformNormal(across, moved).Length() * Vector3.TransformNormal(other, moved).Length());
        return float.IsFinite(centre.X) && radius > 0.002f;
    }

    /// <summary>The shaft that far along it, between its two nearest rings, as drawn now.</summary>
    private unsafe bool ShaftNow(Body body, hkaPose* pose, SkinCloud cloud, ShaftRings rings, float t, out Vector3 centre, out float radius) {
        centre = default; radius = 0;
        var count = rings.Radius.Length;
        if(count < 2) return false;
        var x = Math.Clamp(t, 0f, ShaftRingsEnd) / rings.Step;
        var a = Math.Clamp((int)x, 0, count - 2);
        var f = Math.Clamp(x - a, 0f, 1f);
        var okA = ShaftRingNow(body, pose, cloud, rings, a, out var centreA, out var radiusA);
        var okB = ShaftRingNow(body, pose, cloud, rings, a + 1, out var centreB, out var radiusB);
        if(okA && okB) (centre, radius) = (Vector3.Lerp(centreA, centreB, f), radiusA + (radiusB - radiusA) * f);
        else if(okA && f < 0.5f) (centre, radius) = (centreA, radiusA);
        else if(okB && f >= 0.5f) (centre, radius) = (centreB, radiusB);
        else return false;
        return true;
    }

    /// <summary>The shaft where the hand is (as drawn now, its character's model space): the middle, which way it runs,
    /// and how thick it is there.</summary>
    private unsafe bool PenisRing(HandHold hold, SkinCloud cloud, out Vector3 centre, out Vector3 axis, out float radius) {
        centre = axis = default; radius = 0;
        var chain = hold.ChainIndex;
        if(chain < 0 || chain >= cloud.ChainLength.Length || cloud.ChainLength[chain] <= 0) return false;
        var rings = ShaftRingsOf(cloud, chain);
        if(rings.Radius.Length < 2) return false;
        var pose = Pose(hold.Actor, out _);
        if(pose == null) return false;
        var body = BodyFor(hold.Actor);
        var t0 = hold.GripT;
        if(!ShaftNow(body, pose, cloud, rings, t0, out centre, out radius)) return false;
        // its direction: from a bit before to a bit after (the shaft can be bent)
        var (back, ahead) = (MathF.Max(t0 - ShaftRingAround, 0.02f), t0 + ShaftRingAround);
        var hasBehind = ShaftNow(body, pose, cloud, rings, back, out var behind, out _);
        if(hasBehind && ShaftNow(body, pose, cloud, rings, ahead, out var before, out _) && Vector3.DistanceSquared(behind, before) > 1e-8f)
            axis = Vector3.Normalize(before - behind);
        else if(hasBehind && Vector3.DistanceSquared(behind, centre) > 1e-8f) axis = Vector3.Normalize(centre - behind);
        else return false;
        return true;
    }

    // ---------------------------------------------------------------- when the hand's shape is worked out again

    /// <summary>A penis-gripping hand's: the thickness its shape is for, and where it was on the shaft when its fingers
    /// last found it.</summary>
    private sealed class ShaftHand {
        public float Diameter = float.NaN;   // (the hand's shape is for this one: moved on only past ShaftRefit)
        public int Due = int.MinValue / 2;   // (the frame its fingers were to find the shaft again from)
        public float Gap = float.NaN;
        public Vector3 Facing, Fingers;      // (the palm's facing and its fingers' way, in the shaft's own frame there)
        public bool Hug;                     // (too thick to close round: lain on, the thumb not closed onto it)
        public int Seen = int.MinValue / 2;  // (the last frame its fingers were looked at)
        public int HandSkin = -1, ThumbSet;  // (the hand's own skin reading its fingers found the shaft with; the thumb's settings)
        public float HandSize = float.NaN;   // (how thick its fingers were, Customize+ included)
        public readonly float[] Shape = new float[ShapeProbes * 6];   // (the shaft's shape under the hand: ShapeSignature)
        public bool ShapeKnown;
    }

    private readonly ConditionalWeakTable<HandHold, ShaftHand> shaftHands = new();
    private const float ShaftRefit = 0.03f;             // (3% thicker or thinner, in its log)
    private const float ShaftMovedOn = 0.003f;          // (the palm that much nearer or further, m)
    private static readonly float ShaftTurnedOn = MathF.Cos(3f * MathF.PI / 180f);   // (...or turned on it 3 degrees)
    private const float ShaftSqueeze = 0.0015f;         // (the fingers that far into a shaft, m: a hand squeezing one)
    private const float ShaftShapeOn = 0.002f;          // (its shape under the hand that much different anywhere, m)
    private static readonly float[] shapeSig = new float[ShapeProbes * 6];
    private const float ShaftHugFrom = 0.9f, ShaftHugTill = 0.85f;   // (the tables' width, its thickness / 2.11 hand lengths: about 14 cm on an average hand)

    /// <summary>The thickness the hand's shape is made for: the shaft's, changed only when that's 3% off.</summary>
    private float ShaftGripDiameter(HandHold hold, float diameter) {
        var s = shaftHands.GetOrCreateValue(hold);
        if(!float.IsFinite(s.Diameter) || !(diameter > 0) || MathF.Abs(MathF.Log(diameter / s.Diameter)) > ShaftRefit) {
            if(diameter > 0) s.Diameter = diameter;
            s.Due = renderFrame;
        }
        return float.IsFinite(s.Diameter) ? s.Diameter : diameter;
    }

    /// <summary>After the hand's shape is laid (TableGrip): whether its fingers find the shaft again this frame - its shape
    /// still settling, the palm moved or turned on it, or the hand itself changed - and whether it's too thick to close
    /// round (the preview too: it shows the same).</summary>
    private void ShaftGripWatch(HandHold hold, nint actor, int side, Vector3 palmFacing, Vector3 palmFingers, Vector3 palmAt, float scale, float grow) {
        var s = shaftHands.GetOrCreateValue(hold);
        if(gripStates.TryGetValue((actor, side), out var st) && float.IsFinite(st.LogWidth)) {
            var width = MathF.Exp(st.LogWidth) / (grow > 0 ? grow : 1f);   // (the hand as drawn: Customize+'s size of it too)
            var hug = s.Hug ? width > ShaftHugTill : width >= ShaftHugFrom;
            if(hug != s.Hug || MathF.Abs(st.Want - st.LogWidth) > 0.003f || st.FarMix is > 0f and < 1f) s.Due = renderFrame;
            s.Hug = hug;
        }
        // (the palm against the shaft, in the shaft's own frame there: the shaft moving or bending with the hand on it is no change)
        var off = palmAt - tubeAt;
        var square = off - tubeDir * Vector3.Dot(off, tubeDir);
        var gap = square.Length() - tubeRadius;
        var outward = SafeNormal(square, Vector3.UnitY);
        var round = Vector3.Cross(tubeDir, outward);
        Vector3 Own(Vector3 v) => new(Vector3.Dot(v, outward), Vector3.Dot(v, tubeDir), Vector3.Dot(v, round));
        var (facing, fingers) = (Own(SafeNormal(palmFacing, Vector3.UnitY)), Own(SafeNormal(palmFingers, Vector3.UnitX)));
        // (the hand's own side: its skin read in, or read again for new gear; Customize+ resizing it; the thumb's settings moved)
        var handSkin = HasHandSkin(actor, side) && skins.TryGetValue(actor, out var cloud) ? cloud.Read : 0;
        var handSize = fingerThickness * MathF.Sqrt(new Vector3(fingerDelta.M11, fingerDelta.M12, fingerDelta.M13).Length() *
                                                    new Vector3(fingerDelta.M21, fingerDelta.M22, fingerDelta.M23).Length());
        var thumbSet = HashCode.Combine(config.ThumbBaseBend, config.ThumbHinge, config.ThumbLift, config.ThumbSpread, config.ThumbTwist);
        if(!float.IsFinite(s.Gap) || MathF.Abs(gap - s.Gap) * scale > ShaftMovedOn ||
           Vector3.Dot(facing, s.Facing) < ShaftTurnedOn || Vector3.Dot(fingers, s.Fingers) < ShaftTurnedOn ||
           handSkin != s.HandSkin || thumbSet != s.ThumbSet ||
           handSize > 0 && float.IsFinite(handSize) && (!float.IsFinite(s.HandSize) || MathF.Abs(MathF.Log(handSize / s.HandSize)) > ShaftRefit))
            s.Due = renderFrame;
        // (the shaft's own shape under the hand, asked for this frame: bending or swelling under the outer fingers, which
        // the palm and the thickness at the grip don't show - laid here if the palm didn't: whenever the fingers look this
        // frame, they'd lay it anyway; settled, every third frame, as often as each finger looks)
        var asked = shaftShapes.TryGetValue(hold, out var a) ? a : null;
        var shape = asked != null && (asked.Frame == renderFrame || renderFrame - s.Due < 3 || (renderFrame + side) % 3 == 0) ? LaidShape(asked) : null;
        if(shape != null) {
            ShapeSignature(shape, outward, round, scale, shapeSig);
            var moved = !s.ShapeKnown;
            for(var i = 0; i < shapeSig.Length && !moved; i++) moved = MathF.Abs(shapeSig[i] - s.Shape[i]) * scale > ShaftShapeOn;
            if(moved) s.Due = renderFrame;
        }
        if(s.Due == renderFrame) {
            (s.Gap, s.Facing, s.Fingers, s.HandSkin, s.HandSize, s.ThumbSet) = (gap, facing, fingers, handSkin, handSize, thumbSet);
            // (fitted without it - the round tube: once it's back, fitted again; on a refit frame it's always tried above)
            if(shape != null) { Array.Copy(shapeSig, s.Shape, shapeSig.Length); s.ShapeKnown = true; }
            else s.ShapeKnown = false;
        }
    }

    /// <summary>A penis-gripping hand whose fingers keep their last touch: nothing's changed for long enough that every
    /// finger has found the shaft since (each takes its turn every third frame). Asked each frame its fingers are seen.</summary>
    private bool ShaftGripSettled(HandHold hold) {
        if(!tubeOn || ZoneDef.All[hold.Zone].Kind != ZoneKind.Penis || !shaftHands.TryGetValue(hold, out var s)) return false;
        // (back in view, or wrapping again after a while: the shaft may have changed meanwhile)
        if(s.Seen < renderFrame - 1) s.Due = renderFrame;
        s.Seen = renderFrame;
        return renderFrame - s.Due >= 3;
    }

    /// <summary>Too thick for the hand to close round: the thumb isn't closed onto it.</summary>
    private bool ShaftHug(HandHold hold) => shaftHands.TryGetValue(hold, out var s) && s.Hug;

    // ---------------------------------------------------------------- the palm on it

    /// <summary>Your palm's own skin at rest, off the palm's middle: how far out of it (its facing), toward the fingers,
    /// and across it.</summary>
    private sealed class PalmSkin {
        public float[] Out = Array.Empty<float>(), Along = Array.Empty<float>(), Across = Array.Empty<float>();
        public bool Flipped;   // (Flip palm as it was read: changed, it's read again)
    }

    private readonly ConditionalWeakTable<SkinCloud, PalmSkin?[]> palmSkins = new();
    private const float PalmSkinOwn = 0.95f;   // (how much of a point's weight on the palm bone, for it to count as the palm's)

    private PalmSkin MakePalmSkin(SkinCloud cloud, int side) {
        var palm = new PalmSkin();
        var s = SideName[side];
        if(!cloud.Rest.TryGetValue($"j_te_{s}", out var wrist) || !cloud.Rest.TryGetValue($"j_naka_a_{s}", out var middle) ||
           !cloud.Rest.TryGetValue($"j_hito_a_{s}", out var index) || !cloud.Rest.TryGetValue($"j_ko_a_{s}", out var little)) return palm;
        // (the palm's middle and facing as PalmNormal has them)
        var centre = Vector3.Lerp(wrist.At, middle.At, 0.6f);
        var normal = SafeNormal(Vector3.Cross(middle.At - wrist.At, index.At - little.At) * (side == 0 ? 1 : -1), Vector3.UnitZ);
        palm.Flipped = config.FlipPalm;
        if(config.FlipPalm) normal = -normal;
        var reach = middle.At - wrist.At;
        var fingers = SafeNormal(reach - normal * Vector3.Dot(reach, normal), Vector3.UnitY);
        var across = Vector3.Cross(normal, fingers);
        var top = $"j_te_{s}";
        var (outs, alongs, acrosses) = (new List<float>(), new List<float>(), new List<float>());
        foreach(var hp in cloud.Hand[side]) {
            if(hp.Top != top) continue;
            // (only skin that moves with the palm alone: the thumb's ball hangs partly on the thumb, closed round the shaft
            // with it - taken as rigid, it held the palm 6 mm off)
            var onPalm = 0f;
            for(var k = 0; k < hp.Bones.Length; k++) if(hp.Bones[k] == top) onPalm += hp.Weights[k];
            if(onPalm < PalmSkinOwn) continue;
            var off = hp.Rest - centre;
            var up = Vector3.Dot(off, normal);
            if(up <= 0) continue;   // (the back of the hand never meets it)
            outs.Add(up);
            alongs.Add(Vector3.Dot(off, fingers));
            acrosses.Add(Vector3.Dot(off, across));
        }
        (palm.Out, palm.Along, palm.Across) = (outs.ToArray(), alongs.ToArray(), acrosses.ToArray());
        return palm;
    }

    /// <summary>How far the palm's middle sits off the shaft's surface (tubeRadius, tubeSqueeze) for its own skin to lie
    /// on it - the skin that meets it first pressed in as far as the fingers are. The palm faces back along `radial`, the
    /// shaft runs `axis` (slanted across the palm with the fingers' slant), `along` nearer the fingers than the palm's
    /// middle. Your model space, your hand grown by `grow`; `fallback` if your hand's skin isn't read. `shape`: the shaft's own
    /// shape round the hand (each palm point meets it where it is along it and round it), else the round tube.</summary>
    private float PalmOnShaft(nint self, int side, Vector3 radial, Vector3 fingerWay, Vector3 axis, float along, float grow, float fallback,
        ShaftShape? shape = null) {
        if(!(grow > 0) || !skins.TryGetValue(self, out var cloud) || !cloud.Done) return fallback;
        var read = palmSkins.GetValue(cloud, _ => new PalmSkin?[2]);
        if(read[side] is not { } palm || palm.Flipped != config.FlipPalm) read[side] = palm = MakePalmSkin(cloud, side);
        var reach = (tubeRadius - tubeSqueeze) / grow;
        if(palm.Out.Length < 5 || !(reach > 0)) return fallback;
        // (the shaft's way in the palm's own plane: across it, leaning toward the fingers by the slant)
        var face = -radial;
        var fingers = SafeNormal(fingerWay - face * Vector3.Dot(fingerWay, face), Vector3.UnitY);
        var (wf, ws) = (Vector3.Dot(axis, fingers), Vector3.Dot(axis, Vector3.Cross(face, fingers)));
        var wl = MathF.Sqrt(wf * wf + ws * ws);
        if(wl < 1e-4f) return fallback;
        (wf, ws) = (wf / wl, ws / wl);
        var at = along / grow;
        if(LaidShape(shape) is { } laid) return PalmOnShape(laid, palm, radial, fingers, Vector3.Cross(face, fingers), wf, ws, at, grow, fallback);
        // (each point meets the shaft with the palm's middle its own height plus the shaft's reach out, less how far it's
        // off the shaft's line in the palm's plane; the one wanting the middle furthest out is where they meet)
        var most = float.NegativeInfinity;
        for(var i = 0; i < palm.Out.Length; i++) {
            var off = (palm.Along[i] - at) * ws - palm.Across[i] * wf;
            if(MathF.Abs(off) >= reach) continue;
            most = MathF.Max(most, palm.Out[i] + MathF.Sqrt(reach * reach - off * off));
        }
        return float.IsFinite(most) ? most * grow - tubeRadius : fallback;
    }

    /// <summary>PalmOnShaft on the shaft's own shape: each palm point where it is along the shaft and the way round it faces,
    /// meeting the skin there - off the middle of the ring there, at its radius that way round.</summary>
    private float PalmOnShape(ShaftShape shape, PalmSkin palm, Vector3 radial, Vector3 fingers, Vector3 across, float wf, float ws, float at,
        float grow, float fallback) {
        // (in the palm's plane: along the shaft, and square to it)
        var lateral = fingers * ws - across * wf;
        var most = float.NegativeInfinity;
        for(var i = 0; i < palm.Out.Length; i++) {
            var off = ((palm.Along[i] - at) * ws - palm.Across[i] * wf) * grow;
            var h = ((palm.Along[i] - at) * wf + palm.Across[i] * ws) * grow;
            var k = ShapeRingAt(shape, h, out var f);
            var middle = shape.X * (shape.Cx[k] + (shape.Cx[k + 1] - shape.Cx[k]) * f) + shape.Y * (shape.Cy[k] + (shape.Cy[k + 1] - shape.Cy[k]) * f);
            var (inward, aside) = (Vector3.Dot(middle, radial), off - Vector3.Dot(middle, lateral));
            // (which way round it meets the skin: off the ring's middle by the reach out toward the palm, aside across - the
            // reach first as the round tube's, then as read that way)
            var reach = tubeRadius - tubeSqueeze;
            for(var pass = 0; pass < 2 && reach > 0; pass++) {
                var way = radial * MathF.Sqrt(MathF.Max(reach * reach - aside * aside, 0f)) + lateral * aside;
                reach = ShapeRadius(shape, k, f, Vector3.Dot(way, shape.X), Vector3.Dot(way, shape.Y)) - tubeSqueeze;
            }
            if(!(reach > 0) || MathF.Abs(aside) >= reach) continue;
            most = MathF.Max(most, palm.Out[i] * grow + inward + MathF.Sqrt(reach * reach - aside * aside));
        }
        return float.IsFinite(most) ? most - tubeRadius : fallback;
    }
}
