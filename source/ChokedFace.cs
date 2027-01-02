using System;
using System.Numerics;
using Ape.Holding;
using HoldRig = Ape.Holding.Rig;
using Bone = Ape.Holding.Bone;

namespace GrabbySlappy;

/// <summary>The face of somebody whose throat is squeezed: worried, then fighting for air, then nearly gone, and gasping once it's over.</summary>
internal sealed class ChokedFace {
    private Bone[] local = [];   // (each bone as told from its parent)

    /// <param name="face">The face's own skeleton, posed in its own space.</param>
    /// <param name="relief">1 right after being let go, 0 when all is well again.</param>
    internal void Pose(HoldRig face, in Moment now, float relief) {
        var (hold, need) = (now.Hold, 1 - now.Air);
        if(hold <= 0 && relief <= 0) return;
        var bones = face.Skeleton;
        if(local.Length != face.Now.Length) local = new Bone[face.Now.Length];
        for(var i = 0; i < local.Length; i++) local[i] = bones.Parents[i] is >= 0 and var p && p < i ? face.Now[i].From(face.Now[p]) : face.Now[i];
        var gone = Math.Clamp((need - 0.6f) / 0.4f, 0, 1) * hold * (1 - now.Fight);
        var strain = hold * Math.Clamp((now.Squeeze * 0.55f) + (now.Fight * 0.45f), 0, 0.9f) * (1 - (0.8f * gone));
        var open = Mouth(now, relief);
        var worried = hold * (1 - strain) * (1 - gone) * 0.8f;
        Add(bones, FacePoses.FaceWorried, worried, null);
        // (the eyes of one and the mouth of another: two mouths at once would tear it)
        Add(bones, FacePoses.FaceWince, strain, false);
        Add(bones, FacePoses.FaceRelaxed, gone, false);
        // (teeth together between two gulps, and only as far as the mouth isn't open)
        Add(bones, FacePoses.FaceWince, strain * 0.8f * (1 - Math.Min(1, open * 1.6f)), true);
        Add(bones, FacePoses.FaceGasp, open * (1 - (0.2f * worried)), true);
        Add(bones, FacePoses.FaceBlink, Lids(now), false, true);
        for(var i = 0; i < local.Length; i++) face.Now[i] = bones.Parents[i] is >= 0 and var p && p < i ? face.Now[p].Put(local[i]) : local[i];
    }

    /// <summary>On top of how the game has the face, so that blinking, talking and the face's own shape stay.</summary>
    /// <param name="mouth">Only the mouth's bones, or only the others. Null: all.</param>
    private void Add(Skeleton bones, FacePoses.FaceDelta[] pose, float amount, bool? mouth, bool fromRest = false) {
        if(amount < 0.005f) return;
        foreach(var d in pose) {
            if(bones[d.Bone] is not (> 0 and var i) || mouth is { } only && IsMouth(d.Bone) != only) continue;
            if(fromRest) local[i] = HoldRig.Mix(local[i], bones.Rest[i], amount);
            local[i] = new(local[i].At + (d.Move * amount), Quaternion.Normalize(local[i].Turn * Quaternion.Slerp(Quaternion.Identity, d.Turn, amount)), local[i].Size * Vector3.Lerp(Vector3.One, d.Size, amount));
        }
    }

    /// <summary>
    /// How far the mouth is open. Held: gulps for air that does not come, no two alike, quicker and wider the less there is, and
    /// feeble at the very end. Let go of: panting, deep at first.
    /// </summary>
    private static float Mouth(in Moment now, float relief)
    {
        var need = 1 - now.Air;
        // Two rhythms, one going over into the other: one that got quicker would skip about.
        var gulps = Gulp(now.Time, 1.7, 0.22f) + ((Gulp(now.Time + 0.4, 0.95, 0.28f) - Gulp(now.Time, 1.7, 0.22f)) * Slow((need - 0.25f) / 0.4f));
        var weak = 1 - (0.55f * Slow((need - 0.78f) / 0.22f));
        var shiver = 0.035f * need * (float)Math.Sin(now.Time * 31) * gulps;
        var held = now.Hold * (0.06f + (0.2f * need) + shiver + (gulps * weak * Math.Min(0.72f, 0.3f + (0.5f * need) + (0.15f * now.Fight))));
        var pant = 0.5f - (0.5f * (float)Math.Cos(now.Time * Math.Tau / 0.85));
        var after = (1 - now.Hold) * Math.Min(1, relief * 1.4f) * (0.12f + (0.75f * pant * (0.35f + (0.65f * relief))));
        return Math.Clamp(Math.Max(held, after), 0, 1);
    }

    /// <summary>Open quickly, wait for air, shut slowly; and nothing for the rest of the time.</summary>
    /// <param name="every">Seconds from one to the next.</param>
    /// <param name="rise">What part of that it takes to open.</param>
    private static float Gulp(double time, double every, float rise)
    {
        var turn = Math.Floor(time / every);
        var t = (float)((time / every) - turn);
        var size = 0.62f + (0.38f * (float)Math.Abs(Math.Sin((turn * 12.9898) + 1)));
        return size * Slow(t / rise) * (1 - Slow((t - rise - 0.18f) / 0.45f));
    }

    private static float Slow(float t) => Math.Clamp(t, 0, 1) is var x ? x * x * (3 - (2 * x)) : 0;


    /// <summary>
    /// How far the eyes have fallen shut: slowly over the second half of the breath, dragged open again now and then, and by a
    /// struggle. Much like Slappy's sleepiest face, only led by the breath.
    /// </summary>
    private static float Lids(in Moment now)
    {
        var heavy = Math.Clamp((0.55f - now.Air) / 0.5f, 0, 1);
        heavy = heavy * heavy * (3 - (2 * heavy));
        var drag = MathF.Pow(0.5f + (0.5f * MathF.Sin((float)(now.Time * 1.3))), 3) * (1 - (heavy * 0.6f));
        return now.Hold * heavy * 0.94f * (1 - (0.4f * drag)) * (1 - (0.35f * now.Fight));
    }

    private static bool IsMouth(string bone) =>
        bone.Contains("lip", StringComparison.Ordinal) || bone.Contains("ago", StringComparison.Ordinal) || bone.Contains("bero", StringComparison.Ordinal) || bone.Contains("hagukiup", StringComparison.Ordinal) || bone.Contains("hagukidn", StringComparison.Ordinal);
}
