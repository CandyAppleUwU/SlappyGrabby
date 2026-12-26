using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace GrabbySlappy;

// The shaft as the hand holding it meets it: the rings round the hand (ShaftFit.cs), each one's radius all the way round,
// as drawn this frame. So its own cross-section (oval, flatter underneath), how it thickens or thins under the hand and
// where it bends all count, not one round tube through the ring where the hand is. On a regular shaft that tube was off
// the skin by up to 3 mm round the ring and 5 mm under the little finger; at Customize+ sizes 10-14 mm: fingers floated,
// the palm and thumb sank. Asked for once a frame for each hand on a shaft, laid the first time the palm or a finger
// wants it; a point's gap is then a lookup.
public sealed partial class Plugin {
    private const int ShapeSectors = 32;     // (ways round each ring)
    private const int ShapeRingsMost = 40;
    private const float ShapeReach = 0.09f;  // (that far along the shaft either side of the hand, rest metres: past its width)
    private const float ShapeAxisProbe = 0.01f;   // (along a ring's own axis that far, rest metres: which way it runs as drawn)
    private const float ShapeSteepest = 0.3f;     // (a ring turned further off the hand's tube than this (cos, ~73 deg): the shaft's turned away)
    private static readonly float[] ShapeCos = MakeShapeWay(true), ShapeSin = MakeShapeWay(false);

    private static float[] MakeShapeWay(bool cos) {
        var way = new float[ShapeSectors];
        for(var i = 0; i < ShapeSectors; i++) way[i] = cos ? MathF.Cos(i * 2 * MathF.PI / ShapeSectors) : MathF.Sin(i * 2 * MathF.PI / ShapeSectors);
        return way;
    }

    /// <summary>One hand's shaft this frame (your model space): rings along the hand's tube (At, Z), each one's middle off
    /// that line (in X / Y) and its radius at each way round (from X toward Y), in order along it.</summary>
    private sealed class ShaftShape {
        public int Frame = -1, Tried = -1, Asked = -1;   // (laid / tried / asked for: the frame)
        public int Count;
        public Vector3 At, X, Y, Z;
        public readonly float[] H = new float[ShapeRingsMost], Cx = new float[ShapeRingsMost], Cy = new float[ShapeRingsMost];
        public readonly float[] R = new float[ShapeRingsMost * ShapeSectors];
        public readonly float[] Angle = new float[ShapeSectors + 1], Reach = new float[ShapeSectors + 1];   // (one ring's, while laid)
        // (what it's laid from, as asked for)
        public SkinCloud? Cloud;
        public nint Actor;
        public int Chain;
        public float GripT;
        public Vector3 TAt, TScale, RootAt, RootScale;
        public Quaternion TTurn, RootTurn;
    }

    private readonly ConditionalWeakTable<HandHold, ShaftShape> shaftShapes = new();
    private ShaftShape? tubeShape;   // (the hand being wrapped: its shaft's shape asked for this frame; none: the round tube)

    /// <summary>The hand's shaft round its tube (tubeAt, tubeDir as set for it), from the shaft owner's rings as their bones
    /// are drawn now - laid when first wanted (LaidShape). The shaft owner's model space to yours: their root (at, turn,
    /// scale), then yours undone.</summary>
    private ShaftShape AskShaftShape(HandHold hold, SkinCloud cloud, Vector3 tAt, Quaternion tTurn, Vector3 tScale,
        Vector3 rootAt, Quaternion rootTurn, Vector3 rootScale) {
        var shape = shaftShapes.GetOrCreateValue(hold);
        var z = SafeNormal(tubeDir, Vector3.UnitZ);
        // (asked again this frame for the same: as it is - the preview tries a few places a frame)
        if(shape.Asked == renderFrame && shape.Cloud == cloud && shape.Actor == hold.Actor && shape.Chain == hold.ChainIndex && shape.GripT == hold.GripT &&
           shape.At == tubeAt && shape.Z == z && shape.TAt == tAt && shape.TTurn == tTurn && shape.TScale == tScale &&
           shape.RootAt == rootAt && shape.RootTurn == rootTurn && shape.RootScale == rootScale)
            return shape;
        (shape.Asked, shape.Tried, shape.Frame, shape.Count) = (renderFrame, -1, -1, 0);
        (shape.Cloud, shape.Actor, shape.Chain, shape.GripT) = (cloud, hold.Actor, hold.ChainIndex, hold.GripT);
        (shape.TAt, shape.TTurn, shape.TScale, shape.RootAt, shape.RootTurn, shape.RootScale) = (tAt, tTurn, tScale, rootAt, rootTurn, rootScale);
        shape.At = tubeAt;
        shape.Z = z;
        shape.X = SafeNormal(Vector3.Cross(z, MathF.Abs(z.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX), Vector3.UnitX);
        shape.Y = Vector3.Cross(z, shape.X);
        return shape;
    }

    /// <summary>The shape asked for this frame, laid the first time it's wanted. None: not asked for this frame, or too few
    /// rings near the hand.</summary>
    private ShaftShape? LaidShape(ShaftShape? shape) {
        if(shape == null || shape.Asked != renderFrame) return null;
        if(shape.Tried != renderFrame) {
            shape.Tried = renderFrame;
            if(LayShaftShape(shape)) shape.Frame = renderFrame;
        }
        return shape.Frame == renderFrame ? shape : null;
    }

    private unsafe bool LayShaftShape(ShaftShape shape) {
        shape.Count = 0;
        var cloud = shape.Cloud;
        var chain = shape.Chain;
        if(cloud == null || chain < 0 || chain >= cloud.ChainLength.Length || !(cloud.ChainLength[chain] > 0)) return false;
        var rings = ShaftRingsOf(cloud, chain);
        var count = rings.Radius.Length;
        if(count < 2 || rings.Profile.Length != count * ShapeSectors) return false;
        var pose = Pose(shape.Actor, out _);
        if(pose == null) return false;
        var body = BodyFor(shape.Actor);
        var toMine = Quaternion.Inverse(shape.RootTurn);
        Vector3 Mine(Vector3 targetModel) =>
            Vector3.Transform(shape.TAt + Vector3.Transform(targetModel * shape.TScale, shape.TTurn) - shape.RootAt, toMine) / shape.RootScale - shape.At;
        var reach = ShapeReach / cloud.ChainLength[chain];
        var first = Math.Clamp((int)MathF.Floor((shape.GripT - reach) / rings.Step), 0, count - 1);
        var last = Math.Clamp((int)MathF.Ceiling((shape.GripT + reach) / rings.Step), 0, count - 1);
        var grip = Math.Clamp((int)MathF.Round(shape.GripT / rings.Step), first, last);
        var stride = (last - first) / ShapeRingsMost + 1;
        // (which way the shaft runs along the hand's tube: its rings in order of h either way)
        var sense = ShaftRingMove(body, pose, cloud, rings, grip, out var gripMoved) &&
                    Vector3.Dot(Mine(Vector3.Transform(rings.Centre[grip] + rings.Axis[grip] * ShapeAxisProbe, gripMoved)) -
                                Mine(Vector3.Transform(rings.Centre[grip], gripMoved)), shape.Z) < 0 ? -1f : 1f;
        // (out from the hand's own ring each way while the shaft keeps going that way along the hand: one bent back on itself,
        // or turned square to the hand, stops there - from the far end inward, a bend behind the hand dropped the rings under it)
        var n = 0;
        var lastH = float.NaN;
        for(var s = grip; s >= first && n < ShapeRingsMost; s -= stride) if(!Lay(s, -sense)) break;
        var back = n;
        lastH = n > 0 ? shape.H[0] : float.NaN;
        for(var s = grip + stride; s <= last && n < ShapeRingsMost; s += stride) if(!Lay(s, sense)) break;
        if(n < 2) return false;
        // (in order of h: the walk back from the hand is the far end first, read backward)
        if(sense > 0) ReverseShapeRings(shape, 0, back);
        else { ReverseShapeRings(shape, 0, n); ReverseShapeRings(shape, n - back, n); }
        shape.Count = n;
        return true;

        // ring s as shape ring n, its h going `way` from the last one laid. False: the shaft's turned back or away there
        bool Lay(int s, float way) {
            if(!ShaftRingMove(body, pose, cloud, rings, s, out var moved)) return true;
            var middle = Mine(Vector3.Transform(rings.Centre[s], moved));
            var (cx, cy, h) = (Vector3.Dot(middle, shape.X), Vector3.Dot(middle, shape.Y), Vector3.Dot(middle, shape.Z));
            if(float.IsFinite(lastH) && !((h - lastH) * way > 1e-4f)) return false;
            // (its outline slid along its own way as drawn to its middle's height on the hand's tube: laid flat along the
            // tube instead, a ring on a bend came out thinner by r(1/cos - cos) and fingers sank into it there)
            var axisWay = SafeNormal(Mine(Vector3.Transform(rings.Centre[s] + rings.Axis[s] * ShapeAxisProbe, moved)) - middle, shape.Z);
            var along = Vector3.Dot(axisWay, shape.Z);
            if(!(along * sense > ShapeSteepest)) return false;
            var across = rings.Across[s];
            var up = Vector3.Cross(rings.Axis[s], across);
            for(var j = 0; j < ShapeSectors; j++) {
                var at = rings.Centre[s] + (across * ShapeCos[j] + up * ShapeSin[j]) * rings.Profile[s * ShapeSectors + j];
                var d = Mine(Vector3.Transform(at, moved)) - middle;
                d -= axisWay * (Vector3.Dot(d, shape.Z) / along);
                var (dx, dy) = (Vector3.Dot(d, shape.X), Vector3.Dot(d, shape.Y));
                shape.Angle[j] = MathF.Atan2(dy, dx);
                shape.Reach[j] = MathF.Sqrt(dx * dx + dy * dy);
            }
            if(!ShapeRing(shape, n)) return true;
            (shape.H[n], shape.Cx[n], shape.Cy[n]) = (h, cx, cy);
            lastH = h;
            n++;
            return true;
        }
    }

    /// <summary>Turns shape rings from..to-1 end for end.</summary>
    private static void ReverseShapeRings(ShaftShape shape, int from, int to) {
        for(int a = from, b = to - 1; a < b; a++, b--) {
            (shape.H[a], shape.H[b]) = (shape.H[b], shape.H[a]);
            (shape.Cx[a], shape.Cx[b]) = (shape.Cx[b], shape.Cx[a]);
            (shape.Cy[a], shape.Cy[b]) = (shape.Cy[b], shape.Cy[a]);
            for(var j = 0; j < ShapeSectors; j++)
                (shape.R[a * ShapeSectors + j], shape.R[b * ShapeSectors + j]) = (shape.R[b * ShapeSectors + j], shape.R[a * ShapeSectors + j]);
        }
    }

    /// <summary>A ring's drawn outline (Angle / Reach, in the order it was laid) as its radius at each way round the hand's
    /// tube. False: it doesn't go once round its middle (folded over, or squashed flat).</summary>
    private static bool ShapeRing(ShaftShape shape, int ring) {
        const float Turn = 2 * MathF.PI;
        var (angle, reach) = (shape.Angle, shape.Reach);
        // (laid round the other way - a Customize+ mirror, or the ring's own ways turned over: read it backward)
        var total = 0f;
        for(var j = 0; j < ShapeSectors; j++) {
            var d = angle[(j + 1) % ShapeSectors] - angle[j];
            total += d > MathF.PI ? d - Turn : d < -MathF.PI ? d + Turn : d;
        }
        if(MathF.Abs(MathF.Abs(total) - Turn) > 0.5f) return false;
        if(total < 0) { Array.Reverse(angle, 0, ShapeSectors); Array.Reverse(reach, 0, ShapeSectors); }
        // (each way after the one before, once round)
        for(var j = 1; j < ShapeSectors; j++) {
            var d = angle[j] - angle[j - 1];
            while(d < 0) d += Turn;
            if(!(d < MathF.PI)) return false;
            angle[j] = angle[j - 1] + d;
        }
        if(!(angle[ShapeSectors - 1] - angle[0] < Turn)) return false;
        (angle[ShapeSectors], reach[ShapeSectors]) = (angle[0] + Turn, reach[0]);
        // (at each of the tube's even ways round, from where the outline starts)
        const float Step = Turn / ShapeSectors;
        var start = (int)MathF.Ceiling(angle[0] / Step);
        var k = 0;
        var row = ring * ShapeSectors;
        for(var m = 0; m < ShapeSectors; m++) {
            var want = (start + m) * Step;
            while(k < ShapeSectors - 1 && angle[k + 1] <= want) k++;
            var span = angle[k + 1] - angle[k];
            var f = span > 1e-6f ? Math.Clamp((want - angle[k]) / span, 0f, 1f) : 0f;
            shape.R[row + ((start + m) % ShapeSectors + ShapeSectors) % ShapeSectors] = reach[k] + (reach[k + 1] - reach[k]) * f;
        }
        return true;
    }

    /// <summary>Which two rings a point's between along the hand's tube (and how far from the first), clamped at the ends.</summary>
    private static int ShapeRingAt(ShaftShape shape, float h, out float f) {
        var n = shape.Count;
        if(h <= shape.H[0]) { f = 0; return 0; }
        if(h >= shape.H[n - 1]) { f = 1; return n - 2; }
        int lo = 0, hi = n - 1;
        while(hi - lo > 1) { var mid = (lo + hi) >> 1; if(shape.H[mid] <= h) lo = mid; else hi = mid; }
        f = (h - shape.H[lo]) / (shape.H[lo + 1] - shape.H[lo]);
        return lo;
    }

    /// <summary>The shaft's radius there (rings k and k + 1, f between them) the way (dx, dy) points off its middle.</summary>
    private static float ShapeRadius(ShaftShape shape, int k, float f, float dx, float dy) {
        var u = MathF.Atan2(dy, dx) * (ShapeSectors / (2 * MathF.PI));
        if(u < 0) u += ShapeSectors;
        var i = (int)u;
        var w = u - i;
        i %= ShapeSectors;
        var j = (i + 1) % ShapeSectors;
        var (a, b) = (k * ShapeSectors, (k + 1) * ShapeSectors);
        var ra = shape.R[a + i] + (shape.R[a + j] - shape.R[a + i]) * w;
        var rb = shape.R[b + i] + (shape.R[b + j] - shape.R[b + i]) * w;
        return ra + (rb - ra) * f;
    }

    /// <summary>How far a point (your model space) is off the shaft's skin, square out from its middle line (negative: in it).</summary>
    private static float ShapeGap(ShaftShape shape, Vector3 point) {
        var off = point - shape.At;
        var k = ShapeRingAt(shape, Vector3.Dot(off, shape.Z), out var f);
        var dx = Vector3.Dot(off, shape.X) - (shape.Cx[k] + (shape.Cx[k + 1] - shape.Cx[k]) * f);
        var dy = Vector3.Dot(off, shape.Y) - (shape.Cy[k] + (shape.Cy[k + 1] - shape.Cy[k]) * f);
        return MathF.Sqrt(dx * dx + dy * dy) - ShapeRadius(shape, k, f, dx, dy);
    }

    /// <summary>A point's gap to what the hand being wrapped holds: its shaft's own shape, else the round tube.</summary>
    private float TubeGap(Vector3 point) => LaidShape(tubeShape) is { } shape ? ShapeGap(shape, point) : TubeDistance(point) - tubeRadius;

    private const int ShapeProbes = 5;
    private const float ShapeProbeStep = 0.02f;   // (m: the probes 4 cm either side of the grip - under the outer fingers)

    /// <summary>The shape under the hand, for telling it's changed: at a few places along it, its middle off the hand's tube
    /// and its radius toward the palm, away from it and either way round - in the palm's own frame (outward / round), so the
    /// shaft turning with the hand on it is no change. `scale`: your model units to metres.</summary>
    private static void ShapeSignature(ShaftShape shape, Vector3 outward, Vector3 round, float scale, float[] sig) {
        var (ox, oy) = (Vector3.Dot(outward, shape.X), Vector3.Dot(outward, shape.Y));
        var (rx, ry) = (Vector3.Dot(round, shape.X), Vector3.Dot(round, shape.Y));
        for(var p = 0; p < ShapeProbes; p++) {
            var h = (p - ShapeProbes / 2) * ShapeProbeStep / MathF.Max(scale, 0.01f);
            var k = ShapeRingAt(shape, h, out var f);
            var cx = shape.Cx[k] + (shape.Cx[k + 1] - shape.Cx[k]) * f;
            var cy = shape.Cy[k] + (shape.Cy[k + 1] - shape.Cy[k]) * f;
            var o = p * 6;
            (sig[o], sig[o + 1]) = (cx * ox + cy * oy, cx * rx + cy * ry);
            (sig[o + 2], sig[o + 3]) = (ShapeRadius(shape, k, f, ox, oy), ShapeRadius(shape, k, f, -ox, -oy));
            (sig[o + 4], sig[o + 5]) = (ShapeRadius(shape, k, f, rx, ry), ShapeRadius(shape, k, f, -rx, -ry));
        }
    }
}
