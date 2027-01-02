using System;
using System.Numerics;
using Ape.Holding;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;
using Bone = Ape.Holding.Bone;
using HoldRig = Ape.Holding.Rig;
using HoldSkeleton = Ape.Holding.Skeleton;

namespace GrabbySlappy;

/// <summary>One skeleton posed whole from how the game has it, frame after frame: read into APE's rig, changed there, written back.</summary>
/// <remarks>The game doesn't pose everybody anew in each frame. What was written is kept, and how it was drawn in the end, with what came after it
/// (our own later steps, Customize+): a pose that's still that isn't taken for the game's and changed a second time.</remarks>
internal sealed unsafe class HeldBody {
    private const float Least = .05f;   // (a body smaller than this isn't posed)
    private const float Comes = .6f;    // (seconds)
    private const float Gone = 1e-4f;   // (a size no smaller than this)
    private readonly nint skeleton;
    private readonly hkQsTransformf[] game, wrote, drawn, sound;
    private bool any, seen, had;
    private Bone[]? from;      // (it comes from there: how we had them last, before this)
    private float come = 1;

    private HeldBody(hkaSkeleton* from) {
        skeleton = (nint)from;
        var count = from->Bones.Length;
        var (names, parents, rest) = (new string[count], new int[count], new Bone[count]);
        for(var i = 0; i < count; i++) (names[i], parents[i], rest[i]) = (from->Bones[i].Name.String ?? "", from->ParentIndices[i], Of(from->ReferencePose[i]));
        Rig = new(new HoldSkeleton(names, parents, rest));
        (game, wrote, drawn, sound) = (new hkQsTransformf[count], new hkQsTransformf[count], new hkQsTransformf[count], new hkQsTransformf[count]);
    }

    internal HoldRig Rig { get; }
    /// <summary>It hangs on this bone of the body. (Not the body itself.)</summary>
    internal int HangsOn { get; private set; } = -1;
    internal bool IsFace => Rig.Skeleton["j_f_ago"] >= 0 || Rig.Skeleton["j_f_dlip_01_l"] >= 0 || Rig.Skeleton["j_ago"] >= 0;

    /// <summary>How the game had a bone before anything was done to it.</summary>
    internal Bone Was(int bone) => Of(game[bone]);

    /// <summary>It begins: whatever we had them in last frame - crouched to a grab, turned to it - they come out of smoothly, and aren't stood up at once.</summary>
    internal void Begin(Body last) {
        (from, come) = (null, 1);
        if(last.Pre is not { } pre || pre.Length != game.Length || renderFrame - last.PreFrame > 2) return;
        var all = new Bone[pre.Length];
        for(var i = 0; i < all.Length; i++) all[i] = Of(pre[i]);
        (from, come) = (all, 0);
    }

    /// <summary>The pose as it's to be, the way to it over a moment.</summary>
    internal void Come(float dt) {
        if(from == null) return;
        come += dt / Comes;
        if(come >= 1) from = null;
        else Rig.Blend(from, come * come * (3 - 2 * come));
    }

    /// <summary>Where they stand, for the rig. False: they're nowhere now, or too small.</summary>
    internal bool Stand(nint who) {
        if(!Root(who, out var at, out var turn, out var size) || !(size.Y > Least) || !float.IsFinite(at.LengthSquared() + size.LengthSquared())) return false;
        Rig.Stands = new(at, turn, size);
        return true;
    }

    /// <summary>The pose of one of somebody's skeletons, if it can be posed now. 0 is the body.</summary>
    internal static hkaPose* Pose(nint who, int part, out int hangsOn) {
        hangsOn = -1;
        Skeletons.Pose(who, out var all);
        if(all == null || part >= all->PartialSkeletonCount) return null;
        hangsOn = all->PartialSkeletons[part].ConnectedParentBoneIndex;
        var pose = all->PartialSkeletons[part].GetHavokPose(0);
        if(pose == null || pose->Skeleton == null) return null;
        var count = pose->Skeleton->Bones.Length;
        if(count is 0 or > 2048 || pose->ModelPose.Length != count || pose->LocalPose.Length < count || pose->Skeleton->ParentIndices.Length < count || pose->Skeleton->ReferencePose.Length < count) return null;
        // (moved only against their parents so far: whoever comes first in a frame has to ask where they are in the body)
        if(pose->ModelInSync == 0) pose->SyncModelSpace();
        return pose->ModelInSync == 0 ? null : pose;
    }

    /// <summary>The one for this pose: the known one, or a new one when the character has other bones now.</summary>
    internal static HeldBody For(HeldBody? known, hkaPose* pose, int hangsOn) {
        var it = known != null && known.skeleton == (nint)pose->Skeleton && known.game.Length == pose->Skeleton->Bones.Length ? known : new(pose->Skeleton);
        it.HangsOn = hangsOn;
        return it;
    }

    /// <summary>How the game has it. Torn, or a bone is no number: the last good one. False when there's been none.</summary>
    internal bool Read(hkaPose* pose) {
        var good = true;
        for(var i = 0; i < game.Length && good; i++) {
            var now = pose->ModelPose[i];
            if(!any || !(Near(now, wrote[i]) || seen && Near(now, drawn[i]))) game[i] = now;
            Rig.Now[i] = Of(game[i]);
            good = Rig.Now[i].Finite;
        }
        if(good && Rig.Torn() == null) {
            had = true;
            game.CopyTo(sound, 0);
            return true;
        }
        for(var i = 0; had && i < game.Length; i++) {
            game[i] = sound[i];
            Rig.Now[i] = Of(game[i]);
        }
        return had;
    }

    internal bool Write(hkaPose* pose) {
        foreach(var bone in Rig.Now) if(!bone.Finite) return false;
        // (asked for one by one: so the game knows its own, parent by parent, are out of date)
        for(var i = 0; i < wrote.Length; i++) pose->AccessBoneModelSpace(i, hkaPose.PropagateOrNot.DontPropagate);
        for(var i = 0; i < wrote.Length; i++) pose->ModelPose[i] = wrote[i] = To(Rig.Now[i], game[i]);
        (any, seen) = (true, false);
        return true;
    }

    /// <summary>As it was drawn in the end.</summary>
    internal void Drawn(hkaPose* pose) {
        for(var i = 0; i < drawn.Length; i++) drawn[i] = pose->ModelPose[i];
        seen = true;
    }

    private static hkQsTransformf To(in Bone to, hkQsTransformf now) {
        (now.Translation.X, now.Translation.Y, now.Translation.Z) = (to.At.X, to.At.Y, to.At.Z);
        (now.Rotation.X, now.Rotation.Y, now.Rotation.Z, now.Rotation.W) = (to.Turn.X, to.Turn.Y, to.Turn.Z, to.Turn.W);
        (now.Scale.X, now.Scale.Y, now.Scale.Z) = (to.Size.X, to.Size.Y, to.Size.Z);
        return now;
    }

    private static Bone Of(in hkQsTransformf t) {
        var turn = new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W);
        // (some mods make a bone vanish by its size: nothing can be divided by that)
        static float Size(float of) => MathF.Abs(of) < Gone ? Gone : of;
        return new(new(t.Translation.X, t.Translation.Y, t.Translation.Z), turn.LengthSquared() > .01f ? Quaternion.Normalize(turn) : Quaternion.Identity, new(Size(t.Scale.X), Size(t.Scale.Y), Size(t.Scale.Z)));
    }

    private static bool Near(in hkQsTransformf a, in hkQsTransformf b) =>
        MathF.Abs(a.Translation.X - b.Translation.X) < 2e-4f && MathF.Abs(a.Translation.Y - b.Translation.Y) < 2e-4f && MathF.Abs(a.Translation.Z - b.Translation.Z) < 2e-4f &&
        MathF.Abs(a.Scale.X - b.Scale.X) < 2e-4f && MathF.Abs(a.Scale.Y - b.Scale.Y) < 2e-4f && MathF.Abs(a.Scale.Z - b.Scale.Z) < 2e-4f &&
        MathF.Abs(a.Rotation.X * b.Rotation.X + a.Rotation.Y * b.Rotation.Y + a.Rotation.Z * b.Rotation.Z + a.Rotation.W * b.Rotation.W) > 1 - 3e-6f;
}
