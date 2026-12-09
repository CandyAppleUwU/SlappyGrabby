using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;

namespace GrabbySlappy;

// Jiggle under DPS: soft flesh simulated on top of the animation, both bodies. Each soft part a weight a few centimetres
// along its bone, pulled after it by a spring (how fast it bounces back, how soon that dies down); how far the weight
// trails is the part's movement - a swing, a slide, a twist - rounded off near its most. Impacts - the shaft's base
// reaching the opening, one per thrust - shove every part (spread over 4 frames, so it reads as a shove, not a snap), as
// hard as the two closed in. The belly swells instead: on the one being entered it follows how deep the shaft is - up
// going in, held while inside, down coming out - with a wobble on each impact. The giver's doesn't.
public sealed partial class Plugin {
    private enum JiggleKind { Thigh, Breast, Butt }
    internal const int JiggleBreasts = 0, JiggleButt = 1, JiggleThighs = 2, JiggleBelly = 3;
    internal static readonly string[] JiggleNames = { "Breasts", "Butt", "Thighs", "Belly" };

    /// <summary>A soft part: its bone, which side (-1 left, 1 right), its spring (Hz, damping), how much of the lag is
    /// used, how hard an impact shoves it, how far along the bone the weight hangs (m), its most (degrees - or m, a
    /// slide), its twist on an impact (degrees: taken / given) and that twist's own spring (Hz), its strength (taken /
    /// given) and which setting it's under.</summary>
    private readonly record struct JiggleSpec(string Bone, JiggleKind Kind, int Side, float Hz, float Damp, float Use, float Kick, float Tip, float Most,
        float SpinTaken, float SpinGiven, float SpinHz, float StrengthTaken, float StrengthGiven, int Setting);

    private static readonly JiggleSpec[] JiggleSpecs = {
        new("j_asi_a_l", JiggleKind.Thigh, -1, 6f, 0.35f, 1.5f, 1f, 0.25f, 8f, 20f, 15f, 3.5f, 1.2f, 1.2f, JiggleThighs),
        new("j_asi_a_r", JiggleKind.Thigh, 1, 6f, 0.35f, 1.5f, 1f, 0.25f, 8f, 20f, 15f, 3.5f, 1.2f, 1.2f, JiggleThighs),
        new("iv_c_mune_l", JiggleKind.Breast, -1, 1.6f, 0.22f, 0.55f, 1f, 0.08f, 35f, 8f, 8f, 1.8f, 1.25f, 1.25f, JiggleBreasts),
        new("iv_c_mune_r", JiggleKind.Breast, 1, 1.6f, 0.22f, 0.55f, 1f, 0.08f, 35f, 8f, 8f, 1.8f, 1.25f, 1.25f, JiggleBreasts),
        new("iv_shiri_l", JiggleKind.Butt, -1, 2f, 0.35f, 1.5f, 1f, 0.10f, 0.10f, 32f, 20f, 2f, 1f, 0.5f, JiggleButt),
        new("iv_shiri_r", JiggleKind.Butt, 1, 2f, 0.35f, 1.5f, 1f, 0.10f, 0.10f, 32f, 20f, 2f, 1f, 0.5f, JiggleButt),
    };
    private static readonly float[] JiggleSpread = { 0.35f, 0.35f, 0.2f, 0.1f };
    private const float JiggleRandom = 0.3f;
    private const float JiggleButtTilt = 12f;          // (degrees, at the slide's most)
    private const float JiggleBellyMost = 0.2f;        // (how much wider, at 100%)
    private const float JiggleBellyTaken = 3f;
    private const float JiggleBellyAcross = 0.3f;     // (to the sides at most - as wide as 300% got)
    private const float JiggleBellyHz = 3f, JiggleBellyDamp = 0.35f;

    private sealed class JigglePart {
        public bool On;
        public Vector3 Lag, LagSpeed, TipWas, TipSpeed;
        public float Spin, SpinSpeed;
        public readonly Vector3[] Push = new Vector3[4];
        public readonly float[] SpinPush = new float[4];
        public int Head;
    }

    private sealed class JiggleRun {
        public double Seen;
        public bool Taken;                 // (being entered, the last we knew: the bigger twists, the belly by depth)
        public float Depth = -1f;          // (how deep the shaft is in, 0 to 1, this frame - -1: not being entered)
        public float Swell, Pulse, PulseSpeed;
        public readonly float[] PulsePush = new float[4];
        public int PulseHead;
        public readonly JigglePart[] Parts = new JigglePart[JiggleSpecs.Length];
        public readonly ReactSpring Upper = new(), Hips = new();   // (the whole body taking it - React.cs)
        public JiggleRun() { for(var i = 0; i < Parts.Length; i++) Parts[i] = new JigglePart(); }
    }

    private sealed class JiggleThrust {
        public float FarWas = float.NaN, Top, Fastest;
        public double LastImpact;
    }

    private readonly Dictionary<nint, JiggleRun> jiggleRuns = new();
    private readonly Dictionary<(nint From, nint On), JiggleThrust> jiggleThrusts = new();
    private readonly Dictionary<(nint Pose, int Index), Written> jiggleWritten = new();

    private string JiggleState() {
        if(!config.DpsOn || SelfLalafell) return string.Empty;
        var s = JiggleSettings(config);
        var (from, to) = BellyDepths(config);
        return FormattableString.Invariant($",\"jg\":[{s[0]:0.##},{s[1]:0.##},{s[2]:0.##},{s[3]:0.##}],\"jgd\":[{from:0.###},{to:0.###}]");
    }

    private static void ReceiveJiggle(RemotePlayer remote, JsonElement d) {
        if(!d.TryGetProperty("jg", out var list) || list.ValueKind != JsonValueKind.Array) { remote.Jiggle = null; return; }
        var got = new float[4];
        var i = 0;
        foreach(var v in list.EnumerateArray()) {
            if(i >= 4) break;
            got[i] = v.ValueKind == JsonValueKind.Number && v.TryGetSingle(out var f) && float.IsFinite(f) ? Math.Clamp(f, 0f, JiggleMostOf(i)) : 1f;
            i++;
        }
        remote.Jiggle = i == 4 ? got : null;
        remote.BellyDepth = null;
        if(d.TryGetProperty("jgd", out var depth) && depth.ValueKind == JsonValueKind.Array && depth.GetArrayLength() == 2 &&
           depth[0].ValueKind == JsonValueKind.Number && depth[0].TryGetSingle(out var a) && float.IsFinite(a) &&
           depth[1].ValueKind == JsonValueKind.Number && depth[1].TryGetSingle(out var b) && float.IsFinite(b))
            remote.BellyDepth = (Math.Clamp(a, 0f, BellyDeepest), Math.Clamp(b, 0f, BellyDeepest));
    }

    internal const float BellyDeepest = 0.6f;   // (m: as deep as the belly's depth settings go)

    /// <summary>Where the belly starts to swell and where it's swollen all the way (m of the shaft in).</summary>
    private static (float From, float To) BellyDepths(Settings config) {
        var from = Math.Clamp(config.BellyDepthFrom, 0f, BellyDeepest);
        var to = Math.Clamp(config.BellyDepthTo, 0f, BellyDeepest);
        return (from, MathF.Max(to, from + 0.01f));
    }

    /// <summary>A part's strongest setting: the belly to 1000%, the rest to 300%.</summary>
    internal static float JiggleMostOf(int part) => part == JiggleBelly ? 10f : 3f;

    /// <summary>Your own: each part's strength (0: off) - breasts, butt, thighs, belly.</summary>
    private static float[] JiggleSettings(Settings config) {
        if(config.JiggleStrength is not { Length: 4 }) config.JiggleStrength = new[] { 1f, 1f, 1f, 3f };
        if(config.JiggleOn is not { Length: 4 }) config.JiggleOn = new[] { true, true, true, false };
        var s = new float[4];
        for(var i = 0; i < 4; i++) s[i] = config.JiggleOn[i] ? Math.Clamp(config.JiggleStrength[i], 0f, JiggleMostOf(i)) : 0f;
        return s;
    }

    /// <summary>Whose settings a body jiggles by: yours on you, a pair's on them (as they sent them) - anyone else, yours.</summary>
    private float[] JiggleSettingsOf(nint actor) {
        if(SelfActor() is { } me && me.Address == actor) return JiggleSettings(config);
        return RemoteFor(actor)?.Jiggle ?? JiggleSettings(config);
    }

    /// <summary>From the shaft's bend, every frame it's bent: how far its base is from the opening (m) - one impact each
    /// time that closes right in and turns back; and how deep it is, for the belly.</summary>
    private void JiggleNote(nint from, nint on, int which, float far, float length, float weight, Vector3 thrust, Vector3 holeAt, float channel) {
        if(!config.Enabled || length < 0.01f || !float.IsFinite(far) || !float.IsFinite(thrust.X)) return;
        var now = clock.Elapsed.TotalSeconds;
        var dt = Math.Clamp(lastDt, 0.001f, 0.1f);
        if(!jiggleThrusts.TryGetValue((from, on), out var t)) {
            if(jiggleThrusts.Count > 32) jiggleThrusts.Clear();
            jiggleThrusts[(from, on)] = t = new JiggleThrust();
        }
        JiggleRunOf(from, now).Taken = false;
        var taken = JiggleRunOf(on, now);
        taken.Taken = true;
        // (how deep: as much of the shaft as is past the opening, against how far in the way in goes - all of it in from
        // the start as much as pushed in since)
        // (from where they've set it to start, swelling on to where it's all the way: the one entered's own settings)
        if(which != 2) {
            var (start, full) = SelfActor() is { } me && me.Address == on ? BellyDepths(config) : RemoteFor(on)?.BellyDepth ?? BellyDepths(config);
            if(full <= start + 0.005f) full = start + 0.01f;
            taken.Depth = MathF.Max(taken.Depth, Math.Clamp((length - far - start) / (full - start), 0f, 1f) * weight);
        }
        if(float.IsNaN(t.FarWas) || MathF.Abs(far - t.FarWas) > 0.5f) { t.FarWas = far; t.Top = far; t.Fastest = 0f; return; }
        var closing = (t.FarWas - far) / dt;
        if(far < t.FarWas) t.Fastest = MathF.Max(t.Fastest, MathF.Min(closing, 3f));
        else if(far > t.FarWas + 0.002f) {
            // (turned back: the deepest it got was the last frame - in far enough, and come in from far enough, it's an impact)
            var deepest = t.FarWas;
            // (the mouth: no impacts - no jiggle, no sound)
            if(which != 2 && weight > 0.5f && deepest < length * 0.75f && t.Top - deepest > 0.015f && t.Fastest > 0.05f && now - t.LastImpact > 0.12) {
                t.LastImpact = now;
                var way = thrust.LengthSquared() > 1e-8f ? Vector3.Normalize(thrust) : Vector3.UnitZ;
                JiggleImpact(on, true, way, t.Fastest);
                JiggleImpact(from, false, way, t.Fastest);
                ReactImpact(on, taken, true, way, t.Fastest);
                if(jiggleRuns.TryGetValue(from, out var giver)) ReactImpact(from, giver, false, -way, t.Fastest);
                PlayPlap(on, holeAt, t.Fastest);
                MoanImpact(on, t.Fastest);
                CountImpact(from, on);
                MoanImpact(from, t.Fastest);
                if(LoggingOn) Log.Debug($"[jiggle] impact {t.Fastest:0.00} m/s at {deepest:0.000} of {length:0.000}");
            }
            t.Top = far;
            t.Fastest = 0f;
        }
        t.Top = MathF.Max(t.Top, far);
        t.FarWas = far;
    }

    private JiggleRun JiggleRunOf(nint actor, double now) {
        if(!jiggleRuns.TryGetValue(actor, out var run)) {
            if(jiggleRuns.Count > 32) jiggleRuns.Clear();
            jiggleRuns[actor] = run = new JiggleRun();
        }
        run.Seen = now;
        return run;
    }

    /// <summary>One impact on a body: every part shoved - the one entered pushed on along the way in (its flesh trails
    /// back), the giver's flesh carried on through. A bit different each time, left and right apart.</summary>
    private void JiggleImpact(nint actor, bool taken, Vector3 way, float speed) {
        if(!jiggleRuns.TryGetValue(actor, out var run)) return;
        var size = MathF.Min(speed * 1.6f, 2f);
        var rootTurn = Root(actor, out _, out var turnNow, out _) ? turnNow : Quaternion.Identity;
        for(var k = 0; k < JiggleSpecs.Length; k++) {
            var spec = JiggleSpecs[k];
            var part = run.Parts[k];
            var shove = speed * 1.6f * spec.Kick * (1f + JiggleRandom * (random.NextSingle() * 2 - 1));
            var dir = taken ? -way : way;
            var off = new Vector3(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1) * JiggleRandom;
            var push = (dir + off) * shove;
            // (breasts: bounced - up, spreading a little to their own side, a touch forward. Shoved along the thrust they'd
            // only be pushed along their own length, and that doesn't swing them)
            if(spec.Kind == JiggleKind.Breast)
                push = Vector3.Transform(new Vector3(-spec.Side * 0.25f, 1f, 0.3f) + off, rootTurn) * shove;
            // (the twist: thighs outward - left one way, right the other; breasts and butt whichever way it falls)
            var sign = spec.Kind == JiggleKind.Thigh ? (spec.Side < 0 ? -1f : 1f) : (random.Next(2) == 0 ? -1f : 1f);
            var w = 2 * MathF.PI * spec.SpinHz;
            var spin = sign * (taken ? spec.SpinTaken : spec.SpinGiven) * MathF.PI / 180 * size * w * (1f + JiggleRandom * (random.NextSingle() * 2 - 1));
            for(var j = 0; j < 4; j++) {
                part.Push[(part.Head + j) % 4] += push * JiggleSpread[j];
                part.SpinPush[(part.Head + j) % 4] += spin * JiggleSpread[j];
            }
        }
        var pw = 2 * MathF.PI * JiggleBellyHz;
        for(var j = 0; j < 4; j++) run.PulsePush[(run.PulseHead + j) % 4] += MathF.Min(size, 1.5f) * pw * JiggleSpread[j];
    }

    /// <summary>The bone update (after the shaft's bent): every body in a DPS just now - and for a moment after, to settle.</summary>
    private unsafe void ApplyJiggle() {
        if(jiggleRuns.Count == 0) return;
        var now = clock.Elapsed.TotalSeconds;
        var dt = Math.Clamp(lastDt, 0.001f, 0.05f);
        List<nint>? gone = null;
        foreach(var (actor, run) in jiggleRuns) {
            if(now - run.Seen > 3.0 || !ObjectAlive(actor)) { (gone ??= new()).Add(actor); continue; }
            try { JiggleOne(actor, run, dt); }
            catch(Exception ex) { Log.Warning($"[jiggle] {ex.Message}"); (gone ??= new()).Add(actor); }
            run.Depth = -1f;
        }
        if(gone != null) foreach(var who in gone) jiggleRuns.Remove(who);
        if(jiggleThrusts.Count > 0 && dpsNow.Length == 0) jiggleThrusts.Clear();
        if(jiggleWritten.Count > 512) jiggleWritten.Clear();
    }

    private unsafe void JiggleOne(nint actor, JiggleRun run, float dt) {
        if(!Root(actor, out var rootAt, out var rootTurn, out var rootScale)) return;
        if(CameraPosition(out var camera) && Vector3.Distance(camera, rootAt) >= CarryLooseWithin) { foreach(var p in run.Parts) p.On = false; return; }
        ReactOne(actor, run, dt);
        var settings = JiggleSettingsOf(actor);
        var size = MathF.Max(rootScale.Y, 0.01f);
        var undo = Quaternion.Inverse(rootTurn);
        for(var k = 0; k < JiggleSpecs.Length; k++) {
            var spec = JiggleSpecs[k];
            var part = run.Parts[k];
            var strength = settings[spec.Setting] * (run.Taken ? spec.StrengthTaken : spec.StrengthGiven);
            // (this frame's shove, taken off the queue whatever happens)
            var push = part.Push[part.Head];
            var spinPush = part.SpinPush[part.Head];
            part.Push[part.Head] = Vector3.Zero;
            part.SpinPush[part.Head] = 0f;
            part.Head = (part.Head + 1) % 4;
            if(strength <= 0.001f) { part.On = false; continue; }
            if(!CachedAnyBone(actor, spec.Bone, out var pose, out var index) || pose == null || pose->ModelInSync == 0) continue;
            var bone = BoneAt(pose, index, hkaPose.PropagateOrNot.DontPropagate);
            if(bone == null) continue;
            var start = JiggleStart(pose, index, *bone);
            var at = ToVector(start.Translation);
            // which way the part goes off its bone (model): a thigh down to the knee, breasts forward, the butt back
            Vector3 dir;
            if(spec.Kind == JiggleKind.Thigh) {
                if(!CachedAnyBone(actor, spec.Side < 0 ? "j_asi_b_l" : "j_asi_b_r", out var kneePose, out var knee) || kneePose != pose) continue;
                var kneeBone = BoneAt(pose, knee, hkaPose.PropagateOrNot.DontPropagate);
                if(kneeBone == null) continue;
                dir = SafeNormal(ToVector(kneeBone->Translation) - at, -Vector3.UnitY);
            } else dir = spec.Kind == JiggleKind.Breast ? Vector3.UnitZ : -Vector3.UnitZ;
            var dirWorld = Vector3.Transform(dir, rootTurn);
            var tipWorld = rootAt + Vector3.Transform(at * rootScale, rootTurn) + dirWorld * spec.Tip * size;
            if(!part.On || Vector3.Distance(part.TipWas, tipWorld) > 0.5f || !float.IsFinite(part.Lag.X + part.LagSpeed.X + part.Spin + part.SpinSpeed)) {
                part.On = true; part.Lag = part.LagSpeed = part.TipSpeed = Vector3.Zero; part.Spin = part.SpinSpeed = 0f; part.TipWas = tipWorld;
                continue;
            }
            // the weight: trailing its tip on a spring - what the tip speeds up or slows down by is what swings it
            var tipSpeed = (tipWorld - part.TipWas) / dt;
            var tipPush = tipSpeed - part.TipSpeed;
            if(tipPush.Length() > 3f) tipPush = Vector3.Normalize(tipPush) * 3f;
            part.TipWas = tipWorld;
            part.TipSpeed = tipSpeed;
            part.LagSpeed += push - tipPush;
            var w = 2 * MathF.PI * spec.Hz;
            var sw = 2 * MathF.PI * spec.SpinHz;
            part.SpinSpeed += spinPush;
            const int steps = 2;
            var h = dt / steps;
            for(var n = 0; n < steps; n++) {
                part.LagSpeed += (-w * w * part.Lag - 2 * spec.Damp * w * part.LagSpeed) * h;
                part.Lag += part.LagSpeed * h;
                part.SpinSpeed += (-sw * sw * part.Spin - 2 * spec.Damp * sw * part.SpinSpeed) * h;
                part.Spin += part.SpinSpeed * h;
            }
            var mostLag = spec.Tip * size * 3f;
            if(part.Lag.Length() > mostLag) part.Lag = Vector3.Normalize(part.Lag) * mostLag;
            // the lag as the part's own movement (model), rounded off near its most, then made as big as its strength
            var lag = Vector3.Transform(part.Lag, undo) / size * spec.Use;
            var spinMost = MathF.Max(spec.SpinTaken, spec.SpinGiven) * 1.5f * MathF.PI / 180;
            var spin = spinMost * MathF.Tanh(part.Spin / spinMost) * strength;
            var result = start;
            var turn = DpsQ(start);
            var moved = at;
            if(spec.Kind == JiggleKind.Butt) {
                var slide = BoneSpring.SoftLimit(lag, spec.Most) * strength;
                moved = at + slide;
                var axis = Vector3.Cross(dir, slide);
                if(axis.LengthSquared() > 1e-10f) turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), slide.Length() / spec.Most * JiggleButtTilt * MathF.PI / 180) * turn);
            } else if(spec.Kind == JiggleKind.Breast) {
                // (tipped toward the weight: how far it's off sideways against how far along the bone it hangs - a thigh
                // isn't: it only twists round itself)
                var side = lag - dir * Vector3.Dot(lag, dir);
                var off = side.Length();
                var axis = Vector3.Cross(dir, side);
                if(off > 1e-6f && axis.LengthSquared() > 1e-12f) {
                    var most = spec.Most * MathF.PI / 180;
                    var angle = most * MathF.Tanh(MathF.Atan2(off, spec.Tip) / most) * strength;
                    turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle) * turn);
                }
            }
            if(MathF.Abs(spin) > 1e-5f) turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(dir, spin) * turn);
            if(!float.IsFinite(turn.W + turn.X + moved.X + moved.Y + moved.Z)) continue;
            result.Translation.X = moved.X; result.Translation.Y = moved.Y; result.Translation.Z = moved.Z;
            result.Rotation.X = turn.X; result.Rotation.Y = turn.Y; result.Rotation.Z = turn.Z; result.Rotation.W = turn.W;
            // (only the bone itself: what hangs on it - a thigh's knee, calf and foot - stays where the animation has it)
            JiggleWrite(pose, index, bone, start, result);
        }
        JiggleBellyOne(actor, run, settings[JiggleBelly], dt);
    }

    /// <summary>The belly: the lower spine made wider - forward, and 60% of that to the sides, none along it. Only what's
    /// weighted to that bone swells: the chest and all above are where they were.</summary>
    private unsafe void JiggleBellyOne(nint actor, JiggleRun run, float setting, float dt) {
        var pulse = run.PulsePush[run.PulseHead];
        run.PulsePush[run.PulseHead] = 0f;
        run.PulseHead = (run.PulseHead + 1) % 4;
        // (deep: swells quickly going in, held while in, goes down more slowly coming out - never below normal)
        var depth = run.Depth >= 0f ? run.Depth : 0f;
        var rate = depth > run.Swell ? 10f : 4f;
        run.Swell += (depth - run.Swell) * (1 - MathF.Exp(-dt * rate));
        run.PulseSpeed += pulse;
        var w = 2 * MathF.PI * JiggleBellyHz;
        run.PulseSpeed += (-w * w * run.Pulse - 2 * JiggleBellyDamp * w * run.PulseSpeed) * dt;
        run.Pulse += run.PulseSpeed * dt;
        if(!float.IsFinite(run.Pulse + run.PulseSpeed + run.Swell)) { run.Pulse = run.PulseSpeed = run.Swell = 0f; }
        if(setting <= 0.001f) return;
        // (only the one being entered: nothing's inside the giver to swell them)
        if(!run.Taken) return;
        var amount = MathF.Max(run.Swell + run.Pulse * 0.25f, 0f) * JiggleBellyTaken;
        amount *= JiggleBellyMost * setting;
        if(amount < 1e-4f || !float.IsFinite(amount)) return;
        // (forward as far as it's set; to the sides never past what 300% gives)
        var across = MathF.Min(amount * 0.6f, JiggleBellyAcross);
        amount = MathF.Min(amount, 6f);
        var pose = Pose(actor, out _);
        if(pose == null || pose->ModelInSync == 0 || pose->Skeleton == null) return;
        var body = HandBody(actor);
        int spine = BoneIndex(body, pose, "j_sebo_a"), next = BoneIndex(body, pose, "j_sebo_b");
        if(spine < 0 || next < 0) return;
        var bone = BoneAt(pose, spine, hkaPose.PropagateOrNot.DontPropagate);
        var above = BoneAt(pose, next, hkaPose.PropagateOrNot.DontPropagate);
        if(bone == null || above == null) return;
        var start = JiggleStart(pose, spine, *bone);
        // (which of the bone's own axes is forward, which runs up the spine - the third one is across: as the skeleton
        // stands at rest, not as posed now - lying back or bent over, the belly's still the same side of the bone)
        var rest = RestTransform(pose, spine);
        var restAbove = RestTransform(pose, next);
        var back = Quaternion.Inverse(rest.Turn);
        var forward = Vector3.Abs(Vector3.Transform(Vector3.UnitZ, back));
        var up = Vector3.Abs(Vector3.Transform(SafeNormal(restAbove.At - rest.At, Vector3.UnitY), back));
        var f = forward.X >= forward.Y && forward.X >= forward.Z ? 0 : forward.Y >= forward.Z ? 1 : 2;
        var u = up.X >= up.Y && up.X >= up.Z ? 0 : up.Y >= up.Z ? 1 : 2;
        if(f == u) return;
        var grow = new float[] { 1f + across, 1f + across, 1f + across };
        grow[f] = 1f + amount;
        grow[u] = 1f;
        var result = start;
        result.Scale.X *= grow[0]; result.Scale.Y *= grow[1]; result.Scale.Z *= grow[2];
        JiggleWrite(pose, spine, bone, start, result);
    }

    /// <summary>Where to start a part from: the bone as the game has it - or, if it wasn't posed again since we moved it,
    /// what it was before that.</summary>
    private unsafe hkQsTransformf JiggleStart(hkaPose* pose, int index, hkQsTransformf current) =>
        jiggleWritten.TryGetValue(((nint)pose, index), out var last) && last.Valid && Near(current, last.Result) ? last.Base : current;

    private unsafe void JiggleWrite(hkaPose* pose, int index, hkQsTransformf* bone, hkQsTransformf start, hkQsTransformf result) {
        *bone = result;
        jiggleWritten[((nint)pose, index)] = new Written { Valid = true, Base = start, Result = result };
    }
}
