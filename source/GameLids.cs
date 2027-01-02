using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Container.Array;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;

namespace GrabbySlappy;

// In the game the lids go with the eyes and the blink. Each face has a driver of its own (the .kdb beside its skeleton) that takes both off the pose and
// turns the lids to them, right after the animation - before anything of ours. So eyes that we turned down stared, and a face we put on had one Miqo'te's lids,
// that shut nobody else's eyes. The same driver is asked again here, on a copy of the pose: all it goes by is the pose it's handed, and nothing of the game's
// is written.
/// <summary>The lids as the game's own driver for that face has them, once we've changed the face or turned its eyes.</summary>
internal sealed unsafe class GameLids {
    private const string Signature = "40 55 53 57 41 56 48 8D 6C 24 ?? 48 81 EC ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 45 ?? 4C 8B F1 48 89 55 ?? 48 8B CA";
    private const int Most = 256;                       // (a face's bones: some ninety)
    // (where things are in the game's: a part's driver in the character's, its one graph in that. As the game goes through them itself)
    private const int Parts = 5, FirstPart = 0x20, PartSize = 0x18, PartDriver = 8, PartOnAll = 0x10;
    private const int DriverOn = 4, DriverGraphs = 8, DriverGraph = 0x10, DriverRuns = 0x40;
    private const int GraphBones = 0x40, GraphOn = 0x50;
    private delegate* unmanaged<byte*, hkaPose*, void> work;   // (a graph worked out on a pose: into its bones' own space)
    private volatile bool looked;

    /// <summary>The whole game gone through: as we load, beside the frames (Warm.cs).</summary>
    internal void Find() {
        if(looked) return;
        try { work = (delegate* unmanaged<byte*, hkaPose*, void>)Scanner.ScanText(Signature); }
        catch(Exception ex) { Log.Warning($"[face] the game's own lids weren't found - they stay as they are when the eyes are turned, and some faces don't shut them all the way ({ex})"); }
        looked = true;
    }

    /// <summary>(Right after its eyes were turned) a face's lids brought after them, on the pose itself.</summary>
    internal void Bring(Skeleton* skeleton, hkaPose* face) {
        var parents = face->Skeleton->ParentIndices;
        var count = parents.Length;
        var (_, left, right) = EyeBonesIn(face->Skeleton);
        if(count > Most || face->ModelPose.Length < count || left < 0 || right < 0) return;
        using var lentBones = Spare.Array(count, out (Vector3 At, Quaternion Turn, Vector3 Size)[] bones);
        for(var i = 0; i < count; i++) {
            int on = parents[i];
            var its = face->ModelPose[i];
            bones[i] = on >= 0 && on < i ? Relative(face->ModelPose[on], its) : (ToVector(its.Translation), TurnOf(its), ToVector(its.Scale));
        }
        using var lentMoved = Spare.Array(count, out bool[] moved);
        Drive(skeleton, face, bones, (bones[left].Turn, bones[right].Turn), 1, moved);
        for(var i = 0; i < count; i++) {
            int on = parents[i];
            if(on < 0 || on >= i || !(moved[i] |= moved[on])) continue;
            var bone = BoneAt(face, i, hkaPose.PropagateOrNot.DontPropagate);
            if(bone == null) continue;
            *bone = Compose(face->ModelPose[on], bones[i]);
            leashFaceWritten.TryGetValue(face, i, out var was);
            leashFaceWritten[face, i] = was.Again(*bone);   // (so a frozen face isn't turned again on top next frame)
        }
    }

    /// <summary>A face's lids as its driver has them: shut as far as the blink's own bone is, by where the eyes look. An expression has turns for them too, but they're a
    /// Miqo'te's: 31 degrees shut her upper lid, a Midlander woman's needs 45, a Lalafell's 19. No driver: they stay as they are.</summary>
    /// <param name="bones">The face, each bone against the one it hangs on.</param>
    /// <param name="eyes">Where they look, as far as the lids go by it.</param>
    /// <param name="ours">How much of the face is ours. From a quarter on the lids are all the driver's: less, and they're on their way there, so nothing jumps as a
    /// face comes on or goes.</param>
    /// <param name="moved">Which ones it changed.</param>
    internal void Drive(Skeleton* skeleton, hkaPose* face, (Vector3 At, Quaternion Turn, Vector3 Size)[] bones, (Quaternion Left, Quaternion Right) eyes, float ours, bool[]? moved = null) {
        Find();
        var count = bones.Length;
        var share = MathF.Min(ours * 4, 1);
        if(work == null || share <= .001f || count > Most || face->LocalPose.Length < count || GraphOf(skeleton, face, count) is var graph && graph == null) return;
        var (_, left, right) = EyeBonesIn(face->Skeleton);
        var driven = stackalloc hkQsTransformf[count * 2];
        if(((nint)driven & 15) != 0) return;   // (the game's sums want them on sixteens. The stack always has been: never handed over if it isn't)
        var model = driven + count;
        var flags = stackalloc uint[count];
        for(var i = 0; i < count; i++) {
            int on = face->Skeleton->ParentIndices[i];
            var turn = i == left ? eyes.Left : i == right ? eyes.Right : bones[i].Turn;
            driven[i] = Laid(face->LocalPose[i], bones[i], turn);
            model[i] = on >= 0 && on < i ? Compose(model[on], (bones[i].At, turn, bones[i].Size)) : driven[i];
        }
        Work(graph, face->Skeleton, driven, model, flags, count);
        for(var i = 0; i < count; i++) {
            if(i == left || i == right) continue;
            var (at, turn) = (ToVector(driven[i].Translation), TurnOf(driven[i]));
            if(!Apart(bones[i].Turn, turn) && (at - bones[i].At).LengthSquared() < 1e-12f || !float.IsFinite(turn.LengthSquared() + at.LengthSquared())) continue;
            bones[i] = (Vector3.Lerp(bones[i].At, at, share), Quaternion.Slerp(bones[i].Turn, turn, share), bones[i].Size);
            if(moved != null) moved[i] = true;
        }
    }

    private static bool Apart(Quaternion a, Quaternion b) {
        var by = b * Quaternion.Conjugate(a);
        return by.X * by.X + by.Y * by.Y + by.Z * by.Z > 1e-9f;   // (some hundredths of a degree)
    }

    /// <summary>A bone as the game keeps it - begun from its own: there are numbers in it beside ours.</summary>
    private static hkQsTransformf Laid(hkQsTransformf its, in (Vector3 At, Quaternion Turn, Vector3 Size) bone, Quaternion turn) {
        (its.Translation.X, its.Translation.Y, its.Translation.Z) = (bone.At.X, bone.At.Y, bone.At.Z);
        (its.Rotation.X, its.Rotation.Y, its.Rotation.Z, its.Rotation.W) = (turn.X, turn.Y, turn.Z, turn.W);
        (its.Scale.X, its.Scale.Y, its.Scale.Z) = (bone.Size.X, bone.Size.Y, bone.Size.Z);
        return its;
    }

    /// <summary>The graph run on a pose of ours: what comes of it is in <paramref name="local"/>, <paramref name="model"/> is only looked at.</summary>
    private void Work(byte* graph, hkaSkeleton* skeleton, hkQsTransformf* local, hkQsTransformf* model, uint* flags, int count) {
        for(var i = 0; i < count; i++) flags[i] = 0;
        hkaPose copy = new() {
            Skeleton = skeleton, LocalPose = Lent(local, count), ModelPose = Lent(model, count), BoneFlags = Lent(flags, count), FloatSlotValues = Lent<float>(null, 0),
            ModelInSync = 1, LocalInSync = 1,
        };
        work(graph, &copy);
    }

    /// <summary>Room of ours as the game keeps its lists: not its to free.</summary>
    private static hkArray<T> Lent<T>(T* at, int count) where T : unmanaged => new() { Data = at, Length = count, CapacityAndFlags = count | unchecked((int)0x80000000) };

    /// <summary>What drives this face. Null: nothing does - or it isn't as it should be, and it's let alone.</summary>
    private static byte* GraphOf(Skeleton* skeleton, hkaPose* face, int bones) {
        if(skeleton == null || skeleton->Owner == null || skeleton->PartialSkeletons == null) return null;
        var all = skeleton->Owner->BoneKineDriverModule;
        if(all == null || all->Skeleton != skeleton) return null;
        for(var p = 1; p < Math.Min((int)skeleton->PartialSkeletonCount, Parts); p++) {
            if(skeleton->PartialSkeletons[p].GetHavokPose(0) != face) continue;
            var part = (byte*)all + FirstPart + p * PartSize;
            var driver = *(byte**)(part + PartDriver);
            // (one that goes by bones of the body too is worked out on a skeleton made of both: no face's does, and this isn't that)
            if(driver == null || part[PartOnAll] != 0 || driver[DriverOn] == 0 || driver[DriverRuns] == 0 || *(int*)(driver + DriverGraphs) != 1) return null;
            var graph = *(byte**)(driver + DriverGraph);
            return graph != null && *(nint*)graph != 0 && graph[GraphOn] != 0 && *(int*)(graph + GraphBones) == bones ? graph : null;
        }
        return null;
    }
}
