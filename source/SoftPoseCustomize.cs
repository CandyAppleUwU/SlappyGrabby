using System;
using System.Numerics;
using System.Text.Json;
using FFXIVClientStructs.Havok.Animation.Rig;

namespace GrabbySlappy;

public sealed partial class Plugin {
    private const float MaxSoftMove = 0.25f;   // model units, also bounds the accumulated correction
    private sealed record SoftProfile(nint Actor, Vector3[] LocalMoves, long ReadAt);
    private volatile SoftProfile? softProfile;
    private long nextSoftProfileRead;
    private string softProfileStatus = "Checking Customize+...";
    private (SoftProfile? Profile, int Frame, float Weight) softProfilePose;

    private SoftProfile? SoftProfileFor(nint actor) =>
        mainConfig.PenisSoftTransfer && !renderBehind && softProfile is { } p && p.Actor == actor &&
        Environment.TickCount64 - p.ReadAt <= 2000 ? p : null;

    // UI thread only. BodyScaleOf uses two read-only Customize+ IPC calls. Keep only the
    // six position vectors with the profile rotations folded in, never the profile JSON.
    private void UpdateSoftProfile() {
        if(!mainConfig.PenisSoftTransfer) {
            softProfile = null;
            nextSoftProfileRead = 0;
            return;
        }
        var now = Environment.TickCount64;
        if(now < nextSoftProfileRead) return;
        nextSoftProfileRead = now + 1000;
        SoftProfile? profile = null;
        softProfileStatus = "No readable Customize+ profile. Profile adjustment inactive.";
        try {
            var api = Interface.GetIpcSubscriber<(int, int)>("CustomizePlus.General.GetApiVersion");
            if(!api.HasFunction || api.InvokeFunc().Item1 != 6) return;
            var me = Client.IsGPosing ? GposeSelfCopy() : Objects.LocalPlayer;
            if(me == null || BodyScaleOf(me.ObjectIndex) is not { } json) return;
            using var doc = JsonDocument.Parse(json);
            if(!doc.RootElement.TryGetProperty("Bones", out var bones) || bones.ValueKind != JsonValueKind.Object) return;
            var moves = new Vector3[ErectBones.Length];
            var count = 0;
            for(var i = 0; i < moves.Length; i++) {
                if(!bones.TryGetProperty(ErectBones[i], out var bone)) continue;
                if(Propagates("PropagateTranslation") || Propagates("PropagateRotation") || Propagates("PropagateScale")) {
                    softProfileStatus = "A-F child propagation detected. Profile adjustment inactive.";
                    return;
                }
                var by = Vector("Translation");
                if(by == Vector3.Zero) continue;
                var r = Vector("Rotation") * (MathF.PI / 180f);
                if(!(by.LengthSquared() <= MaxSoftMove * MaxSoftMove) || !float.IsFinite(r.LengthSquared())) return;
                // Customize+ 2.x uses X for yaw and Y for pitch. Scale does not multiply translation.
                moves[i] = Vector3.Transform(by, Quaternion.CreateFromYawPitchRoll(r.X, r.Y, r.Z));
                count++;

                bool Propagates(string name) => bone.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
                Vector3 Vector(string name) => bone.TryGetProperty(name, out var value) ? value.Deserialize<Vector3>(DpsPresetJson) : default;
            }
            if(count == 0) {
                softProfileStatus = "No A-F position edits in the active profile.";
                return;
            }
            profile = new SoftProfile(me.Address, moves, now);
            softProfileStatus = $"Customize+ position edits detected on {count} of 6 bones.";
        } catch(Exception) {
            // Optional dependency unavailable, unloading or using a different profile format.
        } finally {
            softProfile = profile;
        }
    }

    private static unsafe bool ReadSoftTurns(Body body, hkaPose* pose, Span<Quaternion> turns) {
        for(var i = 0; i < turns.Length; i++) {
            var index = BoneIndex(body, pose, ErectBones[i]);
            if(index < 0 || index >= pose->LocalPose.Length || index >= pose->ModelPose.Length ||
                !Read(pose, index, out _, out var turn) ||
                !(turn.LengthSquared() is > 0.99f and < 1.01f)) return false;
            turns[i] = Quaternion.Normalize(turn);
        }
        return true;
    }

    // A anchors the chain. For B-F, the profile changes each segment by the difference
    // between its endpoints' original moves. Shorten and turn that difference exactly
    // as Slappy shortened and turned the segment about its parent.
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

    private static unsafe bool TransferSoftSpacing(Body body, hkaPose* pose, SoftProfile profile,
        ReadOnlySpan<Quaternion> before, float length, float eased) {
        Span<Quaternion> after = stackalloc Quaternion[ErectBones.Length];
        Span<Vector3> carried = stackalloc Vector3[ErectBones.Length];
        if(!float.IsFinite(eased) || !ReadSoftTurns(body, pose, after) ||
            !CarrySoftMoves(profile.LocalMoves, before, after, length, carried)) return false;
        for(var i = 0; i < carried.Length; i++) {
            var bone = BoneAt(pose, BoneIndex(body, pose, ErectBones[i]), hkaPose.PropagateOrNot.DontPropagate);
            if(bone == null) continue;
            var by = carried[i] * eased;
            bone->Translation.X += by.X; bone->Translation.Y += by.Y; bone->Translation.Z += by.Z;
        }
        return true;
    }

    // Grip sampling needs the transferred shape. Only after all other posing, cancel
    // the translation Customize+ will add in the final bone axes. Use the same snapshot
    // and weight as the early pass even if the profile was refreshed in between.
    private unsafe void CompensateSoftProfile() {
        var (profile, frame, weight) = softProfilePose;
        if(frame != renderFrame || profile == null || !float.IsFinite(weight) || weight <= 0) return;
        var actor = profile.Actor;
        if(!ObjectAlive(actor)) return;
        var pose = Pose(actor, out _);
        if(pose == null || pose->ModelInSync == 0 || pose->Skeleton == null) return;
        var body = HandBody(actor);
        for(var i = 0; i < profile.LocalMoves.Length; i++) {
            var move = profile.LocalMoves[i];
            if(move == Vector3.Zero) continue;
            var index = BoneIndex(body, pose, ErectBones[i]);
            if(!Read(pose, index, out _, out var rotation) || !(rotation.LengthSquared() is > 0.99f and < 1.01f)) continue;
            var delta = Vector3.Transform(move, rotation) * weight;
            var bone = BoneAt(pose, index, hkaPose.PropagateOrNot.DontPropagate);
            if(bone == null) continue;
            bone->Translation.X -= delta.X; bone->Translation.Y -= delta.Y; bone->Translation.Z -= delta.Z;
        }
    }
}
