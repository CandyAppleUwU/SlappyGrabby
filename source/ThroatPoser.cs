using System;
using System.Collections.Generic;
using Ape.Holding;

namespace GrabbySlappy;

/// <summary>Poses whoever holds somebody by the throat, and whoever's held, before anything else of ours touches them.</summary>
/// <remarks>How the two stand, reach and hang is APE's (ThroatHold). From the game's own pose, whole, each frame: nothing of ours is in what it starts from.</remarks>
internal sealed unsafe class ThroatPoser(IReadOnlyDictionary<(nint Holder, nint Held), ThroatShow> shows) {
    private const int Parts = 16;

    private sealed class Two {
        public HeldBody? Holder, Held;
        public ushort Race;
        public ThroatHold? Pose;
    }

    private readonly Dictionary<(nint Holder, nint Held), Two> twos = ByAddress.Map<(nint Holder, nint Held), Two>(k => k.Holder, k => k.Held);
    private readonly Dictionary<(nint Who, int Part), HeldBody> known = ByAddress.Map<(nint Who, int Part), HeldBody>(k => k.Who);
    private readonly List<(HeldBody Body, nint Who, int Part)> written = new();
    private readonly ChokedFace face = new();

    /// <summary>The throat you hold is out of your reach.</summary>
    internal bool TooFar { get; private set; }
    /// <summary>How far up the one you hold can be lifted, in metres.</summary>
    internal float Room { get; private set; }

    /// <summary>(The bone update, first of all.)</summary>
    internal void Pose() {
        written.Clear();
        if(shows.Count == 0) { if(known.Count > 0) { twos.Clear(); known.Clear(); } return; }
        foreach(var (who, show) in shows) {
            try { Pose(who.Holder, who.Held, show); }
            catch(Exception ex) {   // (one pair read wrong: from scratch on the next frame, and not every bone update stopped)
                twos.Remove(who);
                Log.Warning($"[throat] not posed ({ex})");
            }
        }
    }

    private void Pose(nint holder, nint held, ThroatShow show) {
        var now = show.Now(clock.Elapsed.TotalSeconds);
        if(now.Hold <= 0) {   // (only the breath's caught)
            if(!PassedOut.Is(held)) Hung(held, null, now, show.Relief);
            return;
        }
        var one = HeldBody.Pose(holder, 0, out _);
        var other = HeldBody.Pose(held, 0, out _);
        if(one == null || other == null) return;
        var (a, b) = (For(holder, 0, one, -1), For(held, 0, other, -1));
        if(!twos.TryGetValue((holder, held), out var two)) twos[(holder, held)] = two = new();
        var race = DrawnRace(held, out _);
        if(two.Pose == null || two.Holder != a || two.Held != b || two.Race != race) (two.Holder, two.Held, two.Race, two.Pose) = (a, b, race, new(a.Rig.Skeleton, b.Rig.Skeleton, race));
        if(!two.Pose.Whole || !a.Stand(holder) || !b.Stand(held) || !a.Read(one) || !b.Read(other)) return;
        if(!BodyFor(holder).InThroatHold(2)) a.Begin(BodyFor(holder));
        if(!BodyFor(held).InThroatHold(2)) b.Begin(BodyFor(held));
        two.Pose.Pose(a.Rig, b.Rig, now);
        a.Come(lastDt);
        b.Come(lastDt);
        if(holder == Objects.LocalPlayer?.Address) (TooFar, Room) = (two.Pose.TooFar, two.Pose.Room);
        Put(a, one, holder, 0, show.Arms);
        Hung(holder, a, null, 0);
        // (they've gone down: that's who poses them, and only the hands are taken back)
        if(PassedOut.Is(held)) return;
        Put(b, other, held, 0, 3);
        Hung(held, b, now, show.Relief);
    }

    private HeldBody For(nint who, int part, FFXIVClientStructs.Havok.Animation.Rig.hkaPose* pose, int hangsOn) =>
        known[(who, part)] = HeldBody.For(known.GetValueOrDefault((who, part)), pose, hangsOn);

    private void Put(HeldBody body, FFXIVClientStructs.Havok.Animation.Rig.hkaPose* pose, nint who, int part, int arms = 0) {
        if(!body.Write(pose)) return;
        written.Add((body, who, part));
        if(part == 0) BodyFor(who).ThroatPosed(arms);
    }

    /// <summary>What hangs on the body's bones - the face, the hair, a hat: moved along with them, and the face given its look.</summary>
    /// <param name="body">Null: the body's as the game has it.</param>
    private void Hung(nint who, HeldBody? body, Moment? look, float relief) {
        for(var part = 1; part < Parts; part++) {
            var pose = HeldBody.Pose(who, part, out var on);
            if(pose == null) continue;
            var it = For(who, part, pose, on);
            var wears = look != null && it.IsFace;
            var moves = body != null && on >= 0 && on < body.Rig.Now.Length;
            if(!wears && !moves || !it.Read(pose)) continue;
            if(wears) face.Pose(it.Rig, look!.Value, relief);
            if(moves) it.Rig.Along(body!.Was(on), body.Rig.Now[on]);
            Put(it, pose, who, part);
        }
    }

    /// <summary>(Render, every plugin done with the bones.) How what we wrote is drawn.</summary>
    internal void Drawn() {
        foreach(var (body, who, part) in written) {
            var pose = HeldBody.Pose(who, part, out _);
            if(pose != null && HeldBody.For(body, pose, body.HangsOn) == body) body.Drawn(pose);
        }
        written.Clear();
    }

    internal void Clear() {
        twos.Clear();
        known.Clear();
        written.Clear();
        (TooFar, Room) = (false, 0);
    }
}
