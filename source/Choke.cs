using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Text.Json;

namespace GrabbySlappy;

// Choking your target (/slappy choke, the Choke tile, or Alt-grabbing a throat skin point): 1 hand by default
// (leaving the other free) or 2 hands wrapped round their neck (j_kubi), crouching in place when they're low or
// knocked out (KissLegs.cs). Drives reactive faces and gasps (not during oral DPS). Never for Lalafell; pairs are asked first.
public sealed partial class Plugin {
    private const float ChokeWithin = 1.25f;   // (metres flat at size 1 - a little more than hug for crouching over a KO'd target)
    internal nint chokeOn;
    internal bool chokeAccepted;
    internal int chokeCount = 1;
    private string chokeTargetIdent = string.Empty;
    private double chokeAskedAt = -100;
    private string chokeAsking = string.Empty;
    private double chokePromptAt;
    private readonly HashSet<string> chokeOnce = new();
    private readonly Dictionary<string, DateTime> chokeDenied = new();
    private readonly HandHold?[] chokeHands = new HandHold?[2];
    private double chokeNextReactAt;
    private double chokeNextMoanAt;
    private nint manualChokeVictimWas;
    private double manualChokeNextReactAt;

    // /slappy choke [1 | 2 | off]: toggle choking the target (or test copy) with 1 or 2 hands.
    internal void ChokeCommand(string arg = "") {
        if(!config.Enabled) { Say("[Slappy & Grabby] plugin is off."); return; }
        if(SelfLalafell) { ChokeRelease(); Say("[Slappy & Grabby] choke isn't available for Lalafell."); return; }
        var trimmed = arg.Trim();
        if(trimmed.Equals("off", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("stop", StringComparison.OrdinalIgnoreCase)) {
            ChokeRelease();
            return;
        }
        var explicitCount = false;
        var wantCount = config.ChokeTwoHands ? 2 : 1;
        if(trimmed.Equals("1", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("one", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("1h", StringComparison.OrdinalIgnoreCase)) {
            wantCount = 1;
            explicitCount = true;
        } else if(trimmed.Equals("2", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("two", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("2h", StringComparison.OrdinalIgnoreCase)) {
            wantCount = 2;
            explicitCount = true;
        } else if(trimmed.Length > 0) {
            Say("[Slappy & Grabby] usage: /slappy choke [1 | 2 | off]");
            return;
        }

        if(Objects.LocalPlayer is not { } self) return;
        var targetAddr = Targets.Target?.Address ?? 0;
        if(targetAddr != 0) targetAddr = PairOfCopy(targetAddr) is var real && real != 0 ? real : targetAddr;
        if(targetAddr == 0 && testClone != 0 && ObjectAlive(testClone)) targetAddr = testClone;

        if(chokeOn != 0 && (!explicitCount || wantCount == chokeCount) && (targetAddr == 0 || targetAddr == chokeOn)) {
            ChokeRelease();
            return;
        }
        if(targetAddr == 0 || targetAddr == self.Address || !ObjectAlive(targetAddr)) {
            Say("[Slappy & Grabby] target someone (or spawn your test copy in /slappy dev) to choke.");
            return;
        }
        if(LalaGuard(targetAddr)) {
            Say("[Slappy & Grabby] choke isn't available for Lalafell.");
            return;
        }
        if(targetAddr != testClone && RemoteFor(targetAddr) == null) {
            Say($"[Slappy & Grabby] {NameOf(targetAddr)} isn't synced with you.");
            return;
        }
        if(TouchRefused(targetAddr)) {
            Say("[Slappy & Grabby] their Touch permission is turned off for you.");
            return;
        }
        if(!ChokeNear(self.Address, targetAddr)) {
            Say("[Slappy & Grabby] get right by them to choke them.");
            return;
        }

        // (switching hand count mid-choke keeps the current consent)
        if(chokeOn == targetAddr && chokeAccepted) {
            ChokeStart(targetAddr, wantCount);
            return;
        }

        chokeOn = targetAddr;
        chokeCount = wantCount;
        chokeTargetIdent = IdentOf(targetAddr) ?? string.Empty;
        chokeAskedAt = clock.Elapsed.TotalSeconds;
        chokeAccepted = false;

        if(targetAddr == testClone) {
            chokeAccepted = true;
            ChokeStart(targetAddr, wantCount);
            return;
        }

        Say($"[Slappy & Grabby] requested to choke {NameOf(targetAddr)} - waiting for their opt-in.");
    }

    // Switches an active choke between 1-hand and 2-hand grips.
    internal void ChokeToggleHands() {
        if(chokeOn == 0 || !chokeAccepted || !ObjectAlive(chokeOn) || LalaGuard(chokeOn)) return;
        ChokeStart(chokeOn, chokeCount == 2 ? 1 : 2);
    }

    // Current choked victim and choker (including manual throat Alt-grabs), or false if none.
    internal bool ActiveChokeActors(out nint victim, out nint choker) {
        victim = 0;
        choker = 0;
        if(!config.Enabled || !config.ChokeReactions) return false;
        var me = SelfActor()?.Address ?? 0;
        if(chokeOn != 0 && chokeAccepted && ObjectAlive(chokeOn) && !LalaGuard(chokeOn)) {
            victim = chokeOn;
            choker = me;
            return true;
        }
        if(me != 0) {
            for(var s = 0; s < 2; s++) {
                var h = hands[s];
                if(h == null || h.Releasing || h.Choke || !IsChokeHold(h, me) || !ObjectAlive(h.Actor)) continue;
                victim = h.Actor;
                choker = me;
                return true;
            }
        }
        return false;
    }

    private bool ChokeInOral(nint actor) {
        foreach(var (_, on, which, _) in dpsNow)
            if(on == actor && which == 2) return true;
        return false;
    }

    private bool ChokeNear(nint self, nint target) {
        if(!ObjectAlive(self) || !ObjectAlive(target)) return false;
        Vector3 a = ActorAt(self), b = ActorAt(target);
        Root(self, out _, out _, out var sa); Root(target, out _, out _, out var sb);
        var flat = MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
        return flat <= ChokeWithin * MathF.Max(1f, (sa.Y + sb.Y) / 2f) && MathF.Abs(a.Y - b.Y) < 2.0f;
    }

    private bool ChokeConsentAllowedForHold(nint target) {
        if(target == 0 || LalaGuard(target) || TouchRefused(target)) return false;
        if(chokeOn == target && chokeAccepted) return true;
        if(target == testClone) return true;
        if(RemoteFor(target) is { } r) {
            var mine = MyIdent();
            if(r.Choke.Denies.Contains(mine)) return false;
            return r.Choke.Accepts.Contains(mine);
        }
        return false;
    }

    internal void ChokeRelease() {
        for(var s = 0; s < 2; s++) {
            if(chokeHands[s] is { } h && hands[s] == h) h.Releasing = true;
            chokeHands[s] = null;
        }
        chokeOn = 0;
        chokeAccepted = false;
        chokeTargetIdent = string.Empty;
        chokeAsking = string.Empty;
        ReleaseFeaturePrompt("choke");
        chokeNextReactAt = 0;
        chokeNextMoanAt = 0;
    }

    private void ChokeStart(nint who, int count) {
        if(LalaGuard(who)) { ChokeRelease(); return; }
        count = Math.Clamp(count, 1, 2);
        RequestSkin(who);
        var neckWorld = TargetNeckWorld(who, out var forwardWorld, out var upWorld, out var scaleY);
        var useLeft = count == 2;
        var useRight = count == 2;
        if(count == 1) {
            var rightBusy = hands[1] is { Releasing: false, Choke: false };
            var leftBusy = hands[0] is { Releasing: false, Choke: false };
            if(rightBusy && !leftBusy) useLeft = true;
            else useRight = true;
        }

        void Place(int side, int role) {
            var keepWeight = hands[side] is { Choke: true, Actor: var prevActor, Releasing: false } prev && prevActor == who ? prev.Weight : 0f;
            var hold = new HandHold {
                Side = side,
                Actor = who,
                Zone = ZoneDef.SkinZone,
                SurfaceWorld = neckWorld,
                OutwardWorld = forwardWorld,
                UpWorld = upWorld,
                HasTarget = true,
                Weight = keepWeight,
                Size = scaleY,
                Choke = true,
                ChokeRole = role,
            };
            StartGrip(hold, neckWorld);
            hands[side] = hold;
            chokeHands[side] = hold;
        }

        void ReleaseSide(int side) {
            if(chokeHands[side] is { } h && hands[side] == h) h.Releasing = true;
            chokeHands[side] = null;
        }

        if(useLeft) Place(0, count == 2 ? -1 : 0);
        else ReleaseSide(0);
        if(useRight) Place(1, count == 2 ? 1 : 0);
        else ReleaseSide(1);

        chokeOn = who;
        chokeCount = count;
        var now = clock.Elapsed.TotalSeconds;
        // Trigger an immediate gasp/startle expression as the hand wraps around the throat.
        if(config.ChokeReactions) FaceDrive(who, 0.55f, 4);
        chokeNextReactAt = now + 1.2 + random.NextDouble() * 0.8;
        chokeNextMoanAt = now + 0.7;
    }

    private unsafe Vector3 TargetNeckWorld(nint who, out Vector3 forwardWorld, out Vector3 upWorld, out float scaleY) {
        forwardWorld = Vector3.UnitZ;
        upWorld = Vector3.UnitY;
        scaleY = 1f;
        if(!Root(who, out var at, out var turn, out var scale)) return ActorAt(who) + Vector3.UnitY * 1.2f;
        scaleY = MathF.Max(scale.Y, 0.01f);
        skins.TryGetValue(who, out var cloud);
        if(NeckRing(who, cloud, out var center, out var axis, out var radius, out var forward, out _)) {
            forwardWorld = SafeNormal(Vector3.Transform(forward, turn), Vector3.UnitZ);
            upWorld = SafeNormal(Vector3.Transform(axis, turn), Vector3.UnitY);
            return at + Vector3.Transform((center + forward * radius) * scale, turn);
        }
        forwardWorld = SafeNormal(Vector3.Transform(Vector3.UnitZ, turn), Vector3.UnitZ);
        return at + Vector3.UnitY * 1.25f * scaleY;
    }

    // Every frame: consent prompts, range checks, gasps and faces.
    private void UpdateChoke() {
        // Fast path when idle and no manual throat grab reactions are running.
        if(chokeOn == 0 && chokeAsking.Length == 0) {
            if(config.Enabled && config.ChokeReactions && ActiveChokeActors(out var manualVictim, out _)) {
                var t = clock.Elapsed.TotalSeconds;
                if(manualVictim != manualChokeVictimWas || t >= manualChokeNextReactAt) {
                    manualChokeVictimWas = manualVictim;
                    manualChokeNextReactAt = t + 1.6 + random.NextDouble() * 1.4;
                    FaceDrive(manualVictim, 0.45f, 4);
                }
            } else {
                manualChokeVictimWas = 0;
            }
            return;
        }
        manualChokeVictimWas = 0;

        var now = clock.Elapsed.TotalSeconds;
        if(chokeOn != 0 && (!config.Enabled || SelfLalafell || Objects.LocalPlayer is not { } self || !ObjectAlive(chokeOn) ||
           LalaGuard(chokeOn) || !ChokeNear(self.Address, chokeOn) || TouchRefused(chokeOn))) {
            ChokeRelease();
            return;
        }

        if(chokeOn != 0 && chokeOn != testClone) {
            if(RemoteFor(chokeOn) is { } r) {
                var mine = MyIdent();
                if(!chokeAccepted) {
                    if(r.Choke.Denies.Contains(mine)) { Say($"[Slappy & Grabby] {NameOf(chokeOn)} declined choke."); ChokeRelease(); return; }
                    if(r.Choke.Accepts.Contains(mine)) { chokeAccepted = true; ChokeStart(chokeOn, chokeCount); }
                    else if(now - chokeAskedAt > 40) { Say($"[Slappy & Grabby] no answer from {NameOf(chokeOn)}."); ChokeRelease(); return; }
                } else if(r.Choke.Denies.Contains(mine)) {
                    Say($"[Slappy & Grabby] {NameOf(chokeOn)} opted out of choke.");
                    ChokeRelease();
                    return;
                }
            } else {
                Say($"[Slappy & Grabby] {NameOf(chokeOn)} is no longer synced with you.");
                ChokeRelease();
                return;
            }
        }

        UpdateChokeAsk(now);

        if(chokeOn == 0 || !chokeAccepted) return;
        var held = false;
        for(var s = 0; s < 2; s++) if(chokeHands[s] is { Releasing: false } h && hands[s] == h) held = true;
        if(!held) { ChokeRelease(); return; }

        if(config.ChokeReactions) {
            if(now >= chokeNextReactAt) {
                chokeNextReactAt = now + 1.5 + random.NextDouble() * 1.4;
                FaceDrive(chokeOn, 0.55f, 4);
            }
            // (no gasp audio during oral DPS; the face still runs)
            if(now >= chokeNextMoanAt) {
                chokeNextMoanAt = now + 2.4 + random.NextDouble() * 2.0;
                if(!ChokeInOral(chokeOn)) ChokePlayGasp(chokeOn);
            }
        }
    }

    private void ChokePlayGasp(nint actor) {
        if(LalaGuard(actor)) return;
        var (enabled, voice, volume, _) = MoanSettingsOf(actor);
        if(!enabled && actor == testClone && config.MoanOn) {
            voice = MyMoanVoice();
            volume = config.MoanVolume;
            enabled = true;
        }
        if(!enabled || volume <= 0.001f || !DpsSoundHeard(actor)) return;
        var family = MoanFamilies[Math.Clamp(voice, 0, MoanFamilies.Length - 1)];
        var takes = MoanTakes(family);
        if(takes == 0) return;
        var name = $"{family}_{random.Next(1, takes + 1)}";
        PlaySound(name, HeadWorld(actor), Math.Clamp(volume * 0.7f, 0f, 1.5f), fx: PlapSettingsOf(actor).Echo, voice: true, far: HeardWithin(mainConfig.MoanFar, 13f));
    }

    private bool ChokeAccepted(string uid) =>
        FeatureAccepted(uid, chokeOnce, chokeDenied, p => p.ChokeOk, a => a.ChokeOk, config.DefChokeOk);

    private void UpdateChokeAsk(double now) {
        if(chokeAsking.Length == 0 || SelfLalafell) { chokeAsking = string.Empty; ReleaseFeaturePrompt("choke"); return; }
        if(!remotes.TryGetValue(chokeAsking, out var remote) || remote.Owner == 0 || DrawnLalafell(remote.Owner) ||
           now - chokePromptAt > 30 || !remote.Choke.Active) {
            chokeAsking = string.Empty;
            ReleaseFeaturePrompt("choke");
            return;
        }
        if(AnyOtherConsentAsking("choke") || !ClaimFeaturePrompt("choke")) return;
        var name = NameOf(remote.Owner);
        var answer = ConsentPrompt("choke", remote, name, "wants to wrap their hand(s) around your neck.");
        ResolveConsentChoice(answer, chokeAsking, name, chokeOnce, chokeDenied,
            p => p.ChokeOk = true, a => a.ChokeOk = true, () => { chokeAsking = string.Empty; ReleaseFeaturePrompt("choke"); });
    }

    private string ChokeConsentState() {
        if(SelfLalafell) return string.Empty;
        var mine = MyIdent();
        Func<RemotePlayer, bool> askingMe = r => r.Choke.Active && r.Choke.TargetIdent == mine;
        if(chokeOn == 0 && !HasConsentReplies(askingMe, chokeDenied, ChokeAccepted)) return string.Empty;
        var sb = new StringBuilder(",\"ck\":{");
        sb.Append("\"on\":").Append(chokeOn != 0 ? 1 : 0);
        if(chokeOn != 0 && chokeTargetIdent.Length > 0) sb.Append(",\"to\":\"").Append(chokeTargetIdent).Append('"');
        AppendConsentReplies(sb, askingMe, chokeDenied, ChokeAccepted);
        return sb.Append('}').ToString();
    }

    private void ReceiveChokeConsent(RemotePlayer remote, JsonElement d) {
        var side = remote.Choke;
        side.Accepts.Clear();
        side.Denies.Clear();
        if(SelfLalafell || DrawnLalafell(remote.Owner) ||
           !d.TryGetProperty("ck", out var ck) || ck.ValueKind != JsonValueKind.Object) {
            side.Active = false;
            side.TargetIdent = string.Empty;
            return;
        }
        side.Active = Int(ck, "on", 0) == 1;
        side.TargetIdent = Str(ck, "to");
        ReadConsentReplies(ck, side);
        var mine = MyIdent();
        if(side.Active && side.TargetIdent == mine && !ChokeAccepted(remote.Uid) &&
           !(chokeDenied.TryGetValue(remote.Uid, out var until) && until > DateTime.UtcNow) && chokeAsking.Length == 0) {
            if(config.AutoDenyChoke && !config.DefChokeOk) {
                chokeDenied[remote.Uid] = DateTime.UtcNow.AddSeconds(20);
            } else {
                chokeAsking = remote.Uid;
                chokePromptAt = clock.Elapsed.TotalSeconds;
            }
        }
    }
}
