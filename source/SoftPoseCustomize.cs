using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using FFXIVClientStructs.Havok.Animation.Rig;

namespace GrabbySlappy;

public sealed partial class Plugin {
    private const float MaxSoftMove = 0.25f;   // model units
    private sealed record SoftProfile(nint Actor, Vector3[] LocalMoves, long ReadAt);
    private volatile SoftProfile? softProfile;
    private long nextSoftProfileRead;
    private string softProfileStatus = "Checking Customize+...";
    private volatile bool softCustomizeAvailable;
    private readonly List<SoftTransfer> softTransfers = new();   // render thread, this frame only

    private SoftProfile? SoftProfileFor(nint actor) =>
        mainConfig.PenisSoftTransfer && !renderBehind && softProfile is { } p && p.Actor == actor &&
        Environment.TickCount64 - p.ReadAt <= 2000 ? p : null;

    // Keep profile reads on the UI thread.
    private void UpdateSoftProfile() {
        if(!mainConfig.PenisSoftTransfer) {
            softProfile = null;
            if(remotes.Count == 0) {
                softCustomizeAvailable = false;
                nextSoftProfileRead = 0;
                return;
            }
        }
        var now = Environment.TickCount64;
        if(now < nextSoftProfileRead) return;
        nextSoftProfileRead = now + 1000;
        SoftProfile? profile = null;
        var available = false;
        softProfileStatus = "Couldn't read your Customize+ profile.";
        try {
            if(!mainConfig.PenisSoftTransfer && !remotes.Values.Any(p => p.PenisSoftTransfer)) return;
            var api = Interface.GetIpcSubscriber<(int, int)>("CustomizePlus.General.GetApiVersion");
            available = api.HasFunction && api.InvokeFunc().Item1 == 6;
            if(!available || !mainConfig.PenisSoftTransfer) return;
            var me = Client.IsGPosing ? GposeSelfCopy() : Objects.LocalPlayer;
            if(me == null || BodyScaleOf(me.ObjectIndex) is not { } json) return;
            using var doc = JsonDocument.Parse(json);
            if(!doc.RootElement.TryGetProperty("Bones", out var bones) || bones.ValueKind != JsonValueKind.Object) return;
            var moves = new Vector3[ErectBones.Length];
            var hasMoves = false;
            for(var i = 0; i < moves.Length; i++) {
                if(!bones.TryGetProperty(ErectBones[i], out var bone)) continue;
                if(Propagates("PropagateTranslation") || Propagates("PropagateRotation") || Propagates("PropagateScale")) {
                    softProfileStatus = "Spacing is off because this profile moves child bones too.";
                    return;
                }
                var by = Vector("Translation");
                if(by == Vector3.Zero) continue;
                var r = Vector("Rotation") * (MathF.PI / 180f);
                if(!(by.LengthSquared() <= MaxSoftMove * MaxSoftMove) || !float.IsFinite(r.LengthSquared())) return;
                // Customize+ stores yaw in X and pitch in Y.
                moves[i] = Vector3.Transform(by, Quaternion.CreateFromYawPitchRoll(r.X, r.Y, r.Z));
                hasMoves = true;

                bool Propagates(string name) => bone.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
                Vector3 Vector(string name) => bone.TryGetProperty(name, out var value) ? value.Deserialize<Vector3>(DpsPresetJson) : default;
            }
            if(!hasMoves) {
                softProfileStatus = "No custom spacing in this profile.";
                return;
            }
            profile = new SoftProfile(me.Address, moves, now);
            softProfileStatus = "Customize+ spacing active.";
        } catch(Exception) {
            // Customize+ may have unloaded.
        } finally {
            softCustomizeAvailable = available;
            softProfile = profile;
        }
    }

    // Customize+ hides temporary profiles, so measure each pair's shifts during rendering.
    private sealed class SoftPairSample {
        public readonly Vector3[] Before = new Vector3[ErectBones.Length], Moves = new Vector3[ErectBones.Length];
        public readonly Quaternion[] Turns = new Quaternion[ErectBones.Length];
        public bool Captured, Valid;
        public int Frame;
    }

    private sealed class SoftTransfer(nint actor, nint poseAddress, nint skeleton, string? uid) {
        public readonly nint Actor = actor;
        public readonly SoftPairSample? Pair = uid == null ? null : new();
        public Vector3[]? Moves;
        public float Weight;

        public unsafe bool Matches(hkaPose* pose) =>
            pose != null && (nint)pose == poseAddress && (nint)pose->Skeleton == skeleton && pose->ModelInSync != 0;
        public unsafe bool Matches(nint who, hkaPose* pose, string? owner) =>
            Actor == who && uid == owner && Matches(pose);
    }

    private unsafe SoftTransfer? BeginSoftTransfer(nint actor, SoftState state, hkaPose* pose) {
        var local = SoftProfileFor(actor);
        string? uid = null;
        if(local == null) {
            if(!softCustomizeAvailable || renderBehind || MineFor(actor) ||
                StyleFor(actor) is not { PenisSoftTransfer: true, Owner: not 0, Uid.Length: > 0 } pair) {
                state.Transfer = null;
                return null;
            }
            uid = pair.Uid;
        }
        var t = state.Transfer;
        if(t == null || !t.Matches(actor, pose, uid))
            state.Transfer = t = new SoftTransfer(actor, (nint)pose, (nint)pose->Skeleton, uid);
        t.Weight = 0;
        t.Moves = local?.LocalMoves;
        if(t.Pair is { } sample) {
            // Only the previous frame's sample is valid.
            if(sample.Valid && sample.Frame == renderFrame - 1) t.Moves = sample.Moves;
            sample.Valid = sample.Captured = false;
        }
        softTransfers.Add(t);
        return t;
    }

    private static unsafe bool ReadSoftTurns(Body body, hkaPose* pose, Span<Quaternion> turns, Span<Vector3> positions = default) {
        for(var i = 0; i < turns.Length; i++) {
            var index = BoneIndex(body, pose, ErectBones[i]);
            if(index < 0 || index >= pose->LocalPose.Length || index >= pose->ModelPose.Length ||
                !Read(pose, index, out var at, out var turn) ||
                !(turn.LengthSquared() is > 0.99f and < 1.01f)) return false;
            turns[i] = Quaternion.Normalize(turn);
            if(!positions.IsEmpty) positions[i] = at;
        }
        return true;
    }

    // Anchor A, then turn and shorten each difference in offsets with its segment.
    private static bool CarrySoftMoves(ReadOnlySpan<Vector3> local, ReadOnlySpan<Quaternion> before,
        ReadOnlySpan<Quaternion> after, float length, Span<Vector3> result) {
        var previous = Vector3.Transform(local[0], before[0]);
        result[0] = previous;
        for(var i = 1; i < local.Length; i++) {
            var current = Vector3.Transform(local[i], before[i]);
            var bend = after[i - 1] * Quaternion.Conjugate(before[i - 1]);
            result[i] = result[i - 1] + Vector3.Transform(current - previous, bend) * length;
            if(!(result[i].LengthSquared() <= MaxSoftMove * MaxSoftMove)) return false;
            previous = current;
        }
        return true;
    }

    private static unsafe bool TransferSoftSpacing(Body body, hkaPose* pose, ReadOnlySpan<Vector3> moves,
        ReadOnlySpan<Quaternion> before, float length, float eased) {
        Span<Quaternion> after = stackalloc Quaternion[ErectBones.Length];
        Span<Vector3> carried = stackalloc Vector3[ErectBones.Length];
        if(!float.IsFinite(eased) || !ReadSoftTurns(body, pose, after) ||
            !CarrySoftMoves(moves, before, after, length, carried)) return false;
        for(var i = 0; i < carried.Length; i++) {
            var bone = BoneAt(pose, BoneIndex(body, pose, ErectBones[i]), hkaPose.PropagateOrNot.DontPropagate);
            if(bone == null) continue;
            var by = carried[i] * eased;
            bone->Translation.X += by.X; bone->Translation.Y += by.Y; bone->Translation.Z += by.Z;
        }
        return true;
    }

    // Let grips see the final shape before cancelling the shift Customize+ adds later.
    private unsafe void PrepareSoftTransfers() {
        foreach(var t in softTransfers) {
            if(!ObjectAlive(t.Actor)) continue;
            var pose = Pose(t.Actor, out _);
            if(!t.Matches(pose)) continue;
            var body = HandBody(t.Actor);
            if(t.Weight > 0 && t.Moves != null) CompensateSoftProfile(body, pose, t.Moves, t.Weight);
            // Measure after cancellation to avoid feedback.
            if(t.Pair is { } sample)
                sample.Captured = ReadSoftTurns(body, pose, sample.Turns, sample.Before);
        }
    }

    private static unsafe void CompensateSoftProfile(Body body, hkaPose* pose, Vector3[] moves, float weight) {
        for(var i = 0; i < moves.Length; i++) {
            var move = moves[i];
            if(move == Vector3.Zero) continue;
            var index = BoneIndex(body, pose, ErectBones[i]);
            if(!Read(pose, index, out _, out var rotation) || !(rotation.LengthSquared() is > 0.99f and < 1.01f)) continue;
            var delta = Vector3.Transform(move, rotation) * weight;
            var bone = BoneAt(pose, index, hkaPose.PropagateOrNot.DontPropagate);
            if(bone == null) continue;
            bone->Translation.X -= delta.X; bone->Translation.Y -= delta.Y; bone->Translation.Z -= delta.Z;
        }
    }

    // Convert each shift back to the bone's local axes.
    private unsafe void RecordSoftTransfers() {
        foreach(var t in softTransfers) {
            if(t.Pair is not { Captured: true } sample || !ObjectAlive(t.Actor)) continue;
            var pose = Pose(t.Actor, out _);
            if(!t.Matches(pose)) continue;
            var body = HandBody(t.Actor);
            var moved = false;
            for(var i = 0; i < sample.Moves.Length; i++) {
                var index = BoneIndex(body, pose, ErectBones[i]);
                if(!Read(pose, index, out var at, out _)) { moved = false; break; }
                var delta = at - sample.Before[i];
                var distanceSq = delta.LengthSquared();
                if(!(distanceSq <= MaxSoftMove * MaxSoftMove)) { moved = false; break; }
                // Ignore rounding noise.
                if(distanceSq < 1e-12f) { sample.Moves[i] = Vector3.Zero; continue; }
                sample.Moves[i] = Vector3.Transform(delta, Quaternion.Conjugate(sample.Turns[i]));
                moved = true;
            }
            sample.Frame = renderFrame;
            sample.Valid = moved;
        }
    }
}
