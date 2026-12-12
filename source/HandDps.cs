using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.Havok.Animation.Rig;

namespace GrabbySlappy;

// DPS into a hand (left hand / right hand spots): the hand's owner's game takes hold of the shaft with that hand - the
// arm reaching it, the fingers round it as any grip on a penis (Hands.cs) - and strokes it up and down on its own, as
// fast and as much of the shaft as the owner has set. Pairs see the hand as they see any hand of theirs; a stroke
// coming back down: the giver maybe moans, their face reacts.
// On a woman with no shaft showing, the hand fingers her instead: two fingers in her pussy (her DPS spot), in and out
// along its way in - each in-out hers: her moan, her face.
public sealed partial class Plugin {
    // (each hand stroking: whose hands - yours, or in GPose anyone's - and which; whose shaft, the hold, how far into its stroke)
    private readonly Dictionary<(nint On, int Side), (nint From, HandHold Hold)> handDps = new();
    private readonly Dictionary<(nint On, int Side), double> handDpsPhase = new();
    // (since when a hand's hold has been the wrong way for the body - fingering a shaft, stroking a pussy)
    private readonly Dictionary<(nint On, int Side), double> handDpsWrongSince = new();

    /// <summary>The hands that hold for this one: yours; in GPose, another actor's kept set (GPose.cs).</summary>
    private HandHold?[]? HandSetOf(nint on, nint me) {
        if(on == me) return hands;
        if(!Client.IsGPosing) return null;
        if(!gposeHands.TryGetValue(on, out var set)) gposeHands[on] = set = new HandHold?[2];
        return set;
    }
    // (every hand on a shaft in a hand DPS - yours or a pair's: where along it last frame, and which way it went)
    private readonly Dictionary<(nint From, nint On, int Which), (float Grip, int Way, float Speed)> handStrokeSeen = new();
    // (every hand stroking a shaft now - the DPS here and pairs' strokes this game wasn't told of: moans and faces go by it;
    // Finger: fingering her)
    internal (nint From, nint On, int Which, bool Finger)[] handStrokesNow = Array.Empty<(nint, nint, int, bool)>();
    // (whoever has fingers really in her now - her moans wait for them)
    private HashSet<nint> fingersInNow = new();

    /// <summary>Whether a hand DPS on this one fingers them: drawn a woman, no penis drawn (a futa's is stroked; the shaft
    /// bones alone are no penis - IVCS has them always), not a Lalafell, not the test toy. Null: their body isn't there to
    /// tell, or their models are being read still.</summary>
    private unsafe bool? Fingered(nint actor) {
        if(actor == 0 || PropShaftOf(actor) != null) return false;
        if(Pose(actor, out _) == null) return null;
        if(!DrawnFemale(actor) || DrawnLalafell(actor)) return false;   // (a man: never measured for it)
        return PenisShown(actor) is { } shown ? !shown : null;
    }

    /// <summary>For the words only (asked before the models are read): fingered - or, not known yet, a woman.</summary>
    private bool FingeredInWords(nint actor) => Fingered(actor) ?? (actor != 0 && DrawnFemale(actor) && !DrawnLalafell(actor));

    /// <summary>Whether a DPS is in her pussy already (then no fingers in it too).</summary>
    private bool PussyTaken(nint actor) {
        foreach(var d in dpsNow) if(d.On == actor && d.Which == 0) return true;
        return false;
    }

    /// <summary>(The DPS window) whether that hand DPS is fingering her.</summary>
    internal bool FingeringNow(nint from, nint on, int which) {
        foreach(var s in handStrokesNow) if(s.Finger && s.From == from && s.On == on && s.Which == which) return true;
        return false;
    }

    // (how much her pussy opens round two fingers: as a DPS's weight - HoleOpen.cs; at most half way)
    private const float FingerOpen = 0.5f;
    // (the hand turned from pointing straight in at most this far: over her front from above, the fingers hooked back in)
    private const float FingerTurnMost = 150 * MathF.PI / 180;
    // (the middle fingertip this near the way in's line (metres), and past the entrance: in her)
    private const float FingerInWithin = 0.015f;

    /// <summary>The fingers are in her (measured as posed, just now): only then does she open, as deep as they are.</summary>
    private bool FingersIn(HandHold hold) => hold.FingerIn && hold.FingerInFrame >= renderFrame - 3;

    /// <summary>The fingers have been in her within the last moment: her strokes and moans go by it (a tip just out at the
    /// shallow end, or curled off the line at the deep one, doesn't stop and start them every stroke). A hand not posed
    /// lately (a pair off the screen, too far off to pose): nothing measured - taken as in, as it always was.</summary>
    private bool FingersInLately(HandHold hold) => hold.FingerInFrame < renderFrame - 3 || clock.Elapsed.TotalSeconds - hold.FingerInAt < 0.7;

    /// <summary>How deep fingers are, that far into their in-out (0 just in .. 1 as deep as they go) - the same sum on every screen.</summary>
    private static float FingerStroke(double phase) => 0.5f - 0.5f * MathF.Cos((float)phase);

    /// <summary>Her pussy's spot now (world): the entrance, the way in, and toward her front there, square to the way in
    /// (where her clit is - her own front, from her hips and spine: lying down, bent over, it's still hers).</summary>
    private unsafe bool FingerSpot(nint actor, DpsHole hole, out Vector3 at, out Vector3 way, out Vector3 up) {
        up = default;
        if(!DpsHoleWorld(actor, 0, hole, out at, out way) || !Root(actor, out _, out var turn, out _)) return false;
        var pose = Pose(actor, out _);
        var body = HandBody(actor);
        var front = Vector3.UnitZ;
        if(Read(pose, BoneIndex(body, pose, "j_kosi"), out var pelvis, out _) && Read(pose, BoneIndex(body, pose, "j_sebo_c"), out var chest, out _) &&
           Read(pose, BoneIndex(body, pose, "j_asi_a_l"), out var hipLeft, out _) && Read(pose, BoneIndex(body, pose, "j_asi_a_r"), out var hipRight, out _))
            front = SafeNormal(Vector3.Cross(hipLeft - hipRight, chest - pelvis), Vector3.UnitZ);   // (model: left x up = front)
        var bodyFront = SafeNormal(Vector3.Transform(front, turn), Vector3.UnitZ);
        up = SafeNormal(bodyFront - way * Vector3.Dot(bodyFront, way), SafeNormal(Vector3.Transform(Vector3.UnitY, turn), Vector3.UnitY));
        return true;
    }

    /// <summary>The middle finger past its knuckle (your model space): the first bone (knuckle to the middle joint) and the
    /// rest to its tip.</summary>
    private static unsafe (float Near, float Far) FingerParts(Body body, hkaPose* pose, int side) {
        var s = SideName[side];
        if(!Read(pose, BoneIndex(body, pose, $"j_naka_a_{s}"), out var knuckle, out _) || !Read(pose, BoneIndex(body, pose, $"j_naka_b_{s}"), out var middle, out _)) return (0.035f, 0.045f);
        var near = Vector3.Distance(knuckle, middle);
        // (no bone at the tip: the last bit as long as the joint before it - about; no last joint: a bit longer than the first)
        var far = Read(pose, BoneIndex(body, pose, $"iv_naka_c_{s}"), out var last, out _) ? Vector3.Distance(middle, last) * 1.8f : near * 1.1f;
        // (the whole kept to 3 - 15 cm: the near part as measured, at most most of it)
        var length = Math.Clamp(near + far, 0.03f, 0.15f);
        near = MathF.Min(near, length * 0.8f);
        return (near, length - near);
    }

    /// <summary>The middle fingertip as posed (your model space) - where <see cref="FingerParts"/> has it: past the last
    /// joint as far again as 0.8 of it, or past the middle joint 1.1 of the first bone (the way the middle joint's turned:
    /// the first bone's line in its own turn, carried by the middle one's - bent there too).</summary>
    private static unsafe bool FingerTip(Body body, hkaPose* pose, int side, out Vector3 tip) {
        tip = default;
        var s = SideName[side];
        if(!Read(pose, BoneIndex(body, pose, $"j_naka_a_{s}"), out var knuckle, out var knuckleTurn) || !Read(pose, BoneIndex(body, pose, $"j_naka_b_{s}"), out var middle, out var middleTurn)) return false;
        if(Read(pose, BoneIndex(body, pose, $"iv_naka_c_{s}"), out var last, out _)) tip = last + (last - middle) * 0.8f;
        else tip = middle + Vector3.Transform(Vector3.Transform(middle - knuckle, Quaternion.Inverse(knuckleTurn)), middleTurn) * 1.1f;
        return true;
    }

    // (the fingering hand's own shape: the peace sign's fingers - index and middle straight, ring and little curled in -
    // with the L's thumb, straight out; made once)
    private static float[]? fingeringShape;

    /// <summary>Fingering: index and middle together along the way in (bent at the knuckles by however much the hand's
    /// turned from it, up to 90 degrees, the middle joints the rest - curled a little more the deeper they are), ring and
    /// little curled into the palm, the thumb out on the palm side toward her clit.</summary>
    private unsafe void FingeringHand(Body body, hkaPose* pose, int side, Vector3 way, Vector3 clit, float deep, HashSet<int> touched) {
        if(fingeringShape == null) {
            var shape = (float[])BuiltInSignShapes["peace"].Clone();
            Array.Copy(BuiltInSignShapes["l"], shape, 12);   // (the thumb's two joints)
            fingeringShape = shape;
        }
        PoseSignFingers(body, pose, side, fingeringShape, touched);
        if(!HandFrame(body, pose, side, out var f, out var n, out var sAxis)) return;
        var s = SideName[side];
        var mirror = side == 0 ? -1f : 1f;   // (+: the little finger's side, as the shapes have it)
        // (the way in from the hand's line, toward the palm: the knuckles bend that far - a little back past straight at
        // most - and past 90 degrees (the hand over her front, from above) the middle joints the rest, hooking back into her)
        var bend = MathF.Atan2(Vector3.Dot(way, n), Vector3.Dot(way, f));
        var knuckleBend = Math.Clamp(bend, -20 * MathF.PI / 180, MathF.PI / 2);
        var middleBend = Math.Clamp(bend - MathF.PI / 2, 0f, 70 * MathF.PI / 180);
        var along = f * MathF.Cos(knuckleBend) + n * MathF.Sin(knuckleBend);
        var hinge = SafeNormal(Vector3.Cross(f, n), sAxis);   // (the fingers' joints: they all bend round this)
        var allBend = knuckleBend + middleBend;
        var curlToward = n * MathF.Cos(allBend) - f * MathF.Sin(allBend);   // (the fingers' own palm side, once bent: they curl round the same hinge, however far bent)
        // (the index leaning in a little against the middle one)
        foreach(var (finger, lean) in new[] { ("hito", 0.04f), ("naka", 0f) }) {
            var knuckle = BoneIndex(body, pose, $"j_{finger}_a_{s}");
            if(!Read(pose, knuckle, out var at, out _) || !Read(pose, BoneIndex(body, pose, $"j_{finger}_b_{s}"), out var next, out _)) continue;
            RotateSubtree(body, pose, knuckle, at, FromTo(next - at, SafeNormal(along + sAxis * lean * mirror, along)), touched);
            var middle = BoneIndex(body, pose, $"j_{finger}_b_{s}");
            if(middleBend > 0.001f && Read(pose, middle, out var middleAt, out _))
                RotateSubtree(body, pose, middle, middleAt, Quaternion.CreateFromAxisAngle(hinge, middleBend), touched);
            // ("come hither": the last two joints curled a little more the deeper in - 18 degrees at the deepest, no more,
            // or the tips came out through her)
            Curl(body, pose, new[] { $"j_{finger}_b_{s}", $"iv_{finger}_c_{s}" }, curlToward, 9f * Math.Clamp(deep, 0f, 1f), touched);
        }
        // the thumb: toward her clit, as far round from straight out as a thumb goes (the hand over her front, from above:
        // her clit's under the palm by the knuckles - the thumb turns down toward it, 60 degrees at most, and lies along
        // her mound when it's further round than that)
        var thumb = BoneIndex(body, pose, $"j_oya_a_{s}");
        if(Read(pose, thumb, out var thumbAt, out _) && Read(pose, BoneIndex(body, pose, $"j_oya_b_{s}"), out var thumbNext, out _)) {
            var now = SafeNormal(thumbNext - thumbAt, f);
            var toClit = SafeNormal(clit - thumbAt, now);
            var apart = MathF.Acos(Math.Clamp(Vector3.Dot(now, toClit), -1f, 1f));
            const float most = 60 * MathF.PI / 180;
            var want = apart <= most ? toClit : Vector3.Transform(now, Quaternion.Slerp(Quaternion.Identity, FromTo(now, toClit), most / apart));
            RotateSubtree(body, pose, thumb, thumbAt, FromTo(now, want), touched);
        }
    }

    /// <summary>Where along the shaft a stroke is (0 base .. 1 last joint): the top just under the tip, the bottom as
    /// far down as the amount set takes it.</summary>
    private HandStroke HandStrokeOf(int side) {
        if(config.HandStrokes is not { Length: 2 } || config.HandStrokes[0] == null || config.HandStrokes[1] == null)
            config.HandStrokes = new[] { config.HandStrokes is { Length: > 0 } a && a[0] != null ? a[0] : new HandStroke(), config.HandStrokes is { Length: > 1 } b && b[1] != null ? b[1] : new HandStroke() };
        return config.HandStrokes[side];
    }

    private static float HandStrokeGrip(double phase, float lowest, float amountSet) {
        const float top = 1.08f;   // (past the last joint: over the tip)
        var amount = Math.Clamp(amountSet, 0.1f, 1f);
        var bottom = MathF.Max(lowest, top - amount * 0.98f);
        return bottom + (top - bottom) * (0.5f - 0.5f * MathF.Cos((float)phase));
    }

    /// <summary>Every frame (UI): your hands in a hand DPS taken hold / stroking / let go; everyone's strokes counted.</summary>
    private void UpdateHandDps() {
        var me = SelfActor()?.Address ?? 0;
        var dt = Math.Clamp(ImGui.GetIO().DeltaTime, 0f, 0.1f);
        // whose hands on whose shaft: yours (from the DPS with you) - in GPose, anyone's picked there
        var wanted = new Dictionary<nint, nint[]>();
        if(me != 0 && config.Enabled && PenisZone >= 0)
            foreach(var (from, on, which, _) in dpsNow) {
                if(!DpsHand(which) || on == 0 || (on != me && !Client.IsGPosing)) continue;
                if(!wanted.TryGetValue(on, out var both)) wanted[on] = both = new nint[2];
                both[which == DpsLeftHand ? 0 : 1] = from;
            }
        // (the test toy in your hands: your own hands on it, as on a pair's - the one picked, or both)
        var toyActor = dpsPropHandActor;
        if(me != 0 && config.Enabled && PenisZone >= 0 && DpsPropInHands && toyActor != 0 && PropShaftOf(toyActor) != null && !Client.IsGPosing) {
            if(!wanted.TryGetValue(me, out var mine)) wanted[me] = mine = new nint[2];
            if(config.DpsToyHole != DpsPropRightHand && mine[0] == 0) mine[0] = toyActor;
            if(config.DpsToyHole != DpsPropLeftHand && mine[1] == 0) mine[1] = toyActor;
        }
        // (over - or someone else's now, or the hand's on something else: that hand lets go)
        // (her body changed under it - a shaft now, or none - for a moment: let go, taken again the other way (a blip -
        // a frame the shaft didn't read - changes nothing); a DPS into her pussy meanwhile: the fingers out at once)
        var clockNow = clock.Elapsed.TotalSeconds;
        foreach(var key in new List<(nint On, int Side)>(handDps.Keys)) {
            var was = handDps[key];
            var from = wanted.TryGetValue(key.On, out var w) ? w[key.Side] : 0;
            var set = ObjectAlive(key.On) ? HandSetOf(key.On, me) : null;
            if(was.From == from && Fingered(from) is { } finger) {
                if(finger == was.Hold.Finger) handDpsWrongSince.Remove(key);
                else handDpsWrongSince.TryAdd(key, clockNow);
            }
            var changed = was.From == from && ((handDpsWrongSince.TryGetValue(key, out var wrongSince) && clockNow - wrongSince > 0.4) || (was.Hold.Finger && PussyTaken(from)));
            if(was.From == from && !changed && set != null && set[key.Side] == was.Hold && !was.Hold.Releasing) continue;
            if(set != null && set[key.Side] == was.Hold && !was.Hold.Releasing) { was.Hold.Releasing = true; LetPartGo(was.Hold); }
            handDps.Remove(key);
            handDpsPhase.Remove(key);
            handDpsWrongSince.Remove(key);
        }
        foreach(var (on, both) in wanted) {
            var set = HandSetOf(on, me);
            if(set == null) continue;
            for(var side = 0; side < 2; side++) {
                var from = both[side];
                if(from == 0) continue;
                var key = (on, side);
                if(!handDps.ContainsKey(key)) {
                    Vector3 centre, outward, up;
                    float size;
                    // (not known yet whether she has a penis drawn: no hold till it is - never stroking her bare shaft bones)
                    if(Fingered(from) is not { } finger) {
                        if(LoggingOn && renderFrame % 120 == 0) Log.Warning($"[hand dps] {NameOf(from)}'s models are being read - the {SideName[side]} hand waits");
                        continue;
                    }
                    DpsHole? pussy = null;
                    if(PropShaftOf(from) is { } toy && toy.Points.Length >= 2) {
                        // (the test toy: taken round its middle)
                        centre = (toy.Points[0] + toy.Points[^1]) * 0.5f;
                        var along = SafeNormal(toy.Points[^1] - toy.Points[0], Vector3.UnitY);
                        up = Vector3.Transform(Vector3.UnitY, toy.Turn);
                        outward = SafeNormal(Vector3.Cross(along, Vector3.Transform(Vector3.UnitX, toy.Turn)), Vector3.UnitZ);
                        size = GripSize;
                    } else if(finger) {
                        // (no shaft: her pussy - not with a Lalafell's hand, not while a DPS is in it, and one hand in her only)
                        var said = LoggingOn && renderFrame % 120 == 0;
                        if(DrawnLalafell(on)) continue;
                        if(PussyTaken(from)) { if(said) Log.Warning($"[hand dps] {NameOf(from)}'s pussy has a DPS in it - the {SideName[side]} hand leaves it"); continue; }
                        if(handDps.TryGetValue((on, 1 - side), out var other) && other.From == from && other.Hold.Finger) {
                            if(said) Log.Warning($"[hand dps] {NameOf(on)}'s other hand is in {NameOf(from)} already - the {SideName[side]} hand does nothing");
                            continue;
                        }
                        pussy = DpsHoleFor(from, 0);
                        if(!FingerSpot(from, pussy, out centre, out var inward, out up)) {
                            if(said) Log.Warning($"[hand dps] {NameOf(from)}'s pussy not found for the {SideName[side]} hand");
                            continue;
                        }
                        outward = -inward;
                        size = 1;
                    } else if(TargetFor(from, PenisZone, out var t)) {
                        centre = t.Centre;
                        outward = Vector3.Normalize(Vector3.Transform(t.Outward, t.RootRotation));
                        up = Vector3.Normalize(Vector3.Transform(t.BodyUp, t.RootRotation));
                        size = t.Size;
                    } else {
                        if(LoggingOn && renderFrame % 120 == 0) Log.Warning($"[hand dps] {NameOf(from)}'s penis not found for the {SideName[side]} hand");
                        continue;
                    }
                    if(set[side] is { } before && !before.Releasing) { before.Releasing = true; LetPartGo(before); }
                    var hold = new HandHold {
                        Side = side, Actor = from, Zone = PenisZone, SurfaceWorld = centre,
                        OutwardWorld = outward, HasTarget = true,
                        UpWorld = up, Weight = 0, Size = size,
                        Finger = finger, FingerHole = pussy,
                    };
                    StartGrip(hold, centre);
                    set[side] = hold;
                    handDps[key] = (from, hold);
                    // (the second hand on a shaft the first already strokes: a little behind it)
                    handDpsPhase[key] = handDps.TryGetValue((on, 1 - side), out var first) && first.From == from && handDpsPhase.TryGetValue((on, 1 - side), out var firstAt) ? firstAt - 0.9 : 0;
                    if(LoggingOn) Log.Warning(finger ? $"[hand dps] {NameOf(on)}'s {SideName[side]} hand fingers {NameOf(from)}" : $"[hand dps] {NameOf(on)}'s {SideName[side]} hand takes {NameOf(from)}'s penis");
                }
                var going = handDps[key];
                var stroke = HandStrokeOf(side);
                var phase = handDpsPhase.TryGetValue(key, out var p) ? p : 0;
                phase += dt * Math.Clamp(stroke.Speed, 10f, 240f) / 60.0 * Math.PI * 2;
                if(phase > Math.PI * 2) phase -= Math.PI * 2;
                handDpsPhase[key] = phase;
                var two = both[0] != 0 && both[0] == both[1];
                // (fingering: how deep - 0 just in .. 1 as deep as it goes)
                going.Hold.GripT = going.Hold.Finger ? FingerStroke(phase) : StrokeGripAt(going.Hold, phase, stroke.Amount, two, side);
                going.Hold.StrokeSpeed = Math.Clamp(stroke.Speed, 10f, 240f);
                going.Hold.StrokeAmount = Math.Clamp(stroke.Amount, 0.1f, 1f);
                going.Hold.StrokePhase = phase;
                going.Hold.StartT = going.Hold.GripT;
                going.Hold.GripGoal = float.NaN;
                going.Hold.StrokeNudge = new Vector2(Math.Clamp(stroke.Left, -0.1f, 0.1f), Math.Clamp(stroke.Up, -0.1f, 0.1f));
                // (stroking only: where it's gripped from, the thumb's end, how thick it's taken - none of it fingering)
                if(going.Hold.Finger) continue;
                going.Hold.GripFrom = Math.Clamp(stroke.From, 0, 2);
                going.Hold.StrokeThick = Math.Clamp(stroke.Thick, -0.02f, 0.04f);
                going.Hold.ThumbToBase = stroke.Thumb == 1;
            }
        }
        // pairs' strokes: run on this screen, frame by frame, from their speed, length and where in it they are - not glided
        // after the spot they send ~10 times a second (smooth at any speed)
        foreach(var remote in remotes.Values)
            for(var side = 0; side < 2; side++) {
                if(remote.Hands[side] is not { Stroking: true, StrokeRunHere: true, Releasing: false } h) continue;
                var fix = h.StrokePhaseFix * Math.Min(1.0, dt * 3);
                h.StrokePhaseFix -= fix;
                h.StrokePhase += dt * h.StrokeSpeed / 60.0 * Math.PI * 2 + fix;
                h.StrokePhase -= Math.Floor(h.StrokePhase / (Math.PI * 2)) * Math.PI * 2;
                var two = remote.Hands[1 - side] is { Stroking: true, Releasing: false } o && o.Actor == h.Actor;
                h.GripT = h.Finger ? FingerStroke(h.StrokePhase) : StrokeGripAt(h, h.StrokePhase, h.StrokeAmount, two, side);
                h.GripGoal = float.NaN;
            }
        // strokes - each one coming back down to the base end: the giver's moan, their face (whoever's hand it is)
        var seen = new HashSet<(nint, nint, int)>();
        // (the DPS here - and pairs' stroking hands this game doesn't know the DPS of: on themselves, say)
        var strokes = new List<(nint From, nint On, int Which)>();
        foreach(var (from, on, which, _) in dpsNow) if(DpsHand(which)) strokes.Add((from, on, which));
        foreach(var remote in remotes.Values) {
            if(remote.Owner == 0) continue;
            foreach(var h in remote.Hands)
                if(h is { Stroking: true, Releasing: false } && h.Zone == PenisZone && !strokes.Contains((h.Actor, remote.Owner, h.Side == 0 ? DpsLeftHand : DpsRightHand)))
                    strokes.Add((h.Actor, remote.Owner, h.Side == 0 ? DpsLeftHand : DpsRightHand));
        }
        var counted = strokes.Count;
        var fingering = new HashSet<(nint, nint, int)>();
        var fingersIn = new HashSet<nint>();
        var toyTug = 0f;
        // (your hands on the test toy: stroking it too - but nobody moans for it, nothing's counted, no face for it)
        if(toyActor != 0 && me != 0)
            for(var side = 0; side < 2; side++)
                if(hands[side] is { Releasing: false } toyHold && toyHold.Actor == toyActor && toyHold.Zone == PenisZone) strokes.Add((toyActor, me, side == 0 ? DpsLeftHand : DpsRightHand));
        foreach(var (from, on, which) in strokes) {
            var key = (from, on, which);
            seen.Add(key);
            var side = which == DpsLeftHand ? 0 : 1;
            HandHold? hold = null;
            if(on == me) hold = hands[side];
            else if(Client.IsGPosing && gposeHands.TryGetValue(on, out var gposeSet)) hold = gposeSet[side];
            else if(RemoteFor(on) is { } remote) foreach(var h in remote.Hands) if(h is { Releasing: false } && h.Actor == from && h.Zone == PenisZone) { hold = h; break; }
            if(hold == null || hold.Actor != from || hold.Zone != PenisZone) continue;
            var grip = hold.GripT;
            hold.Stroking = true;
            if(from == toyActor && toyActor != 0) {
                // (the toy: tugged by the hand - as a body's shaft is - but nobody moans, nothing's counted)
                if(handStrokeSeen.TryGetValue(key, out var toyLast)) {
                    var toyMoving = dt > 0 ? (grip - toyLast.Grip) / dt : 0f;
                    var toyEased = toyLast.Speed + (toyMoving - toyLast.Speed) * (1f - MathF.Exp(-dt * 4f));
                    toyTug += Math.Clamp(toyEased * 0.015f, -0.03f, 0.03f);
                    handStrokeSeen[key] = (grip, 0, toyEased);
                } else handStrokeSeen[key] = (grip, 0, 0f);
                continue;
            }
            // (the shaft moves as animated - not stilled where the hand took it; fingering her: no shaft)
            var spring = hold.Finger ? null : SpringFor(BodyFor(from), PenisZone);
            if(spring != null) spring.Held = false;
            if(hold.Finger) fingering.Add(key);
            if(hold.Finger && FingersInLately(hold)) fingersIn.Add(from);
            if(handStrokeSeen.TryGetValue(key, out var last)) {
                var way = grip > last.Grip + 0.002f ? 1 : grip < last.Grip - 0.002f ? -1 : last.Way;
                // (fingering: each in-out at its deepest - on its way back out - and only with the fingers really in her)
                if(hold.Finger ? last.Way > 0 && way < 0 && FingersInLately(hold) : last.Way < 0 && way > 0) {
                    var speed = 0.4f + Math.Clamp(MathF.Abs(last.Speed) / 3f, 0f, 1.5f) * 0.6f;
                    MoanImpact(from, speed);
                    // (strokes: given - your hand on someone else's; received - any hand on yours, your own too)
                    if(me != 0) {
                        if(from == me) { config.StatStrokesTaken++; statsUnsaved = true; }
                        else if(on == me) { config.StatStrokesGiven++; statsUnsaved = true; }
                    }
                }
                // the shaft tugged by the hand: bobbing with it, the harder the faster it goes
                var moving = dt > 0 ? (grip - last.Grip) / dt : 0f;
                var eased = last.Speed + (moving - last.Speed) * (1f - MathF.Exp(-dt * 4f));
                // (as a grab pulls it: its spring chases the pull - up as the hand goes to the tip, down as it comes back)
                if(spring != null && TargetFor(from, PenisZone, out var t)) {
                    var dir = hold.ShaftDirWorld.LengthSquared() > 1e-6f ? Vector3.Normalize(hold.ShaftDirWorld) : Vector3.UnitZ;
                    var up = hold.UpWorld - dir * Vector3.Dot(hold.UpWorld, dir);
                    up = up.LengthSquared() > 1e-6f ? Vector3.Normalize(up) : Vector3.UnitY;
                    var pull = up * Math.Clamp(eased * 0.015f, -0.03f, 0.03f) * MathF.Max(hold.ShaftScale, 0.5f);
                    var (offset, turn) = GrabRules.GrabTargets(spring.Zone, ToModel(pull, t), t.Outward, t.SpinAxis, t.Size, Strength * config.PullLimit);
                    spring.BendDir = t.Outward;
                    spring.BendUp = t.BodyUp;
                    GrabRules.ClampBend(ref turn, t.Outward, t.BodyUp);
                    spring.OffsetTarget = offset;
                    spring.TurnTarget = turn;
                }
                handStrokeSeen[key] = (grip, way, eased);
            } else handStrokeSeen[key] = (grip, 0, 0f);
        }
        var now = new (nint From, nint On, int Which, bool Finger)[counted];
        for(var i = 0; i < counted; i++) now[i] = (strokes[i].From, strokes[i].On, strokes[i].Which, fingering.Contains(strokes[i]));
        handStrokesNow = now;
        fingersInNow = fingersIn;
        dpsPropTug = toyTug;
        if(handStrokeSeen.Count > seen.Count) foreach(var k in new List<(nint, nint, int)>(handStrokeSeen.Keys)) if(!seen.Contains(k)) handStrokeSeen.Remove(k);
    }

    /// <summary>A point that far along a chain of joints (0 the first, 1 the last; past 1: on out along the end) - on a
    /// smooth curve through them, not straight from joint to joint - and which way the curve runs there.</summary>
    private static bool ShaftCurveAt(List<Vector3> points, float t, out Vector3 at, out Vector3 dir) {
        at = dir = default;
        var n = points.Count;
        if(n < 2) return false;
        var lengths = new float[n];
        for(var i = 1; i < n; i++) lengths[i] = lengths[i - 1] + Vector3.Distance(points[i - 1], points[i]);
        var total = lengths[n - 1];
        if(total < 1e-5f) return false;
        var want = total * t;
        if(want >= total) {
            // (past the last joint: straight on, the way the curve ends)
            var endDir = SafeNormal(points[n - 1] - points[n - 2], Vector3.UnitZ);
            if(n >= 3) endDir = SafeNormal(endDir * 1.5f - SafeNormal(points[n - 2] - points[n - 3], endDir) * 0.5f, endDir);
            dir = endDir;
            at = points[n - 1] + endDir * (want - total);
            return true;
        }
        var seg = 0;
        while(seg < n - 2 && want > lengths[seg + 1]) seg++;
        var piece = MathF.Max(lengths[seg + 1] - lengths[seg], 1e-6f);
        var u = Math.Clamp((want - lengths[seg]) / piece, 0f, 1f);
        var p1 = points[seg];
        var p2 = points[seg + 1];
        var p0 = seg > 0 ? points[seg - 1] : 2 * p1 - p2;
        var p3 = seg + 2 < n ? points[seg + 2] : 2 * p2 - p1;
        var a = -p0 + 3 * p1 - 3 * p2 + p3;
        var b = 2 * p0 - 5 * p1 + 4 * p2 - p3;
        var c = -p0 + p2;
        at = 0.5f * (2 * p1 + c * u + b * u * u + a * u * u * u);
        dir = SafeNormal(0.5f * (c + 2 * b * u + 3 * a * u * u), SafeNormal(p2 - p1, Vector3.UnitZ));
        return float.IsFinite(at.X + at.Y + at.Z);
    }

    /// <summary>(The bone update, after the shaft's been posed this frame) where the hand holds it now and which way
    /// it runs there (world) - so a stroking hand rides the shaft as drawn this very frame, not as it was the last.</summary>
    private unsafe bool StrokeShaftNow(HandHold hold, out Vector3 at, out Vector3 dir) {
        at = dir = default;
        var chains = ZoneDef.All[hold.Zone].Chains;
        if(chains == null) return false;
        var pose = Pose(hold.Actor, out _);
        if(pose == null || pose->ModelInSync == 0 || !Root(hold.Actor, out var rootAt, out var rootTurn, out var rootScale)) return false;
        var body = HandBody(hold.Actor);
        for(var c = 0; c < chains.Length; c++) {
            if(hold.ChainIndex >= 0 && c != hold.ChainIndex) continue;
            var points = new List<Vector3>();
            foreach(var name in chains[c]) {
                if(!Read(pose, BoneIndex(body, pose, name), out var p, out _)) break;
                points.Add(rootAt + Vector3.Transform(p * rootScale, rootTurn));
            }
            if(ShaftCurveAt(points, hold.GripT, out at, out dir)) return true;
        }
        return false;
    }

    /// <summary>A stroking hand's spot on the shaft eased from one frame to the next - in the shaft owner's own frame, so
    /// it follows them walking or turning at once and only its own little hops along the shaft are smoothed out.</summary>
    private void SmoothStroke(HandHold hold, Vector3 at, Vector3 dir, float dt) {
        if(!Root(hold.Actor, out var rootAt, out var rootTurn, out var rootScale)) { hold.GripPointWorld = at; hold.ShaftDirWorld = dir; return; }
        var undo = Quaternion.Inverse(rootTurn);
        var size = MathF.Max(rootScale.Y, 0.01f);
        var localAt = Vector3.Transform(at - rootAt, undo) / size;
        var localDir = Vector3.Transform(dir, undo);
        // (only the way it runs is eased - lightly; where it is, never: the shaft moves with the animation, and an eased
        // spot trails behind it, off the shaft)
        if(!hold.StrokeKnown || Vector3.Dot(hold.StrokeDir, localDir) < 0.5f) hold.StrokeDir = localDir;
        else hold.StrokeDir = SafeNormal(hold.StrokeDir + (localDir - hold.StrokeDir) * (1f - MathF.Exp(-Math.Clamp(dt, 0f, 0.1f) * 30f)), localDir);
        hold.StrokeAt = localAt;
        hold.StrokeKnown = true;
        hold.GripPointWorld = rootAt + Vector3.Transform(hold.StrokeAt * size, rootTurn);
        hold.ShaftDirWorld = SafeNormal(Vector3.Transform(hold.StrokeDir, rootTurn), dir);
    }

    /// <summary>Where along the shaft a stroking hand is, that far into its stroke - the same sum on every screen.</summary>
    private static float StrokeGripAt(HandHold hold, double phase, float amount, bool two, int side) {
        // (never down against the body: the hand's middle half a hand and a bit from the base)
        var lowest = Math.Clamp(0.065f / MathF.Max(hold.ShaftLength, 0.05f), GripMin + 0.03f, 0.6f);
        // (both hands on the one shaft: the left one's strokes stop a hand's width short of the bottom, the right's a
        // hand's width short of the top - each its own speed and length, never on top of each other)
        var handWidth = Math.Clamp(0.09f / MathF.Max(hold.ShaftLength, 0.05f), 0.12f, 0.45f);
        if(two && side == 1) return MathF.Max(lowest, HandStrokeGrip(phase, lowest + handWidth, amount) - handWidth);
        return HandStrokeGrip(phase, two ? MathF.Min(lowest + handWidth, 0.9f) : lowest, amount);
    }

    private static readonly string[] HandThumbWays = { "The tip", "The base" };
    private static readonly string[] HandStrokeFroms = { "The side", "The top", "Underneath" };

    /// <summary>(The DPS window) your hand's strokes: how fast, how much of the shaft.</summary>
    internal bool HandDpsSettings(Settings config, float scale) {
        var changed = false;
        for(var side = 0; side < 2; side++) {
            var set = HandStrokeOf(side);
            // (green while that hand of yours is stroking)
            var inUse = false;
            foreach(var key in handDps.Keys) if(key.Side == side) inUse = true;
            if(!optionsWindow.DpsSection(side, (side == 0 ? "Left hand" : "Right hand") + "##handdpshead" + side, inUse, new Vector4(0.18f, 0.55f, 0.25f, 1f))) continue;
            ImGui.PushID(side == 0 ? "lefthand" : "righthand");
            var width = MathF.Min(200 * scale, ImGui.CalcItemWidth());   // (no wider than the pane it's in leaves room for the words)
            ImGui.SetNextItemWidth(width);
            changed |= ImGui.SliderFloat("Speed", ref set.Speed, 10f, 240f, "%.0f a minute");
            var amount = set.Amount * 100f;
            ImGui.SetNextItemWidth(width);
            if(ImGui.SliderFloat("Amount", ref amount, 10f, 100f, "%.0f%% of it")) { set.Amount = amount / 100f; changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("On a shaft: how much of it the strokes take.\nOn a pussy: how deep the fingers go.");
            ImGui.SetNextItemWidth(width);
            changed |= ImGui.Combo("Grip from", ref set.From, HandStrokeFroms, HandStrokeFroms.Length);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("Stroking only.");
            ImGui.SetNextItemWidth(width);
            changed |= ImGui.Combo("Thumb toward", ref set.Thumb, HandThumbWays, HandThumbWays.Length);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("Stroking only.");
            var left = set.Left * 100f;
            ImGui.SetNextItemWidth(width);
            if(ImGui.SliderFloat("Left / right", ref left, -10f, 10f, "%.1f cm")) { set.Left = left / 100f; changed = true; }
            var up = set.Up * 100f;
            ImGui.SetNextItemWidth(width);
            if(ImGui.SliderFloat("Up / down", ref up, -10f, 10f, "%.1f cm")) { set.Up = up / 100f; changed = true; }
            var thick = set.Thick * 100f;
            ImGui.SetNextItemWidth(width);
            if(ImGui.SliderFloat("Thickness", ref thick, -2f, 4f, "%+.1f cm")) { set.Thick = thick / 100f; changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("Stroking only.");
            ImGui.PopID();
        }
        return changed;
    }
}
