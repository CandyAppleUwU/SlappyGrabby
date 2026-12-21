using System;
using System.Numerics;

namespace GrabbySlappy;

// Post-KO DPS helpers:
//   - Keeps knocked-out (KO'd) characters on their FightFall floor pose during DPS line-up instead of snapping them
//     back to standing frame 0 (see LineUp.cs).
//   - Auto-crouches a standing giver down toward the KO'd partner's hole using Crouch.cs's level curve.
//   - Reactive faces and moans during post-KO DPS are driven automatically via dpsNow in Faces.cs and Moans.cs.
// Never enabled for Lalafell.
public sealed partial class Plugin {
    private nint koCrouchTarget;
    private bool koCrouchSet, koCrouchDone;
    private double koCrouchSince;

    /// <summary>True if this character is currently knocked out in a fight.</summary>
    internal bool IsActorDown(nint actor) {
        if(actor == 0) return false;
        if(fightMe.Down && SelfActor() is { } me && me.Address == actor) return true;
        if(fightDummyOn && fightDummy.Down && actor == testClone) return true;
        return RemoteFor(actor) is { } r && r.Fight.In && r.Fight.Down;
    }

    /// <summary>True if this character is currently participating in any active DPS.</summary>
    internal bool IsInDpsWith(nint actor) {
        if(actor == 0) return false;
        foreach(var (from, on, _, _) in dpsNow)
            if(from == actor || on == actor) return true;
        foreach(var m in myDps)
            if(m.Target == actor) return true;
        return false;
    }

    /// <summary>Computes the Crouch.cs level (0..CrouchMost) that lowers the standing giver's shaft toward a KO'd partner's hole.</summary>
    private unsafe float? KoCrouchLevel(nint from, nint on, int which) {
        if(which is not (0 or 1 or 2)) return null;
        var pose = Pose(from, out _);
        if(pose == null || pose->ModelInSync == 0 || pose->Skeleton == null || !Root(from, out var myAt, out var myTurn, out var myScale)) return null;
        var hole = DpsHoleFor(on, which);
        if(hole is not { Set: true } || !DpsHoleWorld(on, which, hole, out var holeAt, out _)) return null;
        var body = HandBody(from);
        if(!DpsChain(from, out var chain) || chain.Length == 0 || !Read(pose, chain[0], out var baseModel, out _)) return null;

        var baseWorld = myAt + Vector3.Transform(baseModel * myScale, myTurn);
        var down = baseWorld.Y - holeAt.Y;
        if(!float.IsFinite(down)) return null;
        if(down < 0.08f) return 0f;

        var count = Math.Min(Math.Min(pose->Skeleton->Bones.Length, pose->ModelPose.Length), Math.Min(pose->LocalPose.Length, pose->Skeleton->ReferencePose.Length));
        var unit = KissUnit(body, pose, count);
        if(unit <= 0f) return 0.9f;
        var size = unit * myScale.Y;
        var bent = 0.28f * size;
        if(down <= bent) return Math.Clamp(0.4f * down / bent, 0f, 1f);

        if(!Read(pose, BoneIndex(body, pose, "j_asi_a_l"), out var hip, out _) || !Read(pose, BoneIndex(body, pose, "j_asi_b_l"), out var knee, out _)) return 0.9f;
        var thigh = Vector3.Distance(hip, knee) * myScale.Y;
        var upright = hip.Y * myScale.Y - KissKneeUp * size - thigh;
        if(!(thigh > 0.05f) || upright <= bent) return 0.9f;
        if(down < upright) return down - bent < upright - down ? 0.4f : 0.45f;

        const float most = 68f * MathF.PI / 180f;
        var sit = MathF.Acos(Math.Clamp(1f - (down - upright) / thigh, MathF.Cos(most), 1f));
        var level = 0.45f + 0.55f * sit / most;
        // Lean slightly further down over the fallen body when the hole is very low.
        if(down > upright + thigh * (1f - MathF.Cos(most)) + 0.05f) level = Math.Clamp(level + 0.25f, 0f, CrouchMost);
        return Math.Clamp(level, 0f, CrouchMost);
    }

    /// <summary>Applies auto-crouch immediately when initiating a post-KO DPS as the standing giver.</summary>
    private void ApplyKoAutoCrouch(nint partner, int which, bool bottom) {
        var me = SelfActor()?.Address ?? 0;
        if(me == 0 || bottom || which is not (0 or 1) || LalaGuard(partner) || !IsActorDown(partner)) return;
        if(crouchLevel > 0.001f || Seated(me)) return;
        if(KoCrouchLevel(me, partner, which) is { } level && level > 0.02f) {
            crouchLevel = level;
            koCrouchTarget = partner;
            koCrouchSet = true;
            koCrouchDone = true;
            if(LoggingOn) Log.Debug(FormattableString.Invariant($"[kodps] auto-crouched over KO'd target (level {level:0.00})"));
        }
    }

    /// <summary>Every UI frame: auto-crouches over a KO'd partner during line-up/DPS and resets crouch once it ends.</summary>
    private void UpdateKoCrouch() {
        // Fast path: skip SelfActor/Lalafell checks when idle with no active DPS or line-up.
        if(koCrouchTarget == 0 && lineUp == null && dpsNow.Length == 0) return;

        var me = SelfActor()?.Address ?? 0;
        nint target = 0;
        var hole = 0;
        if(me != 0 && config.Enabled && !Client.IsGPosing && !SelfLalafell) {
            if(lineUp is { Bottom: false } job && !DrawnLalafell(job.Partner) && IsActorDown(job.Partner)) {
                target = job.Partner;
                hole = job.Which;
            } else {
                foreach(var d in dpsNow) {
                    if(d.From == me && d.On != me && d.Which is 0 or 1 && !DrawnLalafell(d.On) && IsActorDown(d.On)) {
                        target = d.On;
                        hole = d.Which;
                        break;
                    }
                }
            }
        }
        if(target == 0) {
            if(koCrouchTarget != 0 && koCrouchSet && crouchLevel > 0f) crouchLevel = 0f;
            koCrouchTarget = 0;
            koCrouchSet = false;
            koCrouchDone = false;
            return;
        }
        var now = clock.Elapsed.TotalSeconds;
        if(koCrouchTarget != target) {
            koCrouchTarget = target;
            koCrouchSet = false;
            koCrouchDone = false;
            koCrouchSince = now;
        }
        if(koCrouchDone) return;
        if(crouchLevel > 0.001f || Seated(me) || now - koCrouchSince > 3) {
            koCrouchDone = true;
            return;
        }
        ApplyKoAutoCrouch(target, hole, false);
    }
}
