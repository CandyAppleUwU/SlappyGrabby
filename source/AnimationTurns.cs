using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;
using Joint = (int Partial, int Bone, System.Numerics.Quaternion Turn);

namespace GrabbySlappy;

/// <summary>Temporary turns over the animated pose, before hands and physics take it as their starting point.</summary>
internal sealed unsafe class AnimationTurns {
    private readonly Dictionary<int, hkQsTransformf> parents = new();
    private readonly List<Part> parts = new();
    private int used, drawing = -1;

    internal void Left() {
        for(var i = 0; i < used; i++) parts[i].Left();
        if(used != 0) drawing = renderFrame;
    }

    internal bool Rotate(IPlayerCharacter player, Joint[] turns, int count) {
        var body = Pose(player.Address, out var skeleton);
        if(body == null || skeleton->PartialSkeletonCount > 64 || Partial(skeleton, 0) == null || !Valid(skeleton, turns, count)) return false;
        Apply(player.Address, player.ObjectIndex, player.GameObjectId, skeleton, turns, count);
        RecordPre(player.Address);
        Follow(player.Address);
        return true;
    }

    private static hkaPose* Partial(Skeleton* skeleton, int part) {
        if((uint)part >= skeleton->PartialSkeletonCount) return null;
        var pose = skeleton->PartialSkeletons[part].GetHavokPose(0);
        if(pose == null || pose->Skeleton == null) return null;
        var rig = pose->Skeleton;
        var n = rig->Bones.Length;
        if(n is < 1 or > 4096 || rig->Bones.Data == null || rig->ParentIndices.Data == null || rig->ParentIndices.Length != n ||
           rig->ReferencePose.Data == null || rig->ReferencePose.Length != n || pose->ModelPose.Data == null ||
           pose->ModelPose.Length != n || pose->LocalPose.Data == null || pose->LocalPose.Length != n ||
           pose->BoneFlags.Data == null || pose->BoneFlags.Length != n) return null;
        return pose;
    }

    // Refuse the whole batch before the first write. The caller has just resolved these indices on this frame.
    private static bool Valid(Skeleton* skeleton, Joint[] turns, int count) {
        if(turns == null || count is < 1 or > 4096 || count > turns.Length) return false;
        // MoveHungSkeletons can visit several attachments sharing a parent. Wait out a partial redraw
        // rather than moving any attachment whose base we couldn't keep.
        if(turns[0].Partial == 0) for(var p = 1; p < skeleton->PartialSkeletonCount; p++)
            if(skeleton->PartialSkeletons[p].GetHavokPose(0) != null && Partial(skeleton, p) == null) return false;
        hkaPose* pose = null;
        var part = -1;
        var bone = -1;
        for(var i = 0; i < count; i++) {
            var next = turns[i];
            if(next.Partial < part || next.Partial == part && next.Bone <= bone ||
               next.Turn.LengthSquared() is not (> 1e-12f and < float.PositiveInfinity)) return false;
            if(part != next.Partial) {
                part = next.Partial;
                pose = Partial(skeleton, part);
            }
            bone = next.Bone;
            if(pose == null || (uint)bone >= pose->ModelPose.Length || pose->Skeleton->ParentIndices[bone] >= bone ||
               part > 0 && skeleton->PartialSkeletons[part].ConnectedBoneIndex == bone && pose->Skeleton->ParentIndices[bone] < 0 ||
               !Read(pose, bone, out var pivot, out var turn) || !float.IsFinite(pivot.LengthSquared()) ||
               turn.LengthSquared() is not (> 1e-12f and < float.PositiveInfinity)) return false;
        }
        return true;
    }

    private void Apply(nint actor, int index, ulong id, Skeleton* skeleton, Joint[] turns, int count) {
        for(var i = 0; i < count;) {
            var partial = turns[i].Partial;
            var pose = Partial(skeleton, partial);
            var part = Remember(index, id, partial, pose);
            var body = part.Body;
            BoneNames(body, pose);
            parents.Clear();
            if(partial == 0) {
                for(var p = 1; p < skeleton->PartialSkeletonCount; p++) {
                    if(Partial(skeleton, p) == null) continue;
                    int parent = skeleton->PartialSkeletons[p].ConnectedParentBoneIndex;
                    if(PeekModel(pose, parent, out var before)) parents[parent] = before;
                }
            }
            do {
                var joint = turns[i++];
                if(!Read(pose, joint.Bone, out var pivot, out var rotation)) continue;
                // RotateSubtree takes a model-space turn. The requested turn is in this joint's own axes.
                var turn = Quaternion.Normalize(rotation * Quaternion.Normalize(joint.Turn) * Quaternion.Inverse(rotation));
                RotateSubtree(body, pose, joint.Bone, pivot, turn, part.Touched);
            } while(i < count && turns[i].Partial == partial);
            if(partial != 0) continue;
            foreach(var parent in parents.Keys)
                if(!part.Touched.Contains(parent)) parents.Remove(parent);
            if(parents.Count == 0) continue;
            for(var p = 1; p < skeleton->PartialSkeletonCount; p++) {
                if(!parents.ContainsKey(skeleton->PartialSkeletons[p].ConnectedParentBoneIndex)) continue;
                var hung = Partial(skeleton, p);
                if(hung == null || hung->ModelInSync == 0) continue;
                var attached = Remember(index, id, p, hung);
                for(var b = 0; b < hung->ModelPose.Length; b++) attached.Touched.Add(b);
            }
            MoveHungSkeletons(actor, pose, parents);
        }
    }

    // Two batches can touch the same bone, e.g. a manual turn and then the hand solver. Keep its first base.
    private Part Remember(int index, ulong id, int partial, hkaPose* pose) {
        for(var i = 0; i < used; i++)
            if(parts[i].Matches(index, id, partial, pose)) return parts[i];
        if(parts.Count == used) parts.Add(new Part());
        var part = parts[used++];
        part.Begin(index, id, partial, pose);
        return part;
    }

    internal void Drawn() {
        // Drawn also runs when the bone list was skipped. Never adopt a later animation as our result.
        if(drawing != renderFrame) return;
        drawing = -1;
        for(var i = 0; i < used; i++) parts[i].Drawn();
    }

    internal void Restore() {
        drawing = -1;
        for(var i = 0; i < used; i++) parts[i].Restore();
        used = 0;
    }

    /// <summary>A frozen pose can still carry our turns, even after the caller has stopped asking for them.</summary>
    private sealed class Part {
        private int index, partial;
        private ulong id;
        private nint identity;
        private Rig? rig;
        private hkQsTransformf[] before = [], left = [], drawn = [];
        private bool noted, recorded;
        internal Body Body { get; } = new();
        internal HashSet<int> Touched { get; } = new();

        internal bool Matches(int who, ulong player, int part, hkaPose* pose) =>
            who == index && id == player && partial == part && identity == (nint)pose && rig == Skeletons.Of(pose);

        internal void Begin(int who, ulong player, int part, hkaPose* pose) {
            (index, id, partial, identity, rig) = (who, player, part, (nint)pose, Skeletons.Of(pose));
            Touched.Clear();
            noted = recorded = false;
            var model = pose->GetSyncedPoseModelSpace();
            if(before.Length != model->Length) {
                before = new hkQsTransformf[model->Length];
                left = new hkQsTransformf[model->Length];
                drawn = new hkQsTransformf[model->Length];
            }
            new ReadOnlySpan<hkQsTransformf>(model->Data, model->Length).CopyTo(before);
        }

        // Reacquire through the current player, draw object and skeleton. Never dereference a remembered address.
        private hkaPose* Current() {
            if(index >= Objects.Length || Objects[index] is not IPlayerCharacter player || player.GameObjectId != id ||
               player.ObjectIndex != index || player.Address == 0 || Pose(player.Address, out var skeleton) == null) return null;
            var pose = Partial(skeleton, partial);
            return pose != null && Matches(index, id, partial, pose) ? pose : null;
        }

        internal void Left() {
            var pose = Current();
            if(pose == null) return;
            foreach(var bone in Touched) left[bone] = pose->ModelPose.Data[bone];
            noted = true;
        }

        internal void Drawn() {
            var pose = Current();
            if(pose == null || pose->ModelInSync == 0) return;
            foreach(var bone in Touched) drawn[bone] = pose->ModelPose.Data[bone];
            recorded = true;
        }

        internal void Restore() {
            if(!noted) return;
            var pose = Current();
            if(pose == null || pose->ModelInSync == 0) return;
            foreach(var bone in Touched) {
                if(!PeekModel(pose, bone, out var current) || !(Near(current, left[bone]) || recorded && Near(current, drawn[bone]))) continue;
                var target = BoneAt(pose, bone, hkaPose.PropagateOrNot.DontPropagate);
                if(target != null) *target = before[bone];
            }
        }
    }
}
