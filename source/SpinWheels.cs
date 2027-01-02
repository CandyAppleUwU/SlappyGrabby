using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using SlappyProps;

namespace GrabbySlappy;

// Whoever put a wheel up keeps it: what's on it, who may spin it, where it stops. Pairs are told that and turn theirs by themselves, so everybody sees the
// same wheel stop at the same thing. A pair who spins it asks whoever keeps it.
/// <summary>The wheels to spin that are out: each turns, stops, and shows what it picked.</summary>
internal sealed class SpinWheels(GameParts parts, GameHub games) : Game(parts, games) {
    /// <summary>How near you've to be to spin it, how near to be told what it picked, how near to hear it. Metres, of one as it's made.</summary>
    internal const float Reach = 5, Sees = 16; private const float Hears = 24;
    private const string Ask = "spinit";
    private const double Asks = 6, Rests = 1;              // (seconds: so long a pair says it, and whoever keeps it hears it once; what's on it is told anew that often at most)
    // (its model: what it turns about, what the pointer hangs from, its bones)
    internal static readonly Vector3 Hub = new(0, -.11f, 1.22f), Hangs = new(0, -.174f, 2.04f);
    internal const float Rim = .72f; private const int BoneWheel = 1, BonePointer = 2, BonePins = 3, Bones = 40;

    private readonly Dictionary<long, TurningWheel> lives = new();   // (by the prop's number)
    private readonly PaintedProp pictures = new(parts.Models.ModelOf, () => RpClock, WheelFace.Size, WheelFace.Mips);
    private (string Key, int Count, double At) asks = (string.Empty, 0, -99);
    private readonly Dictionary<long, WheelMenu> menus = new();   // (of yours, by the prop's number)

    internal SpinWheelHud Hud { get; } = new(parts, games);
    internal bool Any => lives.Count > 0;
    internal static bool Is(Prop p) => p.Rig.Kind == "wheel";
    internal TurningWheel? Of(RpItem item) => lives.GetValueOrDefault(item.P.Id);
    internal static Vector3 Middle(RpItem item) => item.P.World(Hub);

    // ---- what's on yours
    internal WheelMenu MenuOf(RpItem item) { if(!menus.TryGetValue(item.P.Id, out var menu)) menus[item.P.Id] = menu = new(RandomNumberGenerator.GetInt32); return menu; }

    // ---- spinning it
    /// <summary>Why it can't be spun by you now. Null: it can.</summary>
    internal string? CantSpin(TurningWheel live, RpItem item) =>
        live.Turns ? "It's still turning." : !(item.From.Length == 0 ? MenuOf(item).Enough : live.Wheel.CanSpin) ? item.From.Length == 0 ? "Put at least two slices on it first." : "There's nothing on it yet."
        : item.From.Length > 0 && !live.Wheel.Open ? "Only whoever put it up can spin it." : live.Off > Reach * item.P.Size ? "Come closer to the wheel." : null;
    internal void Spin(RpItem item) {
        if(Of(item) is not { } live) return;
        if(CantSpin(live, item) is { } why) { rpSaid = why; return; }
        if(SelfActor() is { } me) RpLookTo(me.Address, Middle(item), WheelRoll.Lasts);
        if(item.From.Length == 0) SpinMine(live, item, RpClock); else asks = (PoolKey(item), asks.Count % 900 + 1, RpClock);
    }

    // ---- going on
    /// <summary>(The UI, every frame)</summary>
    internal void Step() {
        var now = RpClock; var at = Vector3.Zero; var there = SelfActor() is { } me && Root(me.Address, out at, out _, out _);
        foreach(var item in props.All) {
            if(!Is(item.P) || item.Going || !item.P.Placed) continue;
            if(!lives.TryGetValue(item.P.Id, out var live)) lives[item.P.Id] = live = new();
            live.There(now, there ? Vector3.Distance(at, item.P.Grip.At) : 99);
            if(item.From.Length == 0) Mind(live, item, now);
            else if(pairs.ByCode.TryGetValue(item.From, out var pair) && pair.Games.Spin is { } said && said.Key == item.Key) live.Is(said.Wheel);
            else if(!live.Known) continue;                     // (nothing heard of it yet)
            var (clicks, slow, stopped) = live.Step(now);
            if((clicks || stopped) && live.Off < Hears && its.Models.Seen(item)) { if(clicks) PlaySound("rp_wheel_tick", item.P.World(Hangs), slow ? .42f : .30f, 16, (nint)item.P.Owner); if(stopped) PlaySound("rp_kart_win", Middle(item), .45f, 18, (nint)item.P.Owner); }
            if(item is { Shown: true, Hidden: false } && pictures.Step(item, live.Look)) Paint(item, live.Look, live.Wheel, live.StandsOut);
        }
        List<long>? gone = null; foreach(var (id, live) in lives) if(now - live.SeenAt > 3) (gone ??= []).Add(id);
        if(gone != null) foreach(var id in gone) { pictures.Forget(id); lives.Remove(id); menus.Remove(id); }
    }
    private void Paint(RpItem item, int which, SpinWheel wheel, int stands) => pictures.Paint(item, which, stopping => WheelFace.Paint(wheel, stands, stopping));

    /// <summary>Yours: as it is in its menu - but nothing changes on one that's turning -, and spun for a pair who'd like that.</summary>
    private void Mind(TurningWheel live, RpItem item, double now) {
        if(!live.Turns) Takes(live, item);
        if(!live.Wheel.Open) return;
        var key = PoolKey(item);
        foreach(var pair in pairs.All) {
            if(pair.Owner == 0 || pair.Games.SpinAsks is not { } said || said.Key != key || said.Count == pair.Games.SpinSeen) continue;
            pair.Games.SpinSeen = said.Count;
            SpinMine(live, item, now);
        }
    }
    private void Takes(TurningWheel live, RpItem item) { var menu = MenuOf(item); var wheel = live.Wheel.With(menu.Named(renderFrame), menu.Times); live.Is(wheel.Open == menu.Others ? wheel : wheel with { Open = menu.Others }); }
    // (with all that's in its menu, a word half typed too: put on it afterwards, that would take back what it picked)
    private void SpinMine(TurningWheel live, RpItem item, double now) { if(live.Turns) return; MenuOf(item).Done(); Takes(live, item); live.Spin(now, RandomNumberGenerator.GetInt32); }

    // ---- as it's drawn
    internal bool Stirs(RpItem item) => Of(item) is not { Still: true };
    internal Part[] Parts(RpItem item) {
        var live = Of(item); var parts = item.DrinkParts?.Length == Bones ? item.DrinkParts : null;
        if(parts != null && live is { Still: true }) return parts;
        if(parts == null) { item.DrinkParts = parts = new Part[Bones]; Array.Fill(parts, Part.Identity); }
        var turn = live?.Turn ?? 0; var cut = live?.Wheel.Cut ?? 0;
        parts[BoneWheel] = Round(turn, 1);
        // (a pin on each line between two parts, and within big ones; none on a bare one)
        for(var i = 0; i < SpinWheel.Most; i++) parts[BonePins + i] = i < cut ? Round(turn + i * MathF.Tau / cut, 1) : Round(0, .0001f);
        parts[BonePointer] = Part.Map(Hangs, Hangs, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -WheelRoll.Push(turn, cut)), Vector3.One);
        live?.Drawn();
        return parts;
        static Part Round(float by, float size) => Part.Map(Hub, Hub, Quaternion.CreateFromAxisAngle(Vector3.UnitY, by), new(size));
    }

    // ---- pairs
    /// <summary>,"spin": the one you've put up; "spinit": that you'd like to spin theirs.</summary>
    internal string Say() {
        if(lives.Count == 0) return string.Empty;
        var said = string.Empty;
        foreach(var item in props.All) if(item.From.Length == 0 && item.Key.Length > 0 && Of(item) is { } live) {
            // (all of it goes out each time any of it is new: other colours over and over are told once a second, a spin at once)
            if((!ReferenceEquals(told.Wheel, live.Wheel) || told.Key != item.Key) && (told.Key != item.Key || told.Wheel?.Spun != live.Wheel.Spun || RpClock - told.At is < 0 or >= Rests)) told = (live.Wheel, item.Key, live.Wheel.Say(item.Key), RpClock);
            said = told.Text; break;
        }
        return RpClock - asks.At is >= 0 and < Asks && asks.Key[0] != '#' ? said + string.Create(CultureInfo.InvariantCulture, $",\"{Ask}\":[\"{JsonEncodedText.Encode(asks.Key)}\",{asks.Count}]") : said;
    }
    private (SpinWheel? Wheel, string Key, string Text, double At) told = (null, string.Empty, string.Empty, 0);
    internal static void Hear(RemotePlayer remote, JsonElement d) {
        remote.Games.Spin = SpinWheel.Hear(d);
        remote.Games.SpinAsks = d.Says(Ask, out var one) && one.ValueKind == JsonValueKind.Array && one.GetArrayLength() >= 2 && one[0].ValueKind == JsonValueKind.String && one[0].GetString() is { Length: > 0 and < 24 } key && one[1].NumInt32(out var count) && count is > 0 and < 1000 ? (key, count) : null;
        // (the first that's heard of them may be old: it isn't done for that. Not said any more: whatever they say next is new)
        if(remote.Games.SpinAsks is not { } asked) remote.Games.SpinSeen = 0; else if(remote.Games.SpinSeen < 0) remote.Games.SpinSeen = asked.Count;
    }
    internal void Off() { pictures.Off(); lives.Clear(); menus.Clear(); asks = (string.Empty, 0, -99); Hud.AsksNoMore(); }
}
