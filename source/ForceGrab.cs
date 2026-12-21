using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;

namespace GrabbySlappy;

// Force Grab (/slappy forcegrab): draggable IK limb handles on a knocked-out or DPS target whose limbs get in the
// way of alignment. Right-click a handle to reset that limb; /slappy forcegrab reset clears them all. Reuses scratch
// buffers so render frames don't allocate. Never for Lalafell; pairs are asked first.
public sealed partial class Plugin {
    internal bool forceGrabOn;
    internal bool forceGrabAccepted;
    private nint forceGrabTarget;
    private string forceGrabTargetIdent = string.Empty;
    private double forceGrabAskedAt = -100;
    private string forceGrabAsking = string.Empty;
    private double forceGrabPromptAt;
    private double forceGrabNextFaceAt;
    private readonly HashSet<string> forceGrabOnce = new();
    private readonly Dictionary<string, DateTime> forceGrabDenied = new();
    // Actors whose body pose was already rewritten by ApplyFight this frame (avoids double-restoring bone bases).
    private readonly HashSet<nint> actorBodyPosedThisFrame = new();

    private sealed class ForceLimbOverride {
        public Vector3 LocalTarget;      // end joint (hand/ankle) relative to actor's root, in unrotated/scaled model units
        public Quaternion EndTurnLocal;  // hand/foot rotation relative to actor's root
    }

    private static readonly (string Name, string Upper, string Lower, string End)[] ForceLimbs = {
        ("Left Hand", "j_ude_a_l", "j_ude_b_l", "j_te_l"),
        ("Right Hand", "j_ude_a_r", "j_ude_b_r", "j_te_r"),
        ("Left Foot", "j_asi_a_l", "j_asi_b_l", "j_asi_d_l"),
        ("Right Foot", "j_asi_a_r", "j_asi_b_r", "j_asi_d_r"),
    };

    private readonly Dictionary<(nint Actor, int Limb), ForceLimbOverride> forceLimbOverrides = new();
    private (nint Actor, int Limb, Vector3 WorldStart, Vector2 MouseStart, Quaternion EndTurnLocal)? forceGrabDrag;

    // Reusable scratch collections so UpdateForceGrab and ApplyForceGrabLimbs never allocate per frame.
    private readonly List<(nint Actor, int Limb)> forceGrabPruneScratch = new(8);
    private readonly Dictionary<nint, List<(int Limb, ForceLimbOverride Over)>> forceGrabByActorScratch = new(4);
    private readonly Stack<List<(int Limb, ForceLimbOverride Over)>> forceGrabListPool = new(4);
    private readonly Dictionary<int, hkQsTransformf> forceGrabBeforeScratch = new(32);
    private readonly Dictionary<int, hkQsTransformf> forceGrabBasesScratch = new(32);

    /// <summary>Exposes the actor whose limb is currently being dragged for reactive facial mood updates.</summary>
    internal nint ActiveForceGrabFaceActor() {
        if(!config.Enabled || forceGrabDrag is not { } drag || LalaGuard(drag.Actor) || !ObjectAlive(drag.Actor)) return 0;
        if(ForceGrabIsDown(drag.Actor) && !ForceGrabInDps(drag.Actor)) return 0;
        return drag.Actor;
    }

    private bool ForceGrabIsDown(nint actor) {
        if(actor == 0) return false;
        if(fightMe.Down && SelfActor() is { } me && me.Address == actor) return true;
        if(fightDummyOn && fightDummy.Down && actor == testClone) return true;
        return RemoteFor(actor) is { } r && r.Fight.In && r.Fight.Down;
    }

    private bool ForceGrabInDps(nint actor) {
        if(actor == 0) return false;
        foreach(var (from, on, _, _) in dpsNow)
            if(from == actor || on == actor) return true;
        foreach(var m in myDps)
            if(m.Target == actor) return true;
        return false;
    }

    /// <summary>/slappy forcegrab [reset | off]: toggle draggable IK limb handles on a KO'd or eligible DPS target.</summary>
    internal void ForceGrabCommand(string arg) {
        if(SelfLalafell) {
            ClearForceGrab();
            Say("[Slappy & Grabby] force grab isn't available for Lalafell.");
            return;
        }
        if(arg.Equals("reset", StringComparison.OrdinalIgnoreCase) || arg.Equals("clear", StringComparison.OrdinalIgnoreCase)) {
            ClearForceGrab(keepMode: true);
            Say("[Slappy & Grabby] force grab: limbs reset.");
            return;
        }
        if(arg.Equals("off", StringComparison.OrdinalIgnoreCase)) {
            StopForceGrabMode();
            Say("[Slappy & Grabby] force grab off.");
            return;
        }
        if(forceGrabOn) {
            StopForceGrabMode();
            Say("[Slappy & Grabby] force grab OFF (repositioned limbs stay put until reset or STOP ALL).");
            return;
        }

        var candidate = ForceGrabTargetActor(requireAccepted: false);
        if(candidate == 0) {
            Say("[Slappy & Grabby] target a knocked-out or eligible DPS character (not a Lalafell) first.");
            return;
        }
        if(DrawnLalafell(candidate)) {
            Say("[Slappy & Grabby] force grab isn't available for Lalafell.");
            return;
        }
        if(candidate != testClone && RemoteFor(candidate) == null) {
            Say($"[Slappy & Grabby] {NameOf(candidate)} isn't synced with you.");
            return;
        }

        forceGrabDrag = null;
        forceGrabTarget = candidate;
        forceGrabTargetIdent = IdentOf(candidate) ?? string.Empty;
        forceGrabAskedAt = clock.Elapsed.TotalSeconds;

        if(candidate == testClone) {
            forceGrabOn = true;
            forceGrabAccepted = true;
            Say("[Slappy & Grabby] force grab ON - drag the limb handles (right-click handle: reset limb, /slappy forcegrab reset: clear all).");
            return;
        }

        forceGrabOn = true;
        forceGrabAccepted = false;
        Say($"[Slappy & Grabby] requested to move limbs on {NameOf(candidate)} - waiting for their opt-in.");
    }

    private void StopForceGrabMode() {
        forceGrabOn = false;
        forceGrabAccepted = false;
        forceGrabTarget = 0;
        forceGrabTargetIdent = string.Empty;
        forceGrabDrag = null;
    }

    internal void ClearForceGrab(bool keepMode = false) {
        if(!keepMode) {
            StopForceGrabMode();
            forceGrabAsking = string.Empty;
            ReleaseFeaturePrompt("forcegrab");
        }
        forceGrabDrag = null;
        forceLimbOverrides.Clear();
    }

    private bool ForceGrabExtraEligible(nint actor) => false;   // Extended by Impact Play (FightDps.cs) when present.

    private bool CanForceGrabActor(nint actor) {
        if(actor == 0 || !ObjectAlive(actor) || LalaGuard(actor)) return false;
        if(actor == testClone) return (fightDummyOn && fightDummy.Down) || ForceGrabExtraEligible(actor) || ForceGrabInDps(actor);
        return ForceGrabIsDown(actor) || ForceGrabExtraEligible(actor);
    }

    private nint ForceGrabTargetActor(bool requireAccepted = true) {
        if(requireAccepted && forceGrabTarget != 0 && CanForceGrabActor(forceGrabTarget)) return forceGrabTarget;
        var aimed = Targets.Target?.Address ?? 0;
        if(aimed != 0) {
            aimed = PairOfCopy(aimed) is var real and not 0 ? real : aimed;
            if(CanForceGrabActor(aimed)) return aimed;
        }
        if(testClone != 0 && CanForceGrabActor(testClone)) return testClone;
        return 0;
    }

    /// <summary>Every UI frame: prunes stale overrides, handles opt-in prompts, draws drag handles, and drives drag faces.</summary>
    private unsafe void UpdateForceGrab() {
        // Fast path when Force Grab is completely idle.
        if(!forceGrabOn && forceLimbOverrides.Count == 0 && forceGrabAsking.Length == 0) {
            forceGrabDrag = null;
            return;
        }
        var now = clock.Elapsed.TotalSeconds;
        if(SelfLalafell || NoFollowHere || Client.IsGPosing || Conditions[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat]) {
            ClearForceGrab();
            return;
        }

        // Prune overrides for dead, Lalafell, or no-longer-eligible actors without allocating a key array.
        if(forceLimbOverrides.Count > 0) {
            forceGrabPruneScratch.Clear();
            foreach(var key in forceLimbOverrides.Keys) {
                if(!ObjectAlive(key.Actor) || LalaGuard(key.Actor) ||
                   (!ForceGrabIsDown(key.Actor) && !ForceGrabExtraEligible(key.Actor) && !ForceGrabInDps(key.Actor))) {
                    forceGrabPruneScratch.Add(key);
                }
            }
            for(var i = 0; i < forceGrabPruneScratch.Count; i++)
                forceLimbOverrides.Remove(forceGrabPruneScratch[i]);
        }

        if(forceGrabOn && forceGrabTarget != 0 && forceGrabTarget != testClone) {
            if(RemoteFor(forceGrabTarget) is { } r) {
                var mine = MyIdent();
                if(!forceGrabAccepted) {
                    if(r.ForceGrab.Denies.Contains(mine)) { ClearForceGrab(); Say("[Slappy & Grabby] target declined force grab."); return; }
                    if(r.ForceGrab.Accepts.Contains(mine)) forceGrabAccepted = true;
                    else if(now - forceGrabAskedAt > 40) { ClearForceGrab(); Say("[Slappy & Grabby] no answer for force grab."); return; }
                } else if(r.ForceGrab.Denies.Contains(mine)) {
                    ClearForceGrab();
                    Say("[Slappy & Grabby] target opted out of force grab.");
                    return;
                }
            } else {
                ClearForceGrab();
                Say("[Slappy & Grabby] target is no longer synced with you.");
                return;
            }
        }

        UpdateForceGrabAsk(now);

        if(!forceGrabOn || !forceGrabAccepted || SelfLalafell || GameGui.GameUiHidden) { forceGrabDrag = null; return; }
        var actor = ForceGrabTargetActor();
        if(actor == 0 || DrawnLalafell(actor)) { forceGrabDrag = null; return; }
        var pose = Pose(actor, out _);
        if(pose == null || pose->ModelInSync == 0 || !Root(actor, out var rootAt, out var rootTurn, out var rootScale)) return;

        var body = HandBody(actor);
        var draw = ImGui.GetForegroundDrawList();
        var mouse = ImGui.GetMousePos();
        var scale = UiScale;
        var mouseDown = (GetAsyncKeyState(0x01) & 0x8000) != 0 && GameInFront();
        var rightClicked = (GetAsyncKeyState(0x02) & 0x8000) != 0 && GameInFront() && !ImGui.GetIO().WantCaptureMouse;

        if(forceGrabDrag is { } drag) {
            if(!mouseDown || drag.Actor != actor) {
                forceGrabDrag = null;
            } else {
                const float step = 0.02f;
                if(GameGui.WorldToScreen(drag.WorldStart, out var s0) &&
                   GameGui.WorldToScreen(drag.WorldStart + Vector3.UnitX * step, out var sx) &&
                   GameGui.WorldToScreen(drag.WorldStart + Vector3.UnitY * step, out var sy) &&
                   GameGui.WorldToScreen(drag.WorldStart + Vector3.UnitZ * step, out var sz)) {
                    var move = GrabRules.ScreenToWorldMove((sx - s0) / step, (sy - s0) / step, (sz - s0) / step, mouse - drag.MouseStart);
                    var worldNow = drag.WorldStart + move;
                    var undo = Quaternion.Inverse(rootTurn);
                    var safeScale = new Vector3(MathF.Max(rootScale.X, 0.01f), MathF.Max(rootScale.Y, 0.01f), MathF.Max(rootScale.Z, 0.01f));
                    var local = Vector3.Transform(worldNow - rootAt, undo) / safeScale;
                    if(float.IsFinite(local.X + local.Y + local.Z))
                        forceLimbOverrides[(actor, drag.Limb)] = new ForceLimbOverride { LocalTarget = local, EndTurnLocal = drag.EndTurnLocal };
                }
                // Drive a throttled facial reaction while repositioning a live (or in-DPS) target's limb.
                if(now >= forceGrabNextFaceAt && (!ForceGrabIsDown(actor) || ForceGrabInDps(actor))) {
                    forceGrabNextFaceAt = now + 1.8;
                    FaceDrive(actor, 0.35f, 3);
                }
            }
        }

        for(var i = 0; i < ForceLimbs.Length; i++) {
            var (name, _, _, endBone) = ForceLimbs[i];
            if(!Read(pose, BoneIndex(body, pose, endBone), out var endModel, out var endTurn)) continue;
            var world = rootAt + Vector3.Transform(endModel * rootScale, rootTurn);
            if(!GameGui.WorldToScreen(world, out var screen)) continue;
            var overridden = forceLimbOverrides.ContainsKey((actor, i));
            var draggingThis = forceGrabDrag is { } d && d.Actor == actor && d.Limb == i;
            var hovered = Vector2.Distance(mouse, screen) <= 18f * scale && !ImGui.GetIO().WantCaptureMouse;
            var col = draggingThis ? 0xFFFFE060u : overridden ? 0xFFFF70C0u : hovered ? 0xFFFFFFFFu : 0xD0FF90C8u;
            draw.AddCircleFilled(screen, (hovered || draggingThis ? 8f : 6f) * scale, col & 0x60FFFFFFu, 20);
            draw.AddCircle(screen, (hovered || draggingThis ? 8f : 6f) * scale, col, 20, 2f * scale);
            draw.AddText(screen + new Vector2(10, -7) * scale, col, name);
            if(hovered && rightClicked && overridden) forceLimbOverrides.Remove((actor, i));
            if(hovered && mouseDown && forceGrabDrag == null) {
                forceGrabDrag = (actor, i, world, mouse, endTurn);
                forceGrabNextFaceAt = 0;
            }
        }
    }

    /// <summary>Render hook (after ApplyFight, before ApplyDps): applies IK limb overrides onto the skeleton.</summary>
    private unsafe void ApplyForceGrabLimbs(nint onlyActor = 0) {
        if(forceLimbOverrides.Count == 0 || SelfLalafell) return;

        // Group overrides by actor using pooled scratch lists (zero per-frame allocations).
        foreach(var list in forceGrabByActorScratch.Values) { list.Clear(); forceGrabListPool.Push(list); }
        forceGrabByActorScratch.Clear();

        foreach(var ((actor, limb), over) in forceLimbOverrides) {
            if(onlyActor != 0 && actor != onlyActor) continue;
            if(!ObjectAlive(actor) || DrawnLalafell(actor)) continue;
            if(!forceGrabByActorScratch.TryGetValue(actor, out var list)) {
                list = forceGrabListPool.Count > 0 ? forceGrabListPool.Pop() : new List<(int, ForceLimbOverride)>(4);
                forceGrabByActorScratch[actor] = list;
            }
            list.Add((limb, over));
        }

        foreach(var (actor, list) in forceGrabByActorScratch) {
            var pose = Pose(actor, out _);
            if(pose == null || pose->ModelInSync == 0 || pose->Skeleton == null) continue;
            var body = HandBody(actor);
            var count = Math.Min(Math.Min(pose->Skeleton->Bones.Length, pose->ModelPose.Length), Math.Min(pose->LocalPose.Length, pose->Skeleton->ReferencePose.Length));
            if(count <= 0 || count > 4096) continue;

            var alreadyPosed = actorBodyPosedThisFrame.Contains(actor);
            forceGrabBeforeScratch.Clear();
            forceGrabBasesScratch.Clear();
            for(var i = 0; i < list.Count; i++) {
                var upper = BoneIndex(body, pose, ForceLimbs[list[i].Limb].Upper);
                if(upper < 0) continue;
                foreach(var idx in Subtree(body, pose, upper)) {
                    if(idx < 0 || idx >= count) continue;
                    var bone = BoneAt(pose, idx, hkaPose.PropagateOrNot.DontPropagate);
                    if(bone == null) continue;
                    if(!alreadyPosed) {
                        var start = StartOf(body, idx, *bone);
                        *bone = start;
                        forceGrabBasesScratch[idx] = start;
                    } else {
                        forceGrabBasesScratch[idx] = body.Last.TryGetValue(idx, out var last) && last.Valid ? last.Base : *bone;
                    }
                    forceGrabBeforeScratch[idx] = *bone;
                }
            }
            for(var i = 0; i < list.Count; i++) {
                var (limb, over) = list[i];
                var (_, upper, lower, end) = ForceLimbs[limb];
                ReachLimb(body, pose, upper, lower, end, over.LocalTarget, over.EndTurnLocal);
            }
            foreach(var idx in forceGrabBasesScratch.Keys) {
                var bone = BoneAt(pose, idx, hkaPose.PropagateOrNot.DontPropagate);
                if(bone != null) body.Last[idx] = new Written { Valid = true, Base = forceGrabBasesScratch[idx], Result = *bone };
            }
            MoveHungSkeletons(actor, pose, forceGrabBeforeScratch);
        }
    }

    // ---------------------------------------------------------------- sync & consent

    private bool ForceGrabAccepted(string uid) =>
        FeatureAccepted(uid, forceGrabOnce, forceGrabDenied, p => p.ForceGrabOk, a => a.ForceGrabOk, config.DefForceGrabOk);

    private void UpdateForceGrabAsk(double now) {
        if(forceGrabAsking.Length == 0 || SelfLalafell) { forceGrabAsking = string.Empty; ReleaseFeaturePrompt("forcegrab"); return; }
        if(!remotes.TryGetValue(forceGrabAsking, out var remote) || remote.Owner == 0 || DrawnLalafell(remote.Owner) ||
           now - forceGrabPromptAt > 30 || !remote.ForceGrab.Active) {
            forceGrabAsking = string.Empty;
            ReleaseFeaturePrompt("forcegrab");
            return;
        }
        if(AnyOtherConsentAsking("forcegrab") || !ClaimFeaturePrompt("forcegrab")) return;
        var name = NameOf(remote.Owner);
        var answer = ConsentPrompt("forcegrab", remote, name, "wants to forcibly reposition your limbs.");
        ResolveConsentChoice(answer, forceGrabAsking, name, forceGrabOnce, forceGrabDenied,
            p => p.ForceGrabOk = true, a => a.ForceGrabOk = true, () => { forceGrabAsking = string.Empty; ReleaseFeaturePrompt("forcegrab"); });
    }

    private string ForceGrabState() {
        if(SelfLalafell) return string.Empty;
        var mine = MyIdent();
        Func<RemotePlayer, bool> askingMe = r => r.ForceGrab.Active && r.ForceGrab.TargetIdent == mine;
        if(!forceGrabOn && !HasConsentReplies(askingMe, forceGrabDenied, ForceGrabAccepted)) return string.Empty;
        var sb = new StringBuilder(",\"fgb\":{");
        sb.Append("\"on\":").Append(forceGrabOn ? 1 : 0);
        if(forceGrabOn && forceGrabTargetIdent.Length > 0 && !DrawnLalafell(forceGrabTarget)) sb.Append(",\"to\":\"").Append(forceGrabTargetIdent).Append('"');
        AppendConsentReplies(sb, askingMe, forceGrabDenied, ForceGrabAccepted);
        return sb.Append('}').ToString();
    }

    private void ReceiveForceGrab(RemotePlayer remote, JsonElement d) {
        var side = remote.ForceGrab;
        side.Accepts.Clear();
        side.Denies.Clear();
        if(SelfLalafell || DrawnLalafell(remote.Owner) ||
           !d.TryGetProperty("fgb", out var fgb) || fgb.ValueKind != JsonValueKind.Object) {
            side.Active = false;
            side.TargetIdent = string.Empty;
            return;
        }
        side.Active = Int(fgb, "on", 0) == 1;
        side.TargetIdent = Str(fgb, "to");
        ReadConsentReplies(fgb, side);
        var mine = MyIdent();
        if(side.Active && side.TargetIdent == mine && !ForceGrabAccepted(remote.Uid) &&
           !(forceGrabDenied.TryGetValue(remote.Uid, out var until) && until > DateTime.UtcNow) && forceGrabAsking.Length == 0) {
            if(config.AutoDenyForceGrab && !config.DefForceGrabOk) forceGrabDenied[remote.Uid] = DateTime.UtcNow.AddSeconds(20);
            else { forceGrabAsking = remote.Uid; forceGrabPromptAt = clock.Elapsed.TotalSeconds; }
        }
    }
}
