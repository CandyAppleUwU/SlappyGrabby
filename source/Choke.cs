using System;
using System.Numerics;

namespace GrabbySlappy;

// Choking your target (/slappy choke, the Choke tile): aligns 1 hand (default, leaving the other hand free for
// /slappy impactplay or grabs) or 2 hands cleanly around their neck cylinder (j_kubi) with in-place auto-crouch
// when they're low/knocked out and optional gasped reactions.
// Phase 1 targets the dev test copy (testClone); flipping ChokeAllowPairs = true enables live synced pairs.
public sealed partial class Plugin {
    internal bool ChokeAllowPairs = false;

    private const float ChokeWithin = 1.25f;   // metres flat distance at size 1 (slightly more than hug for crouching over KO'd targets)
    internal nint chokeOn;
    internal int chokeCount = 1;
    private readonly HandHold?[] chokeHands = new HandHold?[2];
    private double chokeNextReactAt;
    private double chokeNextMoanAt;

    /// <summary>/slappy choke [1 | 2 | off]: toggle choking the target (or test copy) with 1 or 2 hands.</summary>
    internal void ChokeCommand(string arg = "") {
        if(!config.Enabled) { Say("[Slappy & Grabby] plugin is off."); return; }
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
        if(targetAddr != testClone && !ChokeAllowPairs) {
            Say("[Slappy & Grabby] choke is currently in test-copy mode (/slappy dev -> Make a copy of me).");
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
        ChokeStart(targetAddr, wantCount);
    }

    /// <summary>Switches an active choke cleanly between 1-hand and 2-hand grips.</summary>
    internal void ChokeToggleHands() {
        if(chokeOn == 0 || !ObjectAlive(chokeOn)) return;
        ChokeStart(chokeOn, chokeCount == 2 ? 1 : 2);
    }

    private bool ChokeNear(nint self, nint target) {
        if(!ObjectAlive(self) || !ObjectAlive(target)) return false;
        Vector3 a = ActorAt(self), b = ActorAt(target);
        Root(self, out _, out _, out var sa); Root(target, out _, out _, out var sb);
        var flat = MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
        return flat <= ChokeWithin * MathF.Max(1f, (sa.Y + sb.Y) / 2f) && MathF.Abs(a.Y - b.Y) < 2.0f;
    }

    /// <summary>Smoothly releases any active choke holds and clears reaction state.</summary>
    internal void ChokeRelease() {
        for(var s = 0; s < 2; s++) {
            if(chokeHands[s] is { } h && hands[s] == h) h.Releasing = true;
            chokeHands[s] = null;
        }
        chokeOn = 0;
        chokeNextReactAt = 0;
        chokeNextMoanAt = 0;
    }

    private void ChokeStart(nint who, int count) {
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
        chokeNextReactAt = now + 0.35;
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

    /// <summary>Every UI frame: validates choke range/consent and drives optional gasped reactions.</summary>
    private void UpdateChoke() {
        if(chokeOn == 0) return;
        var held = false;
        for(var s = 0; s < 2; s++) if(chokeHands[s] is { Releasing: false } h && hands[s] == h) held = true;
        if(!held || !config.Enabled || Objects.LocalPlayer is not { } self || !ObjectAlive(chokeOn) ||
           !ChokeNear(self.Address, chokeOn) || TouchRefused(chokeOn) || (chokeOn != testClone && !ChokeAllowPairs)) {
            ChokeRelease();
            return;
        }
        if(config.ChokeReactions && !DrawnLalafell(chokeOn)) {
            var now = clock.Elapsed.TotalSeconds;
            if(now >= chokeNextReactAt) {
                chokeNextReactAt = now + 1.6 + random.NextDouble() * 1.4;
                FaceDrive(chokeOn, 0.45f, 3);
            }
            if(now >= chokeNextMoanAt) {
                chokeNextMoanAt = now + 2.4 + random.NextDouble() * 2.0;
                ChokePlayGasp(chokeOn);
            }
        }
    }

    private void ChokePlayGasp(nint actor) {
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
}
