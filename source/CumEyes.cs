using System;
using System.Collections.Generic;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;

namespace GrabbySlappy;

// Cum on an eye: a blob or a rope landing on (or right by) one of someone's eyes shuts that eye - only that one - with a
// wince as it lands; near it, a squint. It stays shut as long as what's there stays (cleaned off, or left behind in a zone -
// CumZones.cs: it opens again); when it doesn't stay, it opens as it fades. The game's own blink lids, one side's half of them.
internal sealed class CumEyes(Func<Settings> settings, GameLids lids) {
    internal event Action<nint>? Touched;
    internal event Action<nint, int>? EyeHit;

    private sealed class EyeCover {
        public readonly float[] Want = new float[2];    // (how shut it should be: 1 shut, less a squint - left, right)
        public readonly float[] Shown = new float[2];   // (as it is now - eased)
        public readonly double[] HitAt = { -10, -10 };  // (when it was hit last: the wince)
        public double Until = double.MaxValue;          // (open again from then - not staying)
    }

    private readonly Dictionary<nint, EyeCover> eyeCovers = ByAddress.Map<EyeCover>();

    internal readonly record struct Eyes(float Left, float Right, double LeftAt, double RightAt, double Until);

    internal Eyes? EyesShut(nint actor) => eyeCovers.TryGetValue(actor, out var c)
        ? new Eyes(c.Want[0], c.Want[1], c.HitAt[0], c.HitAt[1], c.Until) : null;

    /// <summary>(The bone update) something of the cum landed on someone's skin here: an eye there shut, or squinting.
    /// <paramref name="measured"/>: met on their measured surface - the eyes taken as that has the face.</summary>
    internal void CumEyeHit(nint actor, Vector3 at, bool measured) {
        Touched?.Invoke(actor);   // (a pair's: something's on them again - CumKeepSync.cs)
        if(!settings().CumEyeClose || actor == 0 || DrawnLalafell(actor)) return;
        if(!Root(actor, out var rootAt, out var rootTurn, out var rootSize)) return;
        var size = MathF.Max(rootSize.Y, 0.3f);
        var now = clock.Elapsed.TotalSeconds;
        for(var side = 0; side < 2; side++) {
            if(!EyeAt(actor, side, rootAt, rootTurn, rootSize, measured, out var eye)) continue;
            var far = Vector3.Distance(eye, at) / size;
            // (right on it: shut; a little off: a squint, less the further - past 3.5 cm nothing)
            var shut = far < 0.016f ? 1f : far < 0.035f ? 0.75f * (1f - (far - 0.016f) / 0.019f) + 0.25f : 0f;
            if(shut <= 0f) continue;
            if(!eyeCovers.TryGetValue(actor, out var c)) {
                if(eyeCovers.Count > 32) return;
                eyeCovers[actor] = c = new EyeCover();
            }
            c.Want[side] = MathF.Max(c.Want[side], shut);
            c.HitAt[side] = now;
            EyeHit?.Invoke(actor, side);   // (a pair's, cleaned off here before: shut again - CumKeepSync.cs)
            // (staying: shut till it's cleaned off; not: as long as the piece lies there)
            c.Until = CumStays ? double.MaxValue : now + 9;
        }
    }

    /// <summary>Where one of their eyes is (world): the face's eye bone, in the body's space, out to the world.</summary>
    private unsafe bool EyeAt(nint actor, int side, Vector3 rootAt, Quaternion rootTurn, Vector3 rootSize, bool measured, out Vector3 at) {
        at = default;
        var pose = FacePose(actor);
        if(pose == null) return false;
        var index = FaceBone(pose, EyeBones[side]);
        if(!PeekModel(pose, index, out var t)) return false;
        if(measured) t = PovUnhidden(pose, index, t);   // (as HungShift has the face)
        var eye = new Vector3(t.Translation.X, t.Translation.Y, t.Translation.Z);
        var body = Pose(actor, out _);
        if(measured && body != null) eye = Vector3.Transform(eye, HungShift(BodyFor(actor), body, pose));
        at = rootAt + Vector3.Transform(eye * rootSize, rootTurn);
        return float.IsFinite(at.X + at.Y + at.Z);
    }

    /// <summary>Everyone's covered eyes cleared (cleaned up, a new zone) - or just this one's.</summary>
    internal void ClearCumEyes(nint only = 0) {
        if(only == 0) { foreach(var c in eyeCovers.Values) c.Until = 0; return; }
        if(eyeCovers.TryGetValue(only, out var mine)) mine.Until = 0;
    }

    /// <summary>In another zone with what shut them: as shut as before, or as they've been hit there since.</summary>
    internal void StillShut(nint actor, in Eyes was) {
        if(!eyeCovers.TryGetValue(actor, out var c) || c.Until <= 0) eyeCovers[actor] = c = new EyeCover();
        Side(0, was.Left, was.LeftAt);
        Side(1, was.Right, was.RightAt);
        c.Until = double.MaxValue;

        void Side(int side, float shut, double at) {
            if(shut <= 0) return;
            (c.Want[side], c.Shown[side], c.HitAt[side]) = (MathF.Max(c.Want[side], shut), MathF.Max(c.Shown[side], shut), Math.Max(c.HitAt[side], at));
        }
    }

    /// <summary>A pair's eyes, as shut as theirs are by it on their own screen (as far as Cum on an eye lets them here).</summary>
    internal void KeptSyncEyes(nint actor, float left, float right) {
        if(left <= 0 && right <= 0) { ClearCumEyes(actor); return; }
        if(!settings().CumEyeClose) return;
        if(!eyeCovers.TryGetValue(actor, out var c)) {
            if(eyeCovers.Count > 32) return;
            eyeCovers[actor] = c = new EyeCover();
        }
        c.Want[0] = left;
        c.Want[1] = right;
        c.Until = double.MaxValue;
    }

    /// <summary>(The bone update, last of the faces) each covered eye shut as far as it should be - eased shut fast, opened
    /// slowly; a wince as it's hit.</summary>
    internal unsafe void ApplyCumEyes() {
        if(eyeCovers.Count == 0) return;
        var now = clock.Elapsed.TotalSeconds;
        var dt = Math.Clamp(lastDt, 0.001f, 0.05f);
        List<nint>? gone = null;
        foreach(var (actor, c) in eyeCovers) {
            if(!Presence.Has(actor) || !settings().Enabled) { (gone ??= new()).Add(actor); continue; }
            var open = now > c.Until || !settings().CumEyeClose;
            // (drawn as a Lalafell now: open at once - shut again once they aren't, if it still should be)
            if(KeptLeftOut(actor)) { c.Shown[0] = c.Shown[1] = 0f; if(open) (gone ??= new()).Add(actor); continue; }
            var any = false;
            for(var side = 0; side < 2; side++) {
                if(open) c.Want[side] = 0f;
                var want = c.Want[side];
                // (the wince: squeezed shut a moment as it lands, whatever it settles to)
                var since = now - c.HitAt[side];
                if(!open && since < 0.45) want = MathF.Max(want, since < 0.08 ? 1f : 1f - (float)((since - 0.08) / 0.37) * (1f - want));
                var tau = want > c.Shown[side] ? 0.04f : 0.6f;
                c.Shown[side] += (want - c.Shown[side]) * (1f - MathF.Exp(-dt / tau));
                any |= c.Shown[side] > 0.002f || want > 0f;
            }
            if(!any) { (gone ??= new()).Add(actor); continue; }
            var face = FarFromCamera(actor) ? null : FacePose(actor);
            if(face != null) { Pose(actor, out var skeleton); ShutEyes(face, skeleton, c.Shown); }
        }
        if(gone != null) foreach(var a in gone) eyeCovers.Remove(a);
    }

    // (made when first needed: a static here can be set up before the blink it's made from - the plugin failed to load)
    private static FaceDelta[][]? blinkSide;
    private static FaceDelta[][] BlinkSide => blinkSide ??= new[] {
        Array.FindAll(FaceBlink, d => d.Bone.EndsWith("_l", StringComparison.Ordinal)),
        Array.FindAll(FaceBlink, d => d.Bone.EndsWith("_r", StringComparison.Ordinal)),
    };

    /// <summary>One face's lids, each side by its own amount, blended toward the blink (on what the game and the faces have
    /// them doing), as that face shuts them; the bones hung on them moved along.</summary>
    private unsafe void ShutEyes(hkaPose* pose, Skeleton* skeleton, float[] amount) {
        if(pose->Skeleton == null) return;
        var count = Math.Min(Math.Min(pose->Skeleton->Bones.Length, pose->ModelPose.Length), pose->Skeleton->ReferencePose.Length);
        if(count <= 0 || count > 1024) return;
        var parents = pose->Skeleton->ParentIndices;
        var names = FaceBoneIndex(pose);
        using var lentLocal = Spare.Array(count, out (Vector3 At, Quaternion Turn, Vector3 Size)[] local);
        using var lentGame = Spare.Array(count, out hkQsTransformf[] game);
        for(var i = 0; i < count; i++) game[i] = pose->ModelPose[i];
        for(var i = 0; i < count; i++) {
            int p = parents[i];
            local[i] = p >= 0 && p < i ? Relative(game[p], game[i]) : (ToVector(game[i].Translation), TurnOf(game[i]), ToVector(game[i].Scale));
        }
        using var lentTouched = Spare.Array(count, out bool[] touched);
        for(var side = 0; side < 2; side++) {
            var weight = Math.Clamp(amount[side], 0f, 1f);
            if(weight <= 0.002f) continue;
            foreach(var d in BlinkSide[side]) {
                if(!names.TryGetValue(d.Bone, out var i) || i >= count || parents[i] < 0 || parents[i] >= i) continue;
                var rest = pose->Skeleton->ReferencePose[i];
                var restTurn = TurnOf(rest);
                var wanted = (ToVector(rest.Translation) + d.Move, Quaternion.Normalize(restTurn * d.Turn), ToVector(rest.Scale) * d.Size);
                local[i] = (Vector3.Lerp(local[i].At, wanted.Item1, weight), Quaternion.Slerp(local[i].Turn, wanted.Item2, weight), Vector3.Lerp(local[i].Size, wanted.Item3, weight));
                touched[i] = true;
            }
        }
        var eyes = EyeBonesIn(pose->Skeleton);
        if(eyes.Left >= 0 && eyes.Right >= 0) lids.Drive(skeleton, pose, local, (local[eyes.Left].Turn, local[eyes.Right].Turn), MathF.Max(amount[0], amount[1]));
        // (back to the body's space - only the lids and what hangs on them written)
        using var lentResult = Spare.Array(count, out hkQsTransformf[] result);
        using var lentMoved = Spare.Array(count, out bool[] moved);
        for(var i = 0; i < count; i++) {
            int p = parents[i];
            moved[i] = touched[i] || (p >= 0 && p < i && moved[p]);
            result[i] = moved[i] && p >= 0 && p < i ? Compose(result[p], local[i]) : game[i];
        }
        for(var i = 0; i < count; i++) if(moved[i]) pose->ModelPose[i] = result[i];
    }
}
