using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;

namespace GrabbySlappy;

// Impact Play (/slappy impactplay): started during an active DPS by the Dom, with no HP bars or KO prompt.
// Light Punch (key 1), plus Kick (key 2) during oral DPS only; heavy attacks are excluded. Hits trigger slap sound,
// flinches, jiggle, toys, moans (skipped during oral DPS) and reactive faces. Reuses scratch buffers on render frames.
// Never for Lalafell; pairs are asked first.
public sealed partial class Plugin {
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

    internal sealed class FightDpsRemoteSide : FeatureConsentSide {
        public int AttackCount = -1, AttackKind;
        public int StrikeCount = -1, StrikeKind;
        public string StrikeOn = string.Empty;
    }

    private const int ImpactPlayMoveSlots = 2;   // 0 = Punch, 1 = Kick (oral DPS only); Heavy attacks (2-3) excluded
    internal readonly FightDpsSession fightDps = new();
    private readonly double[] fightDpsReadyAt = new double[ImpactPlayMoveSlots];
    private double fightDpsBusyUntil;
    private readonly bool[] fightDpsKeyWas = new bool[ImpactPlayMoveSlots], fightDpsKeyPressed = new bool[ImpactPlayMoveSlots];
    private Vector2? fightDpsBarDrag;
    private string fightDpsAsking = string.Empty;
    private double fightDpsAskedAt;
    private readonly HashSet<string> fightDpsOnce = new();
    private readonly Dictionary<string, DateTime> fightDpsDenied = new();
    private int fightDpsStrikeCount, fightDpsStrikeKind;
    private string fightDpsStrikeOn = string.Empty;

    // Reusable scratch buffers for zero-allocation render posing during swings/flinches.
    private readonly FightSide impactDomSide = new();
    private hkQsTransformf[] impactStartsScratch = Array.Empty<hkQsTransformf>();
    private readonly Dictionary<int, hkQsTransformf> impactBeforeScratch = new(128);
    private readonly HashSet<int> impactTouchedScratch = new(64);

    /// <summary>True when Impact Play is currently active (used to hide fight HP bars).</summary>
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

    private bool ImpactPlayIsDown(nint actor) {
        if(actor == 0) return false;
        if(fightMe.Down && SelfActor() is { } me && me.Address == actor) return true;
        if(fightDummyOn && fightDummy.Down && actor == testClone) return true;
        return RemoteFor(actor) is { } r && r.Fight.In && r.Fight.Down;
    }

    private bool ImpactPlayInDps(nint actor) {
        if(actor == 0) return false;
        foreach(var (from, on, _, _) in dpsNow)
            if(from == actor || on == actor) return true;
        foreach(var m in myDps)
            if(m.Target == actor) return true;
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
        if(SelfLalafell) {
            Say("[Slappy & Grabby] impact play isn't available for Lalafell.");
            return;
        }
        if(NoFollowHere || Conditions[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat] || Client.IsGPosing) {
            Say("[Slappy & Grabby] no impact play in a duty, PvP, combat or GPose.");
            return;
        }
        if(FightActive) {
            Say("[Slappy & Grabby] finish or leave the regular fight first (/slappy fight leave).");
            return;
        }
        var target = FindImpactPlayPartner(self.Address);
        if(target == 0) {
            Say("[Slappy & Grabby] start DPS with your test copy (or target) first, then run /slappy impactplay.");
            return;
        }
        if(DrawnLalafell(target)) {
            Say("[Slappy & Grabby] impact play isn't available for Lalafell.");
            return;
        }
        if(target != testClone && RemoteFor(target) == null) {
            Say($"[Slappy & Grabby] {NameOf(target)} isn't synced with you.");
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
            if(other == 0 || other == me || DrawnLalafell(other)) continue;
            if(other == aimed) return other;
            if(fallback == 0) fallback = other;
        }
        foreach(var m in myDps) {
            if(m.Target == 0 || m.Target == me || DrawnLalafell(m.Target)) continue;
            if(m.Target == aimed) return m.Target;
            if(fallback == 0) fallback = m.Target;
        }
        return fallback;
    }

    internal void StartImpactPlayAsDom(nint target) {
        if(target == 0 || !ObjectAlive(target) || LalaGuard(target)) return;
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
        fightDpsStrikeOn = string.Empty;
        Array.Clear(fightDpsReadyAt);
        Array.Clear(fightDpsKeyPressed);

        if(target == testClone) {
            fightDps.Accepted = true;
            fightDps.WasAccepted = true;
            Say("[Slappy & Grabby] impact play active as Dom (no HP bars) - strike with the bar or key 1 (2 for kick in oral).");
            return;
        }

        // Live pair consent request.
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
        Array.Clear(fightDpsKeyPressed);
        if(was && why.Length > 0) Say($"[Slappy & Grabby] {why}");
    }

    internal void FightDpsStopAll() {
        FightDpsStop(string.Empty);
        fightDpsAsking = string.Empty;
        ReleaseFeaturePrompt("fightdps");
        var mine = MyIdent();
        foreach(var remote in remotes.Values) {
            if(remote.FightDps.Active && remote.FightDps.TargetIdent == mine) {
                fightDpsDenied[remote.Uid] = DateTime.UtcNow.AddSeconds(20);
                fightDpsOnce.Remove(remote.Uid);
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
        // Subtle Dom effort expression on swing throw.
        if(SelfActor() is { } me) FaceDrive(me.Address, 0.4f, 3);
    }

    /// <summary>Every UI frame: handles opt-in prompts, processes strike inputs, and draws the compact Impact Play bar.</summary>
    private void UpdateFightDps() {
        // Fast path when Impact Play is completely idle.
        if(!fightDps.Active && fightDpsAsking.Length == 0) return;

        var now = clock.Elapsed.TotalSeconds;
        var self = Objects.LocalPlayer;
        if(self == null || SelfLalafell || NoFollowHere || Client.IsGPosing || Conditions[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat]) {
            if(fightDps.Active) FightDpsStop("impact play ended.");
            fightDpsAsking = string.Empty;
            ReleaseFeaturePrompt("fightdps");
            return;
        }

        // Validate active session still has an alive partner in DPS.
        if(fightDps.Active) {
            if(fightDps.Target == 0 || !ObjectAlive(fightDps.Target) || DrawnLalafell(fightDps.Target) || !ImpactPlayInDps(fightDps.Target)) {
                FightDpsStop("impact play ended (DPS stopped).");
            } else if(fightDps.Target != testClone) {
                if(RemoteFor(fightDps.Target) is { } r) {
                    var mine = MyIdent();
                    if(!fightDps.Accepted) {
                        if(r.FightDps.Denies.Contains(mine)) FightDpsStop($"{NameOf(fightDps.Target)} declined impact play.");
                        else if(r.FightDps.Accepts.Contains(mine)) { fightDps.Accepted = true; fightDps.WasAccepted = true; }
                        else if(now - fightDps.AskedAt > 40) FightDpsStop($"no answer from {NameOf(fightDps.Target)}.");
                    } else if(r.FightDps.Denies.Contains(mine)) {
                        FightDpsStop($"{NameOf(fightDps.Target)} opted out of impact play.");
                    }
                } else {
                    FightDpsStop($"{NameOf(fightDps.Target)} is no longer synced with you.");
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

        UpdateFightDpsAsk(now);
    }

    private void FightDpsLandHit(nint attacker, nint victim, int kind, double now, bool fromRemote = false) {
        if(!ObjectAlive(victim)) return;
        // Attacker decides reach (generous close-combat grappling reach while locked in DPS).
        if(!fromRemote && !FightReaches(attacker, victim, MathF.Max(FightMoves[kind].Reach, 2.8f), false)) return;

        const float speed = 0.9f;
        const float flinch = 1.15f;

        if(!fromRemote) {
            fightDpsStrikeCount++;
            fightDpsStrikeKind = kind;
            fightDpsStrikeOn = IdentOf(victim) ?? string.Empty;
        }

        // 1. Impact / slap sound.
        try {
            if(SlapTakes() > 0 && Root(victim, out var hitAt, out _, out _))
                PlaySoundOf("slap", SlapTakes(), hitAt + Vector3.UnitY, 0.72f);
        } catch(Exception) { }

        // 2. Physical flinch & occasional struggle on the receiver.
        if(victim == testClone) {
            fightDummy.FlinchAt = now;
            fightDummy.FlinchSize = flinch;
        } else if(fromRemote) {
            fightMe.FlinchAt = now;
            fightMe.FlinchSize = flinch;
        } else if(RemoteFor(victim) is { } r) {
            r.Fight.FlinchAt = now;
            r.Fight.FlinchSize = flinch;
        }
        if(!fromRemote) {
            fightDps.FlinchAt = now;
            fightDps.FlinchSize = flinch;
            if(random.NextDouble() < 0.45) fightDps.StruggleUntil = now + 0.8;
        }

        // 3. Body impact (ReactImpact) + flesh jiggle + toy integration.
        if(Root(attacker, out var fromAt, out _, out _) && Root(victim, out var toAt, out _, out _)) {
            var push = SafeNormal(toAt - fromAt, Vector3.UnitZ);
            var run = JiggleRunOf(victim, now);
            JiggleImpact(victim, true, push, speed);
            ReactImpact(victim, run, true, push, speed);
            ToyHitNote(ToyHit.Slap, attacker, victim, speed);
        }

        // 4. Moans & reactive facial expression (single FaceImpact — MoanImpact already calls FaceImpact internally).
        if(ImpactPlayOralWith(victim)) FaceImpact(victim, speed);
        else MoanImpact(victim, attacker, speed);
    }

    private void DrawFightDpsBar(double now) {
        if(GameGui.GameUiHidden) return;
        var viewport = ImGui.GetMainViewport();
        var scale = UiScale;
        var style = ImGui.GetStyle();
        var moveCount = ImpactPlayOralWith(fightDps.Target) ? 2 : 1;
        var button = new Vector2(62, 54) * scale;
        var small = new Vector2(24 * scale, button.Y);
        var bar = new Vector2(button.X * moveCount + small.X * 2 + style.ItemSpacing.X * (moveCount + 1) + style.WindowPadding.X * 2, button.Y + style.WindowPadding.Y * 2);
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
            else if(fightDpsBarDrag is { } dropped)
                fightDpsBarDrag = Vector2.Clamp(dropped, viewport.Pos, viewport.Pos + viewport.Size - bar);
            if(ImGui.IsItemHovered() && !ImGui.IsItemActive()) PluginTip.Text("Drag to move the Impact Play bar.");

            for(var i = 0; i < moveCount; i++) {
                ImGui.SameLine();
                if(FightDpsAttackButton(i, button, now)) FightDpsUse(i);
            }

            ImGui.SameLine();
            if(ImGui.Button("X##fdleave", small)) FightDpsStop("impact play ended.");
            if(ImGui.IsItemHovered()) PluginTip.Text("End Impact Play.");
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
        if(hovered) PluginTip.Text($"{move.Name} [{FightKeyNames[which]}]\nTriggers flinch, impact sound, jiggle, moan & face reaction (no HP bar).");
        return pressed;
    }

    // ---------------------------------------------------------------- render posing for Impact Play

    /// <summary>Called inside ApplyFight() to pose Dom swings and Sub flinches/struggling during Impact Play.</summary>
    private unsafe void ApplyFightDps(double now) {
        if(!fightDps.Active || !fightDps.Accepted || SelfLalafell || DrawnLalafell(fightDps.Target)) return;
        var self = SelfActor();
        if(self != null && fightDps.IsDom) {
            var swingT = (float)(now - fightDps.AttackAt);
            var swinging = fightDps.AttackKind >= 0 && fightDps.AttackKind < FightMoves.Length && swingT >= 0 &&
                           swingT < FightMoves[fightDps.AttackKind].Wind + FightMoves[fightDps.AttackKind].Out + FightMoves[fightDps.AttackKind].Hold + FightMoves[fightDps.AttackKind].Back;
            if(swinging) {
                impactDomSide.AttackCount = fightDps.AttackCount;
                impactDomSide.AttackKind = fightDps.AttackKind;
                impactDomSide.AttackAt = fightDps.AttackAt;
                PoseImpactActor(self.Address, isDom: true, flinchT: 0f, flinching: false, struggling: false, swingT, now);
            }
        }
        // Subtle struggle / squirm on the receiver if not already posed by FightFall or far from camera.
        if(fightDps.Target != 0 && ObjectAlive(fightDps.Target) && !ImpactPlayIsDown(fightDps.Target) && !FarFromCamera(fightDps.Target)) {
            var flinchT = (float)(now - fightDps.FlinchAt);
            var flinching = flinchT >= 0 && flinchT < 0.35f;
            var struggling = now < fightDps.StruggleUntil;
            if(flinching || struggling) PoseImpactActor(fightDps.Target, isDom: false, flinchT, flinching, struggling, swingT: 0f, now);
        }
    }

    /// <summary>Shared zero-allocation bone pose helper for Dom swings and Sub flinches/struggling.</summary>
    private unsafe void PoseImpactActor(nint actor, bool isDom, float flinchT, bool flinching, bool struggling, float swingT, double now) {
        var pose = Pose(actor, out _);
        if(pose == null || pose->ModelInSync == 0 || pose->Skeleton == null) return;
        var body = HandBody(actor);
        var count = Math.Min(Math.Min(pose->Skeleton->Bones.Length, pose->ModelPose.Length), Math.Min(pose->LocalPose.Length, pose->Skeleton->ReferencePose.Length));
        if(count <= 0 || count > 4096) return;

        if(impactStartsScratch.Length < count) impactStartsScratch = new hkQsTransformf[count];
        impactBeforeScratch.Clear();
        impactTouchedScratch.Clear();

        for(var i = 0; i < count; i++) {
            var bone = BoneAt(pose, i, hkaPose.PropagateOrNot.DontPropagate);
            if(bone == null) return;
            var start = StartOf(body, i, *bone);
            impactStartsScratch[i] = start;
            *bone = start;
            impactBeforeScratch[i] = start;
        }

        if(isDom) {
            // Avoid twisting the lower waist while penetrating so pelvis/shaft alignment stays steady.
            var waist = ImpactPlayInDps(actor) ? BoneIndex(body, pose, "j_sebo_b") : BoneIndex(body, pose, "j_sebo_a");
            FightSwing(body, pose, impactDomSide, swingT, waist, impactTouchedScratch);
        } else {
            const float deg = MathF.PI / 180f;
            var spine = BoneIndex(body, pose, "j_sebo_b");
            var neck = BoneIndex(body, pose, "j_kubi");
            if(flinching) {
                var k = 1f - flinchT / 0.35f;
                var amt = k * k * Math.Clamp(fightDps.FlinchSize, 0.2f, 2f);
                FightTurnAt(body, pose, spine, Vector3.UnitX, -10f * deg * amt, impactTouchedScratch);
                FightTurnAt(body, pose, neck, Vector3.UnitX, -8f * deg * amt, impactTouchedScratch);
            }
            if(struggling) {
                FightTurnAt(body, pose, spine, Vector3.UnitZ, MathF.Sin((float)(now * 9.0)) * 6f * deg, impactTouchedScratch);
                FightTurnAt(body, pose, neck, Vector3.UnitY, MathF.Cos((float)(now * 7.0)) * 9f * deg, impactTouchedScratch);
            }
        }

        foreach(var index in impactTouchedScratch) {
            if(index < 0 || index >= count) continue;
            var bone = BoneAt(pose, index, hkaPose.PropagateOrNot.DontPropagate);
            if(bone != null) body.Last[index] = new Written { Valid = true, Base = impactStartsScratch[index], Result = *bone };
        }
        MoveHungSkeletons(actor, pose, impactBeforeScratch);
    }

    // ---------------------------------------------------------------- sync & consent

    private bool FightDpsAccepted(string uid) =>
        FeatureAccepted(uid, fightDpsOnce, fightDpsDenied, p => p.FightDpsOk, a => a.FightDpsOk, config.DefFightDpsOk);

    private void UpdateFightDpsAsk(double now) {
        if(fightDpsAsking.Length == 0 || SelfLalafell) { fightDpsAsking = string.Empty; ReleaseFeaturePrompt("fightdps"); return; }
        if(!remotes.TryGetValue(fightDpsAsking, out var remote) || remote.Owner == 0 || DrawnLalafell(remote.Owner) ||
           now - fightDpsAskedAt > 30 || !remote.FightDps.Active) { fightDpsAsking = string.Empty; ReleaseFeaturePrompt("fightdps"); return; }
        if(AnyOtherConsentAsking("fightdps") || !ClaimFeaturePrompt("fightdps")) return;
        var name = NameOf(remote.Owner);
        var answer = ConsentPrompt("fightdps", remote, name, "wants to start impact play with you during DPS.");
        ResolveConsentChoice(answer, fightDpsAsking, name, fightDpsOnce, fightDpsDenied,
            p => p.FightDpsOk = true, a => a.FightDpsOk = true, () => { fightDpsAsking = string.Empty; ReleaseFeaturePrompt("fightdps"); });
    }

    private string FightDpsState() {
        if(SelfLalafell) return string.Empty;
        var mine = MyIdent();
        Func<RemotePlayer, bool> askingMe = r => r.FightDps.Active && r.FightDps.TargetIdent == mine;
        if(!fightDps.Active && !HasConsentReplies(askingMe, fightDpsDenied, FightDpsAccepted)) return string.Empty;
        var sb = new StringBuilder(",\"fdp\":{");
        sb.Append("\"on\":").Append(fightDps.Active ? 1 : 0);
        if(fightDps.Active && fightDps.TargetIdent.Length > 0 && !DrawnLalafell(fightDps.Target)) {
            sb.Append(",\"to\":\"").Append(fightDps.TargetIdent).Append('"');
            if(fightDps.Accepted) {
                sb.Append(",\"a\":[").Append(fightDps.AttackCount).Append(',').Append(fightDps.AttackKind).Append(']');
                if(fightDpsStrikeCount > 0 && fightDpsStrikeOn.Length > 0)
                    sb.Append(",\"x\":[").Append(fightDpsStrikeCount).Append(',').Append(fightDpsStrikeKind).Append(",\"").Append(fightDpsStrikeOn).Append("\"]");
            }
        }
        AppendConsentReplies(sb, askingMe, fightDpsDenied, FightDpsAccepted);
        return sb.Append('}').ToString();
    }

    private void ReceiveFightDps(RemotePlayer remote, JsonElement d) {
        var side = remote.FightDps;
        side.Accepts.Clear();
        side.Denies.Clear();
        if(SelfLalafell || DrawnLalafell(remote.Owner) || !d.TryGetProperty("fdp", out var fd) || fd.ValueKind != JsonValueKind.Object) {
            side.Active = false;
            side.TargetIdent = string.Empty;
            side.AttackCount = side.StrikeCount = -1;
            return;
        }
        side.Active = Int(fd, "on", 0) == 1;
        side.TargetIdent = Str(fd, "to");
        var mine = MyIdent();
        if(fd.TryGetProperty("a", out var a) && a.ValueKind == JsonValueKind.Array && a.GetArrayLength() >= 2 &&
           a[0].TryGetInt32(out var swings) && a[1].TryGetInt32(out var atkKind)) {
            side.AttackCount = swings;
            side.AttackKind = atkKind is 0 or 1 ? atkKind : 0;
        }
        if(fd.TryGetProperty("x", out var x) && x.ValueKind == JsonValueKind.Array && x.GetArrayLength() >= 3 &&
           x[0].TryGetInt32(out var strikes) && x[1].TryGetInt32(out var struckKind)) {
            var hitWho = x[2].ValueKind == JsonValueKind.String && x[2].GetString() is { Length: > 0 and <= 96 } who ? who : side.TargetIdent;
            var safeKind = struckKind is 0 or 1 ? struckKind : 0;
            // (ignore the first packet seen so joining mid-session doesn't replay a stale hit)
            if(side.StrikeCount >= 0 && strikes > side.StrikeCount && side.Active && hitWho == mine &&
               FightDpsAccepted(remote.Uid) && remote.Owner != 0 && SelfActor() is { } self) {
                FightDpsLandHit(remote.Owner, self.Address, safeKind, clock.Elapsed.TotalSeconds, fromRemote: true);
            }
            side.StrikeCount = strikes;
            side.StrikeKind = safeKind;
            side.StrikeOn = hitWho;
        } else if(side.StrikeCount < 0) side.StrikeCount = 0;
        ReadConsentReplies(fd, side);
        if(side.Active && side.TargetIdent == mine && !FightDpsAccepted(remote.Uid) &&
           !(fightDpsDenied.TryGetValue(remote.Uid, out var until) && until > DateTime.UtcNow) && fightDpsAsking.Length == 0) {
            if(config.AutoDenyFightDps && !config.DefFightDpsOk) fightDpsDenied[remote.Uid] = DateTime.UtcNow.AddSeconds(20);
            else { fightDpsAsking = remote.Uid; fightDpsAskedAt = clock.Elapsed.TotalSeconds; }
        }
    }
}
