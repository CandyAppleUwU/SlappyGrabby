using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;

namespace GrabbySlappy;

// Combines the Dynamic Penetration System (DPS) and Fighting system without altering core DPS bending:
//   1. Post-defeat DPS: knocking someone out (KO) lets you initiate DPS onto their fallen pose without snapping them
//      back to standing frame 0; auto-align uses their live KO bones and crouches you down over them.
//   2. Impact Play (/slappy impactplay): initiated during an active DPS by the Dom (who starts it). No health bars
//      or KO prompt appear. The Dom gets light Punch (key 1) — plus Kick (key 2) during Oral DPS, never Heavy attacks — that trigger impact sounds,
//      torso/head flinches, body jolts (React), flesh jiggle, moans, and facial reactions while DPS keeps bending.
//      Requires opt-in consent from the receiver (Accept Once / Always Accept / Deny) and ends on STOP ALL.
//   3. Force Grab (/slappy forcegrab): lets the Dom drag arms/legs (IK via ReachLimb) on a KO'd or submissive body
//      if their pose gets in the way of alignment.
// Phase 1 runs on the dev test copy (testClone); flipping FightDpsAllowPairs = true enables live synced pairs.
public sealed partial class Plugin {
    internal bool FightDpsAllowPairs = false;

    internal enum TestCloneConsentMode { AutoAccept, AskMeAsSub, AutoDeny }
    internal TestCloneConsentMode TestCloneImpactPlayConsent = TestCloneConsentMode.AutoAccept;

    internal sealed class FightDpsSession {
        public bool Active;
        public bool IsDom;
        public bool Accepted;
        public bool WasAccepted;
        public nint Target;
        public string TargetIdent = string.Empty;
        public int AttackCount, AttackKind, HitCount;
        public double AttackAt = -100, FlinchAt = -100, AskedAt = -100, SwingLandsAt;
        public float FlinchSize;
        public int SwingKind = -1;
        public double StruggleUntil;
    }

    private const int ImpactPlayMoveSlots = 2;   // 0 = Punch, 1 = Kick (oral DPS only); Heavy attacks (2-3) are excluded
    internal readonly FightDpsSession fightDps = new();
    private readonly double[] fightDpsReadyAt = new double[ImpactPlayMoveSlots];
    private double fightDpsBusyUntil;
    private readonly bool[] fightDpsKeyWas = new bool[ImpactPlayMoveSlots], fightDpsKeyPressed = new bool[ImpactPlayMoveSlots];
    private Vector2? fightDpsBarDrag;
    private nint fightDpsTestPromptTarget;
    private string fightDpsAsking = string.Empty;
    private double fightDpsAskedAt;
    private readonly HashSet<string> fightDpsOnce = new();
    private readonly Dictionary<string, DateTime> fightDpsDenied = new();
    private readonly HashSet<nint> fightDpsBodyPosed = new();
    private int fightDpsStrikeCount, fightDpsStrikeKind;
    private string fightDpsStrikeOn = string.Empty;

    // ---------------------------------------------------------------- post-KO state & auto-crouch

    private nint koCrouchTarget;
    private bool koCrouchSet, koCrouchDone;
    private double koCrouchSince;

    /// <summary>True if this character is currently knocked out in a fight.</summary>
    internal bool IsActorDown(nint actor) {
        if(actor == 0) return false;
        if(SelfActor() is { } me && me.Address == actor && fightMe.Down) return true;
        if(actor == testClone && fightDummyOn && fightDummy.Down) return true;
        return RemoteFor(actor) is { } r && r.Fight.In && r.Fight.Down;
    }

    /// <summary>True if you (or anyone) currently have an active DPS with this character.</summary>
    internal bool IsInDpsWith(nint actor) {
        if(actor == 0) return false;
        foreach(var (from, on, _, _) in dpsNow) if(from == actor || on == actor) return true;
        foreach(var m in myDps) if(m.Target == actor) return true;
        return false;
    }

    /// <summary>How far down (Crouch.cs level) brings the standing attacker's shaft down toward a KO'd partner's hole.</summary>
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
        // (slightly bowed forward over the fallen body if the hole is very low)
        if(down > upright + thigh * (1f - MathF.Cos(most)) + 0.05f) level = Math.Clamp(level + 0.25f, 0f, CrouchMost);
        return Math.Clamp(level, 0f, CrouchMost);
    }

    /// <summary>Called when starting a post-KO DPS (and every frame in UI) so the attacker kneels over the downed body.</summary>
    private void ApplyKoAutoCrouch(nint partner, int which, bool bottom) {
        var me = SelfActor()?.Address ?? 0;
        if(me == 0 || bottom || which is not (0 or 1) || !IsActorDown(partner)) return;
        if(crouchLevel > 0.001f || Seated(me)) return;
        if(KoCrouchLevel(me, partner, which) is { } level && level > 0.02f) {
            crouchLevel = level;
            koCrouchTarget = partner;
            koCrouchSet = true;
            koCrouchDone = true;
            if(LoggingOn) Log.Debug(FormattableString.Invariant($"[fightdps] auto-crouched over KO'd target (level {level:0.00})"));
        }
    }

    private void UpdateKoCrouch() {
        var me = SelfActor()?.Address ?? 0;
        nint target = 0;
        var hole = 0;
        if(me != 0 && config.Enabled && !Client.IsGPosing && !SelfLalafell) {
            if(lineUp is { Bottom: false } job && IsActorDown(job.Partner)) { target = job.Partner; hole = job.Which; }
            else foreach(var d in dpsNow) if(d.From == me && d.On != me && d.Which is 0 or 1 && IsActorDown(d.On)) { target = d.On; hole = d.Which; break; }
        }
        if(target == 0) {
            if(koCrouchTarget != 0 && koCrouchSet && crouchLevel > 0f) crouchLevel = 0f;
            koCrouchTarget = 0;
            koCrouchSet = false;
            koCrouchDone = false;
            return;
        }
        var now = clock.Elapsed.TotalSeconds;
        if(koCrouchTarget != target) { koCrouchTarget = target; koCrouchSet = false; koCrouchDone = false; koCrouchSince = now; }
        if(koCrouchDone) return;
        if(crouchLevel > 0.001f || Seated(me) || now - koCrouchSince > 3) { koCrouchDone = true; return; }
        ApplyKoAutoCrouch(target, hole, false);
    }

    // ---------------------------------------------------------------- /slappy impactplay

    /// <summary>True when you can receive Dom combat inputs right now (without HP bars).</summary>
    internal bool ImpactPlayActive => fightDps.Active;
    private bool ImpactPlayCanAct => fightDps.Active && fightDps.IsDom && fightDps.Accepted && !fightMe.Down && fightLeaveAt < 0;

    /// <summary>True if you currently have an active Oral DPS (spot 2) with this character.</summary>
    private bool ImpactPlayOralWith(nint actor) {
        if(actor == 0) return false;
        foreach(var (from, on, which, _) in dpsNow)
            if((from == actor || on == actor) && which == 2) return true;
        foreach(var m in myDps)
            if(m.Target == actor && m.Hole == 2) return true;
        return false;
    }

    /// <summary>Impact Play never uses Heavy attacks (2-3), and only allows Kick (1) during Oral DPS.</summary>
    private bool ImpactPlayMoveAllowed(int which) => which == 0 || (which == 1 && ImpactPlayOralWith(fightDps.Target));

    /// <summary>Every game tick: capture allowed strike keys (1: Punch; 2: Kick during Oral DPS) for Impact Play.</summary>
    private void FightDpsKeysTick() {
        if(!ImpactPlayCanAct || FightActive) { Array.Clear(fightDpsKeyWas); return; }
        if(typingNow || !GameInFront()) return;
        try {
            for(var i = 0; i < ImpactPlayMoveSlots; i++) {
                if(!ImpactPlayMoveAllowed(i)) { fightDpsKeyWas[i] = false; continue; }
                var down = (GetAsyncKeyState((int)FightKeys[i]) & 0x8000) != 0;
                if(down && !fightDpsKeyWas[i]) fightDpsKeyPressed[i] = true;
                fightDpsKeyWas[i] = down;
                if(Keys.IsVirtualKeyValid(FightKeys[i]) && Keys[FightKeys[i]]) Keys[FightKeys[i]] = false;
            }
        } catch(Exception ex) {
            Log.Warning($"[impactplay] keys: {ex.Message}");
        }
    }

    /// <summary>/slappy impactplay [stop]: start or stop Dom combat during an active DPS.</summary>
    internal void FightDpsCommand(string arg) {
        if(arg.Equals("stop", StringComparison.OrdinalIgnoreCase) || arg.Equals("off", StringComparison.OrdinalIgnoreCase) || arg.Equals("leave", StringComparison.OrdinalIgnoreCase)) {
            if(fightDps.Active) FightDpsStop("impact play ended.");
            else Say("[Slappy & Grabby] impact play isn't active.");
            return;
        }
        if(fightDps.Active) {
            FightDpsStop("impact play ended.");
            return;
        }
        if(Objects.LocalPlayer is not { } self) return;
        if(NoFollowHere || Conditions[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat] || Client.IsGPosing) {
            Say("[Slappy & Grabby] no impact play in a duty, PvP, combat or GPose.");
            return;
        }
        if(FightActive) {
            Say("[Slappy & Grabby] finish or leave the regular fight first (/slappy fight leave).");
            return;
        }
        // pick the active DPS partner (preferring your current target if you're in DPS with them)
        var target = FindImpactPlayPartner(self.Address);
        if(target == 0) {
            Say("[Slappy & Grabby] start DPS with your test copy (or target) first, then run /slappy impactplay.");
            return;
        }
        if(target != testClone && !FightDpsAllowPairs) {
            Say("[Slappy & Grabby] impact play is currently in test-copy mode (/slappy dev -> Make a copy of me).");
            return;
        }
        StartImpactPlayAsDom(target);
    }

    private nint FindImpactPlayPartner(nint me) {
        var aimed = Targets.Target?.Address ?? 0;
        if(aimed != 0) aimed = PairOfCopy(aimed) is var real and not 0 ? real : aimed;
        nint fallback = 0;
        foreach(var (from, on, _, _) in dpsNow) {
            var other = from == me ? on : on == me ? from : 0;
            if(other == 0 || other == me) continue;
            if(other == aimed) return other;
            if(fallback == 0) fallback = other;
        }
        foreach(var m in myDps) {
            if(m.Target == 0 || m.Target == me) continue;
            if(m.Target == aimed) return m.Target;
            if(fallback == 0) fallback = m.Target;
        }
        return fallback;
    }

    internal void StartImpactPlayAsDom(nint target) {
        if(target == 0 || !ObjectAlive(target)) return;
        var now = clock.Elapsed.TotalSeconds;
        fightDps.Active = true;
        fightDps.IsDom = true;
        fightDps.Target = target;
        fightDps.TargetIdent = IdentOf(target) ?? string.Empty;
        fightDps.AttackCount = 0;
        fightDps.AttackKind = 0;
        fightDps.HitCount = 0;
        fightDps.AttackAt = fightDps.FlinchAt = -100;
        fightDps.SwingKind = -1;
        fightDps.AskedAt = now;
        fightDps.StruggleUntil = 0;
        fightDpsBusyUntil = 0;
        Array.Clear(fightDpsReadyAt);
        Array.Clear(fightDpsKeyPressed);

        if(target == testClone) {
            if(TestCloneImpactPlayConsent == TestCloneConsentMode.AutoDeny) {
                FightDpsStop("impact play declined (test copy simulation: Auto deny).");
                return;
            }
            if(TestCloneImpactPlayConsent == TestCloneConsentMode.AskMeAsSub) {
                fightDps.Accepted = false;
                fightDps.WasAccepted = false;
                fightDpsTestPromptTarget = target;
                Say("[Slappy & Grabby] impact play requested - answer the test opt-in prompt.");
                return;
            }
            fightDps.Accepted = true;
            fightDps.WasAccepted = true;
            Say("[Slappy & Grabby] impact play active as Dom (no HP bars) - strike with the bar or key 1 (2 for kick in oral), /slappy forcegrab to pose limbs.");
            return;
        }

        // Pairs scaffold (used once FightDpsAllowPairs = true)
        fightDps.Accepted = false;
        fightDps.WasAccepted = false;
        Say($"[Slappy & Grabby] requested impact play with {NameOf(target)} - waiting for their opt-in.");
    }

    internal void FightDpsStop(string why) {
        var was = fightDps.Active;
        fightDps.Active = false;
        fightDps.IsDom = false;
        fightDps.Accepted = false;
        fightDps.WasAccepted = false;
        fightDps.Target = 0;
        fightDps.TargetIdent = string.Empty;
        fightDps.SwingKind = -1;
        fightDps.StruggleUntil = 0;
        fightDpsTestPromptTarget = 0;
        Array.Clear(fightDpsKeyPressed);
        if(was && why.Length > 0) Say($"[Slappy & Grabby] {why}");
    }

    internal void FightDpsStopAll() {
        FightDpsStop(string.Empty);
        fightDpsAsking = string.Empty;
        if(FightDpsAllowPairs) {
            var mine = MyIdent();
            foreach(var remote in remotes.Values) {
                if(remote.FightDps.Active && remote.FightDps.TargetIdent == mine) {
                    fightDpsDenied[remote.Uid] = DateTime.UtcNow.AddSeconds(10);
                    fightDpsOnce.Remove(remote.Uid);
                }
            }
        }
    }

    private void FightDpsUse(int which) {
        var now = clock.Elapsed.TotalSeconds;
        if(!ImpactPlayCanAct || !ImpactPlayMoveAllowed(which) || now < fightDpsReadyAt[which] || now < fightDpsBusyUntil) return;
        var move = FightMoves[which];
        fightDpsReadyAt[which] = now + move.Cooldown;
        fightDpsBusyUntil = now + move.Wind + move.Out;
        fightDps.AttackCount++;
        fightDps.AttackKind = which;
        fightDps.AttackAt = now;
        fightDps.SwingKind = which;
        fightDps.SwingLandsAt = now + move.Wind + move.Out;
    }

    private void UpdateFightDps() {
        var now = clock.Elapsed.TotalSeconds;
        var self = Objects.LocalPlayer;
        if(self == null || NoFollowHere || Client.IsGPosing || Conditions[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat]) {
            if(fightDps.Active) FightDpsStop("impact play ended.");
            ClearForceGrab();
            fightDpsAsking = string.Empty;
            return;
        }

        // Handle simulated consent prompt for testClone when testing opt-in
        if(fightDps.Active && !fightDps.Accepted && fightDps.Target == testClone && fightDpsTestPromptTarget == testClone) {
            var choice = DrawTestImpactPlayPrompt();
            if(choice == ConsentChoice.Once) {
                fightDps.Accepted = true;
                fightDps.WasAccepted = true;
                fightDpsTestPromptTarget = 0;
                Say("[Slappy & Grabby] impact play accepted (Once) - strike with key 1 (2 for kick in oral), /slappy forcegrab to pose limbs.");
            } else if(choice == ConsentChoice.Always) {
                TestCloneImpactPlayConsent = TestCloneConsentMode.AutoAccept;
                fightDps.Accepted = true;
                fightDps.WasAccepted = true;
                fightDpsTestPromptTarget = 0;
                Say("[Slappy & Grabby] impact play accepted (Always Allow) - strike with key 1 (2 for kick in oral).");
            } else if(choice == ConsentChoice.Deny) {
                fightDpsTestPromptTarget = 0;
                FightDpsStop("impact play declined.");
                return;
            }
        }

        // Validate active session still has an alive partner in DPS
        if(fightDps.Active) {
            if(fightDps.Target == 0 || !ObjectAlive(fightDps.Target) || !IsInDpsWith(fightDps.Target)) {
                FightDpsStop("impact play ended (DPS stopped).");
            } else if(fightDps.Target != testClone && FightDpsAllowPairs) {
                if(RemoteFor(fightDps.Target) is { } r) {
                    var mine = MyIdent();
                    if(!fightDps.Accepted) {
                        if(r.FightDps.Denies.Contains(mine)) FightDpsStop($"{NameOf(fightDps.Target)} declined impact play.");
                        else if(r.FightDps.Accepts.Contains(mine)) { fightDps.Accepted = true; fightDps.WasAccepted = true; }
                        else if(now - fightDps.AskedAt > 40) FightDpsStop($"no answer from {NameOf(fightDps.Target)}.");
                    } else if(r.FightDps.Denies.Contains(mine)) {
                        FightDpsStop($"{NameOf(fightDps.Target)} opted out of impact play.");
                    }
                }
            }
        }

        if(ImpactPlayCanAct) {
            for(var i = 0; i < ImpactPlayMoveSlots; i++) {
                if(fightDpsKeyPressed[i]) { fightDpsKeyPressed[i] = false; FightDpsUse(i); }
            }
            if(fightDps.SwingKind >= 0 && now >= fightDps.SwingLandsAt) {
                var kind = fightDps.SwingKind;
                fightDps.SwingKind = -1;
                FightDpsLandHit(self.Address, fightDps.Target, kind, now);
            }
            DrawFightDpsBar(now);
        } else {
            Array.Clear(fightDpsKeyPressed);
        }

        // Pair incoming opt-in prompt (only when FightDpsAllowPairs = true)
        if(FightDpsAllowPairs) UpdateFightDpsAsk(now);

        // Force grab handles & drag
        UpdateForceGrab();
    }

    private void FightDpsLandHit(nint attacker, nint victim, int kind, double now) {
        if(!ObjectAlive(victim)) return;
        // Impact Play uses generous close-combat / grappling reach (2.8m+) and works while locked in DPS
        if(!FightReaches(attacker, victim, MathF.Max(FightMoves[kind].Reach, 2.8f), false)) return;

        const float speed = 0.9f;
        const float flinch = 1.15f;

        fightDpsStrikeCount++;
        fightDpsStrikeKind = kind;
        fightDpsStrikeOn = IdentOf(victim) ?? string.Empty;

        // 1. Impact / slap sound
        try {
            if(SlapTakes() > 0 && Root(victim, out var hitAt, out _, out _))
                PlaySoundOf("slap", SlapTakes(), hitAt + Vector3.UnitY, 0.72f);
        } catch(Exception) { }

        // 2. Physical flinch & struggle on the receiver's FightSide (or dummy)
        if(victim == testClone) {
            fightDummy.FlinchAt = now;
            fightDummy.FlinchSize = flinch;
        } else if(RemoteFor(victim) is { } r) {
            r.Fight.FlinchAt = now;
            r.Fight.FlinchSize = flinch;
        }
        fightDps.FlinchAt = now;
        fightDps.FlinchSize = flinch;
        if(random.NextDouble() < 0.45) fightDps.StruggleUntil = now + 0.8;

        // 3. Body impact (ReactImpact) + flesh jiggle + toy integration
        if(Root(attacker, out var fromAt, out _, out _) && Root(victim, out var toAt, out _, out _)) {
            var push = SafeNormal(toAt - fromAt, Vector3.UnitZ);
            var run = JiggleRunOf(victim, now);
            JiggleImpact(victim, true, push, speed);
            ReactImpact(victim, run, true, push, speed);
            ToyHitNote(ToyHit.Slap, attacker, victim, speed);
        }

        // 4. Moans & reactive facial expression
        MoanImpact(victim, speed);
        FaceImpact(victim, speed);
    }

    private ConsentChoice DrawTestImpactPlayPrompt() {
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos + viewport.Size / 2, ImGuiCond.Always, new Vector2(0.5f, 0.5f));
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove |
                                       ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoCollapse;
        if(!ImGui.Begin("##fightdpstestprompt", flags)) { ImGui.End(); return ConsentChoice.Pending; }
        ImGui.TextColored(new Vector4(1f, 0.6f, 0.85f, 1f), "Test Copy (Receiver Simulation)");
        ImGui.TextUnformatted("wants to enable Impact Play (Dom combat, no HP bars) during DPS.");
        ImGui.Spacing();
        var result = ConsentChoice.Pending;
        if(ImGui.Button("Accept Once", new Vector2(120 * UiScale, 0))) result = ConsentChoice.Once;
        ImGui.SameLine();
        if(ImGui.Button("Always Accept", new Vector2(120 * UiScale, 0))) result = ConsentChoice.Always;
        ImGui.SameLine();
        if(ImGui.Button("Deny", new Vector2(90 * UiScale, 0))) result = ConsentChoice.Deny;
        ImGui.End();
        return result;
    }

    private void DrawFightDpsBar(double now) {
        if(GameGui.GameUiHidden) return;
        var viewport = ImGui.GetMainViewport();
        var scale = UiScale;
        var style = ImGui.GetStyle();
        var moveCount = ImpactPlayOralWith(fightDps.Target) ? 2 : 1;
        var button = new Vector2(62, 54) * scale;
        var small = new Vector2(24 * scale, button.Y);
        var grabWidth = 74 * scale;
        var bar = new Vector2(button.X * moveCount + grabWidth + small.X * 2 + style.ItemSpacing.X * (moveCount + 2) + style.WindowPadding.X * 2, button.Y + style.WindowPadding.Y * 2);
        var barAt = fightDpsBarDrag ?? (viewport.Pos + new Vector2((viewport.Size.X - bar.X) / 2, viewport.Size.Y * 0.74f));
        barAt = Vector2.Clamp(barAt, viewport.Pos, viewport.Pos + viewport.Size - bar);
        ImGui.SetNextWindowPos(barAt, ImGuiCond.Always);
        ImGui.SetNextWindowSize(bar, ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0.45f);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings |
                                       ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoNav;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 10 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 8 * scale);
        if(ImGui.Begin("##slappyimpactplay", flags)) {
            SharpFonts.PushIcon();
            ImGui.Button(Dalamud.Interface.FontAwesomeExtensions.ToIconString(Dalamud.Interface.FontAwesomeIcon.ArrowsAlt) + "##fdmove", small);
            ImGui.PopFont();
            if(ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0))
                fightDpsBarDrag = (fightDpsBarDrag ?? barAt) + ImGui.GetIO().MouseDelta;
            else if(fightDpsBarDrag is { } dropped) {
                fightDpsBarDrag = Vector2.Clamp(dropped, viewport.Pos, viewport.Pos + viewport.Size - bar);
            }
            if(ImGui.IsItemHovered() && !ImGui.IsItemActive()) ImGui.SetTooltip("Drag to move the Impact Play bar.");

            for(var i = 0; i < moveCount; i++) {
                ImGui.SameLine();
                if(FightDpsAttackButton(i, button, now)) FightDpsUse(i);
            }

            ImGui.SameLine();
            var grabLit = forceGrabOn;
            if(grabLit) ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.35f, 0.55f, 0.9f));
            if(ImGui.Button(grabLit ? "Grabbing##fdgrab" : "Force\nGrab##fdgrab", new Vector2(grabWidth, button.Y))) ForceGrabCommand(string.Empty);
            if(grabLit) ImGui.PopStyleColor();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("Toggle /slappy forcegrab to drag arms and legs.");

            ImGui.SameLine();
            if(ImGui.Button("X##fdleave", small)) FightDpsStop("impact play ended.");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("End Impact Play (/slappy impactplay stop).");
        }
        ImGui.End();
        ImGui.PopStyleVar(2);
    }

    private bool FightDpsAttackButton(int which, Vector2 size, double now) {
        var scale = UiScale;
        var pressed = ImGui.InvisibleButton($"##fdbutton{which}", size);
        var held = ImGui.IsItemActive();
        var hovered = ImGui.IsItemHovered();
        Vector2 min = ImGui.GetItemRectMin(), max = ImGui.GetItemRectMax();
        var draw = ImGui.GetWindowDrawList();
        var move = FightMoves[which];
        var left = (float)Math.Max(0, fightDpsReadyAt[which] - now);
        var back = held ? 0xFF553548u : hovered ? 0xFF422C3Au : 0xFF282028u;
        draw.AddRectFilled(min, max, back, 8 * scale);
        draw.AddRect(min, max, 0xFF9E6888u, 8 * scale);
        var lines = move.Name.Split(' ');
        var lineHeight = ImGui.GetTextLineHeight();
        var top = (min.Y + max.Y) / 2 - lineHeight * lines.Length / 2 + 5 * scale;
        for(var l = 0; l < lines.Length; l++) {
            var width = ImGui.CalcTextSize(lines[l]).X;
            draw.AddText(new Vector2((min.X + max.X - width) / 2, top + l * lineHeight), 0xFFFFFFFFu, lines[l]);
        }
        draw.AddText(min + new Vector2(5, 2) * scale, 0xFFFF88C8u, FightKeyNames[which]);
        if(left > 0 && move.Cooldown > 0) {
            var share = Math.Clamp(left / move.Cooldown, 0f, 1f);
            draw.AddRectFilled(new Vector2(min.X, max.Y - (max.Y - min.Y) * share), max, 0xB0000000u, 8 * scale);
            if(move.Cooldown >= 1) {
                var seconds = left >= 10 ? MathF.Ceiling(left).ToString("0") : left.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                var width = ImGui.CalcTextSize(seconds).X;
                draw.AddText(new Vector2((min.X + max.X - width) / 2, max.Y - ImGui.GetTextLineHeight() - 3 * scale), 0xFFFFFFFFu, seconds);
            }
        }
        if(hovered) ImGui.SetTooltip($"{move.Name} [{FightKeyNames[which]}]\nTriggers flinch, impact sound, jiggle, moan & face reaction (no HP bar).");
        return pressed;
    }

    // ---------------------------------------------------------------- /slappy forcegrab (limb IK repositioning)

    internal bool forceGrabOn;

    private sealed class ForceLimbOverride {
        public Vector3 LocalTarget;      // end joint (hand/ankle) relative to actor's root, in root-unrotated / root-scaled model units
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

    internal void ForceGrabCommand(string arg) {
        if(arg.Equals("reset", StringComparison.OrdinalIgnoreCase) || arg.Equals("clear", StringComparison.OrdinalIgnoreCase)) {
            ClearForceGrab(keepMode: true);
            Say("[Slappy & Grabby] force grab: limbs reset.");
            return;
        }
        if(arg.Equals("off", StringComparison.OrdinalIgnoreCase)) {
            forceGrabOn = false;
            forceGrabDrag = null;
            Say("[Slappy & Grabby] force grab off.");
            return;
        }
        forceGrabOn = !forceGrabOn;
        forceGrabDrag = null;
        Say(forceGrabOn
            ? "[Slappy & Grabby] force grab ON - drag the limb handles on a KO'd or Impact Play target (right-click handle: reset limb, /slappy forcegrab reset: clear all)."
            : "[Slappy & Grabby] force grab OFF (repositioned limbs stay put until reset or STOP ALL).");
    }

    internal void ClearForceGrab(bool keepMode = false) {
        if(!keepMode) forceGrabOn = false;
        forceGrabDrag = null;
        forceLimbOverrides.Clear();
    }

    private bool CanForceGrabActor(nint actor) {
        if(actor == 0 || !ObjectAlive(actor)) return false;
        if(actor == testClone) return (fightDummyOn && fightDummy.Down) || (fightDps.Active && fightDps.Target == actor) || IsInDpsWith(actor);
        if(!FightDpsAllowPairs) return false;
        return IsActorDown(actor) || (fightDps.Active && fightDps.Target == actor && fightDps.Accepted);
    }

    private nint ForceGrabTargetActor() {
        var aimed = Targets.Target?.Address ?? 0;
        if(aimed != 0) {
            aimed = PairOfCopy(aimed) is var real and not 0 ? real : aimed;
            if(CanForceGrabActor(aimed)) return aimed;
        }
        if(fightDps.Active && CanForceGrabActor(fightDps.Target)) return fightDps.Target;
        if(testClone != 0 && CanForceGrabActor(testClone)) return testClone;
        return 0;
    }

    private unsafe void UpdateForceGrab() {
        // Prune overrides for dead or no-longer-eligible actors
        if(forceLimbOverrides.Count > 0) {
            foreach(var key in forceLimbOverrides.Keys.ToArray())
                if(!ObjectAlive(key.Actor) || (!IsActorDown(key.Actor) && !(fightDps.Active && fightDps.Target == key.Actor) && !IsInDpsWith(key.Actor)))
                    forceLimbOverrides.Remove(key);
        }
        if(!forceGrabOn || GameGui.GameUiHidden) { forceGrabDrag = null; return; }
        var actor = ForceGrabTargetActor();
        if(actor == 0) return;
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
            if(hovered && mouseDown && forceGrabDrag == null)
                forceGrabDrag = (actor, i, world, mouse, endTurn);
        }
    }

    /// <summary>Render hook (after ApplyFight, before ApplyDps): applies IK limb overrides onto the skeleton.</summary>
    private unsafe void ApplyForceGrabLimbs(nint onlyActor = 0) {
        if(forceLimbOverrides.Count == 0) return;
        var byActor = new Dictionary<nint, List<(int Limb, ForceLimbOverride Over)>>();
        foreach(var ((actor, limb), over) in forceLimbOverrides) {
            if(onlyActor != 0 && actor != onlyActor) continue;
            if(!ObjectAlive(actor)) continue;
            if(!byActor.TryGetValue(actor, out var list)) byActor[actor] = list = new List<(int, ForceLimbOverride)>(4);
            list.Add((limb, over));
        }
        foreach(var (actor, list) in byActor) {
            var pose = Pose(actor, out _);
            if(pose == null || pose->ModelInSync == 0 || pose->Skeleton == null) continue;
            var body = HandBody(actor);
            var count = Math.Min(Math.Min(pose->Skeleton->Bones.Length, pose->ModelPose.Length), Math.Min(pose->LocalPose.Length, pose->Skeleton->ReferencePose.Length));
            if(count <= 0 || count > 4096) continue;
            var alreadyPosed = fightDpsBodyPosed.Contains(actor);
            var before = new Dictionary<int, hkQsTransformf>(32);
            var bases = new Dictionary<int, hkQsTransformf>(32);
            foreach(var (limb, _) in list) {
                var upper = BoneIndex(body, pose, ForceLimbs[limb].Upper);
                if(upper < 0) continue;
                foreach(var idx in Subtree(body, pose, upper)) {
                    if(idx < 0 || idx >= count) continue;
                    var bone = BoneAt(pose, idx, hkaPose.PropagateOrNot.DontPropagate);
                    if(bone == null) continue;
                    if(!alreadyPosed) {
                        var start = StartOf(body, idx, *bone);
                        *bone = start;
                        bases[idx] = start;
                    } else {
                        bases[idx] = body.Last.TryGetValue(idx, out var last) && last.Valid ? last.Base : *bone;
                    }
                    before[idx] = *bone;
                }
            }
            foreach(var (limb, over) in list) {
                var (_, upper, lower, end) = ForceLimbs[limb];
                ReachLimb(body, pose, upper, lower, end, over.LocalTarget, over.EndTurnLocal);
            }
            foreach(var idx in bases.Keys) {
                var bone = BoneAt(pose, idx, hkaPose.PropagateOrNot.DontPropagate);
                if(bone != null) body.Last[idx] = new Written { Valid = true, Base = bases[idx], Result = *bone };
            }
            MoveHungSkeletons(actor, pose, before);
        }
    }

    // ---------------------------------------------------------------- render posing for Impact Play

    /// <summary>Called inside ApplyFight() to pose Dom swings and Sub flinches/struggling during Impact Play.</summary>
    private unsafe void ApplyFightDps(double now) {
        fightDpsBodyPosed.Clear();
        if(!fightDps.Active || !fightDps.Accepted) return;
        var self = SelfActor();
        if(self != null && fightDps.IsDom) {
            var swingT = (float)(now - fightDps.AttackAt);
            var swinging = fightDps.AttackKind >= 0 && fightDps.AttackKind < FightMoves.Length && swingT >= 0 &&
                           swingT < FightMoves[fightDps.AttackKind].Wind + FightMoves[fightDps.AttackKind].Out + FightMoves[fightDps.AttackKind].Hold + FightMoves[fightDps.AttackKind].Back;
            if(swinging) {
                var domSide = new FightSide { AttackCount = fightDps.AttackCount, AttackKind = fightDps.AttackKind, AttackAt = fightDps.AttackAt };
                PoseDomImpactSwing(self.Address, domSide, swingT);
            }
        }
        // Subtle struggle / squirm on the receiver if they are not already posed by FightFall this frame
        if(fightDps.Target != 0 && ObjectAlive(fightDps.Target) && !IsActorDown(fightDps.Target)) {
            var flinchT = (float)(now - fightDps.FlinchAt);
            var flinching = flinchT >= 0 && flinchT < 0.35f;
            var struggling = now < fightDps.StruggleUntil;
            if(flinching || struggling) PoseSubImpactReaction(fightDps.Target, flinchT, flinching, struggling, now);
        }
    }

    private unsafe void PoseDomImpactSwing(nint actor, FightSide f, float swingT) {
        var pose = Pose(actor, out _);
        if(pose == null || pose->ModelInSync == 0 || pose->Skeleton == null) return;
        var body = HandBody(actor);
        var count = Math.Min(Math.Min(pose->Skeleton->Bones.Length, pose->ModelPose.Length), Math.Min(pose->LocalPose.Length, pose->Skeleton->ReferencePose.Length));
        if(count <= 0 || count > 4096) return;
        var starts = new hkQsTransformf[count];
        var before = new Dictionary<int, hkQsTransformf>(count);
        for(var i = 0; i < count; i++) {
            var bone = BoneAt(pose, i, hkaPose.PropagateOrNot.DontPropagate);
            if(bone == null) return;
            starts[i] = StartOf(body, i, *bone);
            *bone = starts[i];
            before[i] = starts[i];
        }
        var touched = new HashSet<int>();
        // When penetrating, avoid twisting the lower waist heavily so pelvis/shaft alignment stays steady
        var waist = IsInDpsWith(actor) ? BoneIndex(body, pose, "j_sebo_b") : BoneIndex(body, pose, "j_sebo_a");
        FightSwing(body, pose, f, swingT, waist, touched);
        foreach(var index in touched) {
            if(index < 0 || index >= count) continue;
            var bone = BoneAt(pose, index, hkaPose.PropagateOrNot.DontPropagate);
            if(bone != null) body.Last[index] = new Written { Valid = true, Base = starts[index], Result = *bone };
        }
        MoveHungSkeletons(actor, pose, before);
        fightDpsBodyPosed.Add(actor);
    }

    private unsafe void PoseSubImpactReaction(nint actor, float flinchT, bool flinching, bool struggling, double now) {
        var pose = Pose(actor, out _);
        if(pose == null || pose->ModelInSync == 0 || pose->Skeleton == null) return;
        var body = HandBody(actor);
        var count = Math.Min(Math.Min(pose->Skeleton->Bones.Length, pose->ModelPose.Length), Math.Min(pose->LocalPose.Length, pose->Skeleton->ReferencePose.Length));
        if(count <= 0 || count > 4096) return;
        var starts = new hkQsTransformf[count];
        var before = new Dictionary<int, hkQsTransformf>(count);
        for(var i = 0; i < count; i++) {
            var bone = BoneAt(pose, i, hkaPose.PropagateOrNot.DontPropagate);
            if(bone == null) return;
            starts[i] = StartOf(body, i, *bone);
            *bone = starts[i];
            before[i] = starts[i];
        }
        var touched = new HashSet<int>();
        const float deg = MathF.PI / 180f;
        var spine = BoneIndex(body, pose, "j_sebo_b");
        var neck = BoneIndex(body, pose, "j_kubi");
        if(flinching) {
            var k = 1f - flinchT / 0.35f;
            FightTurnAt(body, pose, spine, Vector3.UnitX, -10f * deg * k * k * Math.Clamp(fightDps.FlinchSize, 0.2f, 2f), touched);
            FightTurnAt(body, pose, neck, Vector3.UnitX, -8f * deg * k * k * Math.Clamp(fightDps.FlinchSize, 0.2f, 2f), touched);
        }
        if(struggling) {
            var sq = MathF.Sin((float)(now * 9.0));
            FightTurnAt(body, pose, spine, Vector3.UnitZ, sq * 6f * deg, touched);
            FightTurnAt(body, pose, neck, Vector3.UnitY, MathF.Cos((float)(now * 7.0)) * 9f * deg, touched);
        }
        foreach(var index in touched) {
            if(index < 0 || index >= count) continue;
            var bone = BoneAt(pose, index, hkaPose.PropagateOrNot.DontPropagate);
            if(bone != null) body.Last[index] = new Written { Valid = true, Base = starts[index], Result = *bone };
        }
        MoveHungSkeletons(actor, pose, before);
        fightDpsBodyPosed.Add(actor);
    }

    // ---------------------------------------------------------------- sync & pair consent scaffold

    internal sealed class FightDpsRemoteSide {
        public bool Active;
        public string TargetIdent = string.Empty;
        public int AttackCount = -1, AttackKind;
        public int StrikeCount = -1, StrikeKind;
        public string StrikeOn = string.Empty;
        public readonly HashSet<string> Accepts = new();
        public readonly HashSet<string> Denies = new();
    }

    private bool FightDpsAccepted(string uid) {
        if(fightDpsDenied.TryGetValue(uid, out var until) && until > DateTime.UtcNow) return false;
        if(fightDpsOnce.Contains(uid)) return true;
        foreach(var p in config.SyncPairs) if(p.Uid == uid) return p.FightDpsOk;
        return AutoPrefForUid(uid)?.FightDpsOk ?? config.DefFightDpsOk;
    }

    private void UpdateFightDpsAsk(double now) {
        if(fightDpsAsking.Length == 0) return;
        if(!remotes.TryGetValue(fightDpsAsking, out var remote) || remote.Owner == 0 || now - fightDpsAskedAt > 30 || !remote.FightDps.Active) { fightDpsAsking = string.Empty; return; }
        if(handsAsking.Length > 0 || leashAsking.Length > 0 || undressAsking != null || fightAsking.Length > 0 || dpsAsking.Length > 0) return;
        var name = NameOf(remote.Owner);
        var answer = ConsentPrompt("fightdps", remote, name, "wants to enable Impact Play (Dom combat, no HP bars) during DPS.");
        if(answer == ConsentChoice.Always) {
            if(config.SyncPairs.FirstOrDefault(p => p.Uid == fightDpsAsking) is { } pair) pair.FightDpsOk = true;
            else if(AutoPrefMakeForUid(fightDpsAsking, name) is { } auto) auto.FightDpsOk = true;
            else fightDpsOnce.Add(fightDpsAsking);
            Save();
            fightDpsAsking = string.Empty;
        } else if(answer == ConsentChoice.Once) {
            fightDpsOnce.Add(fightDpsAsking);
            fightDpsAsking = string.Empty;
        } else if(answer == ConsentChoice.Deny) {
            fightDpsDenied[fightDpsAsking] = DateTime.UtcNow.AddSeconds(20);
            fightDpsAsking = string.Empty;
        }
    }

    private string FightDpsState() {
        if(!FightDpsAllowPairs) return string.Empty;
        if(!fightDps.Active && fightDpsDenied.Count == 0 && fightDpsOnce.Count == 0) return string.Empty;
        var sb = new StringBuilder(",\"fd\":{");
        sb.Append("\"on\":").Append(fightDps.Active ? 1 : 0);
        if(fightDps.Active && fightDps.TargetIdent.Length > 0) {
            sb.Append(",\"to\":\"").Append(fightDps.TargetIdent).Append('"');
            sb.Append(",\"a\":[").Append(fightDps.AttackCount).Append(',').Append(fightDps.AttackKind).Append(']');
            if(fightDpsStrikeCount > 0 && fightDpsStrikeOn.Length > 0)
                sb.Append(",\"x\":[").Append(fightDpsStrikeCount).Append(',').Append(fightDpsStrikeKind).Append(",\"").Append(fightDpsStrikeOn).Append("\"]");
        }
        var mine = MyIdent();
        var okList = new List<string>();
        var noList = new List<string>();
        foreach(var r in remotes.Values) {
            if(r.Owner == 0 || !r.FightDps.Active || r.FightDps.TargetIdent != mine) continue;
            if(IdentOf(r.Owner) is not { Length: > 0 } ident) continue;
            if(fightDpsDenied.TryGetValue(r.Uid, out var until) && until > DateTime.UtcNow) noList.Add(ident);
            else if(FightDpsAccepted(r.Uid)) okList.Add(ident);
        }
        if(okList.Count > 0) sb.Append(",\"ok\":[\"").Append(string.Join("\",\"", okList)).Append("\"]");
        if(noList.Count > 0) sb.Append(",\"no\":[\"").Append(string.Join("\",\"", noList)).Append("\"]");
        return sb.Append('}').ToString();
    }

    private void ReceiveFightDps(RemotePlayer remote, JsonElement d) {
        var side = remote.FightDps;
        side.Accepts.Clear();
        side.Denies.Clear();
        if(!FightDpsAllowPairs || !d.TryGetProperty("fd", out var fd) || fd.ValueKind != JsonValueKind.Object) {
            side.Active = false;
            side.TargetIdent = string.Empty;
            return;
        }
        side.Active = Int(fd, "on", 0) == 1;
        side.TargetIdent = Str(fd, "to");
        var now = clock.Elapsed.TotalSeconds;
        var mine = MyIdent();
        if(fd.TryGetProperty("a", out var a) && a.ValueKind == JsonValueKind.Array && a.GetArrayLength() >= 2 &&
           a[0].TryGetInt32(out var swings) && a[1].TryGetInt32(out var atkKind)) {
            side.AttackCount = swings;
            side.AttackKind = atkKind is 0 or 1 ? atkKind : 0;
        }
        if(fd.TryGetProperty("x", out var x) && x.ValueKind == JsonValueKind.Array && x.GetArrayLength() >= 3 &&
           x[0].TryGetInt32(out var strikes) && x[1].TryGetInt32(out var struckKind)) {
            side.StrikeCount = strikes;
            side.StrikeKind = struckKind is 0 or 1 ? struckKind : 0;
            side.StrikeOn = Str(fd, "to");
            if(x[2].ValueKind == JsonValueKind.String && x[2].GetString() is { Length: > 0 and <= 96 } hitWho) side.StrikeOn = hitWho;
        }
        if(fd.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.Array)
            foreach(var o in ok.EnumerateArray()) if(o.ValueKind == JsonValueKind.String && o.GetString() is { Length: > 0 and <= 96 } s) side.Accepts.Add(s);
        if(fd.TryGetProperty("no", out var no) && no.ValueKind == JsonValueKind.Array)
            foreach(var o in no.EnumerateArray()) if(o.ValueKind == JsonValueKind.String && o.GetString() is { Length: > 0 and <= 96 } s) side.Denies.Add(s);
        if(side.Active && side.TargetIdent == mine && !FightDpsAccepted(remote.Uid) &&
           !(fightDpsDenied.TryGetValue(remote.Uid, out var until) && until > DateTime.UtcNow) && fightDpsAsking.Length == 0) {
            fightDpsAsking = remote.Uid;
            fightDpsAskedAt = now;
        }
    }
}
