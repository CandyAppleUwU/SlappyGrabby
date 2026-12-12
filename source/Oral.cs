using System;
using System.Collections.Generic;
using System.Numerics;
using OralSet = (bool Bob, float BobSpeed, float BobFrom, float BobTo, bool Lick, float LickSpeed, float LickLength, bool Tongue, float LickVolume);

namespace GrabbySlappy;

// DPS into the mouth, the mouth's own part of it - as the one whose mouth it is has it set (their settings, sent to their
// pairs). On a penis (one showing): the head bobs back and forth along it by itself, between two depths - the bend
// (Dps.cs) and the mouth (MouthFace.cs) make the rest from how deep it goes: the sucks, gags, moans, the throat. No penis
// showing: the mouth goes to the pussy and licks up and down along it, tongue out - a wet sound now and then, moans from
// the one licked. Leant as a kiss is (KissLean), where a kiss is in the frame. On every screen, for everyone's mouth:
// the speeds and depths are synced - where each one is in its bob or lick isn't (each screen runs its own).
public sealed partial class Plugin {
    // ---- the settings: yours, a pair's as sent

    /// <summary>One's settings for it, each in range.</summary>
    private static OralSet OralSettingsOf(Settings c) =>
        OralClamped((c.OralBob, c.OralBobSpeed, c.OralBobFrom, c.OralBobTo, c.OralLick, c.OralLickSpeed, c.OralLickLength, c.OralTongue, c.OralLickVolume));

    private static OralSet OralClamped(OralSet o) {
        static float In(float v, float low, float high, float otherwise) => float.IsFinite(v) ? Math.Clamp(v, low, high) : otherwise;
        // (the depths: from 2% of it in to 95% - the deepest at least 2% past the shallowest)
        var from = In(o.BobFrom, 0.02f, 0.93f, 0.15f);
        return (o.Bob, In(o.BobSpeed, 10f, 120f, 40f), from, MathF.Max(In(o.BobTo, 0.02f, 0.95f, 0.6f), from + 0.02f),
            o.Lick, In(o.LickSpeed, 10f, 150f, 50f), In(o.LickLength, 0.01f, 0.1f, 0.04f), o.Tongue, In(o.LickVolume, 0f, 2f, 1f));
    }

    /// <summary>Whose settings move a mouth: yours for yours; a pair's as they sent them (an older version sends none:
    /// none of it for them); anyone else's (an NPC, your test copy, a GPose actor) as you have it.</summary>
    private OralSet OralSetOf(nint actor) {
        if(SelfActor() is { } me && me.Address == actor) return OralSettingsOf(config);
        if(RemoteFor(actor) is { } remote) return remote.Oral ?? default;
        return OralSettingsOf(config);
    }

    /// <summary>The mouth on this one is on a pussy, not a shaft: no shaft bones at all - or a woman with no penis drawn
    /// (the bones alone aren't one - IVCS has them always; not known yet: a pussy still). A man with the bones: a shaft,
    /// shown or not (dressed, it's hidden).</summary>
    private bool OralLickOf(nint from) => from != 0 && (!DpsChain(from, out _) || (DrawnFemale(from) && PenisShown(from) != true));

    // ---- every frame (UI): who's bobbing, who's licking - and how, as the mouth's owner has it

    // (made on the UI's side, read by the bone update - never changed once made)
    internal (nint From, nint On, bool Lick, DpsHole MouthHole, DpsHole? Pussy, OralSet Set)[] oralNow = Array.Empty<(nint, nint, bool, DpsHole, DpsHole?, OralSet)>();
    private bool oralLickingMe;

    /// <summary>Your mouth's on a pussy right now (the settings' lit dropdown) - whether it licks or not.</summary>
    internal bool LickingNow() => oralLickingMe;

    private void UpdateOral() {
        var self = SelfActor()?.Address ?? 0;
        List<(nint, nint, bool, DpsHole, DpsHole?, OralSet)>? now = null;
        var licking = false;
        foreach(var (from, on, which, hole) in dpsNow) {
            if(which != 2 || from == 0 || on == 0 || from == on) continue;
            var lick = OralLickOf(from);
            if(lick && on == self && self != 0) licking = true;
            var set = OralSetOf(on);
            if(lick ? !set.Lick : !set.Bob) continue;   // (that one's off)
            (now ??= new()).Add((from, on, lick, hole, lick ? DpsHoleFor(from, 0) : null, set));
        }
        oralLickingMe = licking;
        if(now != null) oralNow = now.ToArray();
        else if(oralNow.Length > 0) oralNow = Array.Empty<(nint, nint, bool, DpsHole, DpsHole?, OralSet)>();
    }

    // ---- the bone update

    private sealed class OralRun {
        public float Phase;           // (where in its bob / lick it is, radians - this screen's own)
        public float Weight;          // (how far into it: eased in, and out once it's over)
        public bool Lick;
        public DpsHole MouthHole = null!;
        public DpsHole? Pussy;
        public OralSet Set;
        public int Frame;             // (the last frame it was going)
    }
    private readonly Dictionary<(nint From, nint On), OralRun> oralRuns = new();
    private readonly List<(nint From, nint On)> oralScratch = new();
    private readonly HashSet<nint> oralPosedOn = new();

    private const float OralEase = 0.4f;     // (s to ease in, and out)
    private const float OralLickTop = 0.65f; // (of each lick: the way up - the rest back down)

    /// <summary>(Render, in the kiss's place - before the shafts are bent: they bend to where the mouth's gone.) Each
    /// mouth's bob or lick, leant to.</summary>
    private void ApplyOral() {
        var list = oralNow;
        if(list.Length == 0 && oralRuns.Count == 0) return;
        var dt = Math.Clamp(lastDt, 0f, 0.1f);
        // (the ones going: their latest - a new one, or one turned from a bob to a lick or back, starts from nothing)
        foreach(var o in list) {
            if(o.From == 0 || o.On == 0 || o.From == o.On) continue;
            if(!oralRuns.TryGetValue((o.From, o.On), out var run) || run.Lick != o.Lick) {
                if(oralRuns.Count > 32) oralRuns.Clear();
                oralRuns[(o.From, o.On)] = run = new OralRun();
            }
            run.Lick = o.Lick; run.MouthHole = o.MouthHole; run.Pussy = o.Pussy; run.Set = o.Set; run.Frame = renderFrame;
        }
        oralScratch.Clear();
        foreach(var key in oralRuns.Keys) oralScratch.Add(key);
        oralPosedOn.Clear();
        foreach(var key in oralScratch) {
            var run = oralRuns[key];
            var (from, on) = key;
            var going = run.Frame == renderFrame;
            if(!ObjectAlive(from) || !ObjectAlive(on)) { oralRuns.Remove(key); continue; }
            // (kissing: the kiss has the head; a Lalafell: none of it; one mouth, one at a time - the first)
            if(kissWeight.ContainsKey(on) || DrawnLalafell(on) || DrawnLalafell(from) || oralPosedOn.Contains(on)) {
                // (let go meanwhile: eased back in after, not snapped back at full)
                run.Weight = MathF.Max(0f, run.Weight - dt / OralEase);
                if(!going) oralRuns.Remove(key);
                continue;
            }
            try {
                // where it is in it: on by as many a minute as set - the top of each lick passed, heard
                var speed = run.Lick ? run.Set.LickSpeed : run.Set.BobSpeed;
                var before = run.Phase / (2f * MathF.PI);
                var after = before + dt * Math.Clamp(speed, 1f, 200f) / 60f;
                var topped = MathF.Floor(after - OralLickTop) > MathF.Floor(before - OralLickTop);
                after -= MathF.Floor(after);
                run.Phase = float.IsFinite(after) ? after * 2f * MathF.PI : 0f;
                var u = run.Phase / (2f * MathF.PI);
                // where the mouth goes
                Vector3 goal, facing = Vector3.Zero;
                var tilt = Vector2.Zero;
                var s = 0f;
                bool found, inReach = true;
                if(run.Lick) {
                    s = u < OralLickTop ? SmoothStep(Math.Clamp(u / OralLickTop, 0f, 1f)) : 1f - SmoothStep(Math.Clamp((u - OralLickTop) / (1f - OralLickTop), 0f, 1f));
                    found = OralLickGoal(from, run, s, out goal, out facing);
                    tilt = new Vector2(0f, (s - 0.5f) * 16f);   // (a small nod with each lick)
                } else found = OralBobGoal(from, on, run, out goal, out inReach);
                // (eased in while it's going and in reach - out once it's over, or out of reach)
                var want = going && found && inReach;
                run.Weight = Math.Clamp(run.Weight + (want ? 1f : -1f) * dt / OralEase, 0f, 1f);
                if(run.Weight <= 0f && !going) { oralRuns.Remove(key); continue; }
                if(!found || run.Weight <= 0.001f) continue;
                var w = SmoothStep(run.Weight);
                oralPosedOn.Add(on);
                // (the legs: licking, down to it as a kiss gets down - their own "crouch and kneel to kiss"; still down on
                // the knees from a kiss: kept there and leant from, not knelt again on top of the lean after)
                var legs = kissStances.ContainsKey(on) || (run.Lick && KissCrouchOf(on));
                // (too far to lean to: nothing this frame - no tongue, no licks heard; eased in again from nothing once near)
                if(!KissLean(on, goal, facing, w, tilt, 1f, legs)) { run.Weight = 0f; continue; }
                if(!run.Lick) continue;
                // the mouth: ajar, the tongue out as far as the lick's up
                if(!mouthStates.TryGetValue(on, out var m)) {
                    if(mouthStates.Count > 16) mouthStates.Clear();
                    mouthStates[on] = m = new MouthState();
                }
                m.Want = 0.3f * w;
                m.Deep = 0f;
                m.Throat = 0f;
                m.Tongue = (run.Set.Tongue ? 0.6f + 0.4f * s : 0f) * w;
                m.Pull = 0f;      // (nothing pulled out of it: no cheeks drawn in from a shaft before)
                m.LastIn = -1f;
                m.Seen = clock.Elapsed.TotalSeconds;
                // (inside NaN: a lick - MouthFace.cs)
                if(topped && w > 0.5f) mouthStrokes.Enqueue((from, on, Math.Clamp(run.Set.LickSpeed / 100f, 0.2f, 1.5f), float.NaN));
            } catch(Exception ex) { Log.Warning($"[oral] {ex.Message}"); }
        }
    }

    /// <summary>Bobbing: where the lips go for the mouth to be as far down the shaft as the bob has it now - along the
    /// line from the shaft's base to the mouth. <paramref name="inReach"/>: the mouth near enough the shaft (as the bend
    /// has it).</summary>
    private unsafe bool OralBobGoal(nint from, nint on, OralRun run, out Vector3 goal, out bool inReach) {
        goal = default;
        inReach = false;
        // (how long it is: as the bend last measured it - not bent yet, not known)
        if(!dpsShaftMetres.TryGetValue(from, out var length) || !(length > 0.01f) || !float.IsFinite(length)) return false;
        var pose = Pose(from, out _);
        if(pose == null || pose->ModelInSync == 0 || !Root(from, out var rootAt, out var rootTurn, out var rootScale)) return false;
        // the shaft's base: as the game has it (not the last bend)
        if(!DpsChain(from, out var chain) || chain.Length == 0 || !PeekModel(pose, chain[0], out var bone)) return false;
        var model = ToVector(StartOf(HandBody(from), chain[0], bone).Translation);
        var baseAt = rootAt + Vector3.Transform(model * rootScale, rootTurn);
        // the mouth now: where the shaft goes in, and where a lean puts the lips
        if(!DpsHoleWorld(on, 2, run.MouthHole, out var entry, out var way) || !KissMouthWorld(on, out var lips)) return false;
        var toEntry = entry - baseAt;
        var far = toEntry.Length();
        if(!float.IsFinite(far)) return false;
        inReach = far <= 2.2f * length;   // (as far as the bend reaches)
        var along = far > 0.02f ? toEntry / far : SafeNormal(way, Vector3.UnitZ);
        // (as deep as it is now: between the two depths, eased at each end)
        var depth = length * (run.Set.BobFrom + (run.Set.BobTo - run.Set.BobFrom) * (0.5f - 0.5f * MathF.Cos(run.Phase)));
        var wanted = baseAt + along * (length - depth);
        goal = lips + (wanted - entry);
        return float.IsFinite(goal.X) && float.IsFinite(goal.Y) && float.IsFinite(goal.Z);
    }

    /// <summary>Licking: where the lips go - on the pussy, along its slit as far as the lick's got (back to front between
    /// the legs), held off the skin about as far as the tongue reaches; and which way the skin there faces.</summary>
    private unsafe bool OralLickGoal(nint from, OralRun run, float s, out Vector3 goal, out Vector3 facing) {
        goal = facing = default;
        if(run.Pussy == null || !DpsHoleWorld(from, 0, run.Pussy, out var at, out var way)) return false;
        var pose = Pose(from, out _);
        if(pose == null || pose->ModelInSync == 0 || !Root(from, out _, out var rootTurn, out _)) return false;
        // (the body's own directions there: the hips turned as they are from how they rest - lying down, bent over)
        var rootUp = Vector3.Transform(Vector3.UnitY, rootTurn);
        var lean = Quaternion.Identity;
        var hips = BoneIndex(HandBody(from), pose, "j_kosi");
        if(Read(pose, hips, out _, out var hipsTurn) && ReferenceModelTurn(pose, hips, out var rest)) {
            lean = Quaternion.Normalize(hipsTurn * Quaternion.Inverse(rest));
            if(!float.IsFinite(lean.W)) lean = Quaternion.Identity;
        }
        Vector3 Body(Vector3 v) => Vector3.Transform(Vector3.Transform(v, lean), rootTurn);
        // (the slit: across the way in, in the body's middle plane - the way in heads up inside the body, so "up the
        // body" itself would be nearly along it; toward the front, where a lick ends)
        var slit = Vector3.Cross(way, Body(Vector3.UnitX));
        if(Vector3.Dot(slit, Body(Vector3.UnitZ) + Body(Vector3.UnitY)) < 0f) slit = -slit;
        slit = slit.LengthSquared() > 1e-6f && float.IsFinite(slit.X) ? Vector3.Normalize(slit) : rootUp;
        goal = at + slit * ((s - 0.5f) * run.Set.LickLength) - way * (run.Set.Tongue ? 0.012f : 0.004f);
        facing = -way;
        return float.IsFinite(goal.X) && float.IsFinite(goal.Y) && float.IsFinite(goal.Z) && float.IsFinite(facing.X) && facing.LengthSquared() > 1e-6f;
    }
}
