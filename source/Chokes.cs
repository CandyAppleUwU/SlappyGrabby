using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using Dalamud.Game.ClientState.Keys;

namespace GrabbySlappy;

/// <summary>Who holds whom by the throat: you, or pairs, you among the held; what it does to whoever's held, and what's told of it.</summary>
/// <remarks>Whoever's held has the last word: whether it happens at all, how much breath they have, and when it's over.</remarks>
/// <param name="localOne">Only on your screen (an actor of yours, the test copy): nobody to ask.</param>
internal sealed class Chokes(Holds holds, Pairs pairs, PairRoster roster, Consents consents, Breath breath, Func<nint, bool> localOne, Keys keys) {
    private const float Near = 3, Far = 5;      // (metres: to take hold, and to keep it)
    private const float AtBack = -.35f;         // (stood this far round behind somebody: from behind. The cosine)
    private const float Pull = .35f, PullFree = .085f, Calms = 1.1f, Slips = .14f;   // (struggling: a pull of it, how much of the way free that is; a second: how both go again)

    private readonly Dictionary<(nint Holder, nint Held), ThroatShow> shows = ByAddress.Map<(nint Holder, nint Held), ThroatShow>(k => k.Holder, k => k.Held);
    private readonly Breath theirs = new();     // (of one only on your screen)
    private string asking = string.Empty;
    private float fight;
    private bool spaceDown;
    private nint whom;
    private ThroatTold mine;

    private ThroatPoser? poser;

    /// <summary>What poses everybody in it.</summary>
    internal ThroatPoser Poser => poser ??= new(shows);

    /// <summary>How it goes with the one you hold, for the dial.</summary>
    internal readonly record struct Held(nint Who, in ThroatTold Told, float Breath, float Free, bool Waits);

    /// <summary>Who you have by the throat, or reach for. Null: nobody.</summary>
    internal Held? Yours => whom == 0 ? null : new(whom, mine, localOne(whom) ? theirs.Left : pairs.For(whom)?.Consent.Choke.Breath ?? 1, pairs.For(whom)?.Consent.Choke.Free ?? 0, !Takes(whom, roster.Uid));

    /// <summary>Somebody has you by the throat now, and you've said yes.</summary>
    internal bool OnYou { get; private set; }
    /// <summary>...how hard, the hardest of them. And how far you've got yourself free.</summary>
    internal float Hard { get; private set; }
    internal float Free { get; private set; }
    internal float Left => breath.Left;

    // ---------------------------------------------------------------- yours on others

    /// <summary>Somebody whose throat you may ask for now: a pair, or one only on your screen; near enough, awake, and not one who's just refused.</summary>
    internal bool May(nint who) => who != 0 && !consents.DeclinesChoke && !OnYou && !PassedOut.Me && Has(who) && !PassedOut.Is(who) && pairs.For(who)?.Consent.Choke.Refuses(roster.Uid) != true && Apart(who) < Near;

    internal bool Take(nint who, bool two, bool left) {
        if(whom != 0 || !May(who) || (localOne(who) ? "here" : pairs.IdentOf(who)) is not { Length: > 0 } to) return false;
        (whom, mine) = (who, new(to, two, left, Behind(who), 0, 0));
        Hands();
        theirs.Clear();
        return true;
    }

    /// <summary>Your hands that are round it now: what they held is let go of. The other one's free for anything.</summary>
    private void Hands() {
        holds.Throat.Are(whom == 0 ? 0 : mine.Two ? 3 : mine.Left ? 1 : 2);
        for(var side = 0; side < 2; side++) {
            if(!holds.Throat.Has(side)) continue;
            if(holds.Own[side] is { Releasing: false } had) had.LetGo(HandRelease.All);
            holds.ForgetParked(side);
        }
    }

    internal void Change(bool two, bool left) {
        mine = mine with { Two = two, Left = left };
        Hands();
    }
    internal void Squeeze(float to) => mine = mine with { Squeeze = Math.Clamp(to, 0, 1) };
    internal void Lift(float to) => mine = mine with { Lift = Math.Clamp(to, 0, 1) };
    internal void LetGo() {
        whom = 0;
        Hands();
    }

    /// <summary>You stand at their back.</summary>
    internal static bool Behind(nint who) {
        if(!Root(Objects.LocalPlayer?.Address ?? 0, out var at, out _, out _) || !Root(who, out var there, out var turn, out _)) return false;
        var (way, ahead) = (new Vector2(at.X - there.X, at.Z - there.Z), Vector3.Transform(Vector3.UnitZ, turn));
        return way.Length() > .05f && Vector2.Dot(Vector2.Normalize(way), Vector2.Normalize(new(ahead.X, ahead.Z))) < AtBack;
    }

    private static float Apart(nint who) =>
        Root(Objects.LocalPlayer?.Address ?? 0, out var at, out _, out _) && Root(who, out var there, out _, out _) && MathF.Abs(at.Y - there.Y) < 2.5f ? new Vector2(at.X - there.X, at.Z - there.Z).Length() : float.MaxValue;

    /// <summary>A pair, or only on your screen. Not you, and no Lalafell.</summary>
    private bool Has(nint who) => who != (Objects.LocalPlayer?.Address ?? 0) && !LalaOnly(who) && !SelfLalafell && (localOne(who) || pairs.For(who) != null);

    /// <summary>Whether they've said yes to that one. Of a stranger nothing's known: no.</summary>
    private bool Takes(nint who, string by) => localOne(who) || pairs.For(who) is { } remote && remote.Consent.Choke.Takes(by);

    // ---------------------------------------------------------------- every frame

    /// <summary>(The UI, every frame, after the hands' consent.)</summary>
    internal void Update() {
        var me = Objects.LocalPlayer?.Address ?? 0;
        var dt = Math.Clamp(lastDt, 0, .1f);
        // (out, gone, too far, or they've said no or broken free: over)
        if(whom != 0 && (me == 0 || !ObjectAlive(whom) || PassedOut.Me || OnYou || !Has(whom) || PassedOut.Is(whom) || pairs.For(whom)?.Consent.Choke.Refuses(roster.Uid) == true || Apart(whom) > Far)) whom = 0;
        if(whom != 0 && Takes(whom, roster.Uid)) {
            if(localOne(whom)) { theirs.Step(dt, Load(mine)); if(theirs.Left <= 0) { whom = 0; } }
            if(whom != 0) Show(me, whom).Say(mine, localOne(whom) ? theirs.Left : pairs.For(whom)!.Consent.Choke.Breath, pairs.For(whom)?.Consent.Choke.Fight ?? 0);
        }
        Hands();
        var (load, hard, on, wants) = (0f, 0f, false, string.Empty);
        foreach(var remote in pairs.All) {
            remote.Consent.Choke.Step(dt);
            var said = remote.Owner != 0 && !LalaOnly(remote.Owner) ? remote.Consent.Choke.Holds ?? Older(remote) : null;
            var onMe = said is { } s && s.To == Presence.MyIdent();
            consents.Choke.Note(remote.Uid, onMe);
            if(said is not { } told) continue;
            if(!onMe) {
                if(pairs.ByIdent.TryGetValue(told.To, out var them) && them != 0 && them != remote.Owner && !PassedOut.Is(them) && !LalaOnly(them) && Takes(them, remote.Uid) && pairs.For(them) is { } its) Show(remote.Owner, them).Say(told, its.Consent.Choke.Breath, its.Consent.Choke.Fight);
                continue;
            }
            if(SelfLalafell || me == 0) continue;
            if(!consents.Choke.Accepted(remote.Uid)) { if(!consents.Choke.ToldNo(remote.Uid) && (wants.Length == 0 || remote.Uid == asking)) wants = remote.Uid; continue; }
            (on, load, hard) = (true, MathF.Max(load, Load(told)), MathF.Max(hard, told.Squeeze));
            Show(remote.Owner, me).Say(told, breath.Left, fight);
        }
        if(Client.IsGPosing) load = 0;   // (a picture's being made: time stands still for it)
        (OnYou, Hard) = (on, hard);
        breath.Step(dt, load);
        fight = MathF.Max(0, fight - dt * Calms);
        Free = on ? MathF.Max(0, Free - dt * Slips) : 0;
        foreach(var (who, show) in shows) if(!show.Tick(dt)) shows.Remove(who);
        Ask(wants);
    }

    private ThroatShow Show(nint holder, nint held) => shows.TryGetValue((holder, held), out var show) ? show : shows[(holder, held)] = new();

    /// <summary>What it costs, as the hand that hard would that Breath takes: a light squeeze is some of it, and hanging by the neck takes air however light the hand.</summary>
    private static float Load(in ThroatTold told) => MathF.Sqrt(MathF.Max(told.Squeeze * (.5f + .5f * told.Squeeze), .4f * told.Lift));

    /// <summary>A version before this one squeezed with a hand that rested there, and said so with the hand ("sq").</summary>
    private static ThroatTold? Older(RemotePlayer remote) {
        var (left, right) = (Squeezes(remote.Grabs.Wanted[0]), Squeezes(remote.Grabs.Wanted[1]));
        return (left ?? right) is { } one ? new(one.To, left != null && right != null, left != null, false, MathF.Max(left?.Squeeze ?? 0, right?.Squeeze ?? 0), 0) : null;
        static WantedHold? Squeezes(WantedHold? said) => said is { Squeeze: > 0 } ? said : null;
    }

    private void Ask(string uid) {
        asking = uid;
        if(uid.Length == 0 || PassedOut.Me || !pairs.ByCode.TryGetValue(uid, out var remote) || remote.Owner == 0) return;
        if(consents.DeclinesChoke) { consents.DenyConsent(Consents.ConsentKind.Choke, uid); return; }
        var name = pairs.NameOf(remote.Owner);
        var answer = consents.ConsentPrompt("choke", remote, name, "wants to choke you (18+).");
        if(answer != Consents.ConsentChoice.Pending) consents.RecordConsent(Consents.ConsentKind.Choke, answer, uid, name);
    }

    // ---------------------------------------------------------------- others on you

    /// <summary>Enough: a no to everybody who has you now, ticked or not.</summary>
    internal void GetFree() {
        foreach(var remote in pairs.All) if(HasMe(remote)) consents.DenyConsent(Consents.ConsentKind.Choke, remote.Uid);
    }

    /// <summary>One more pull at their hands. Many of them, quickly, and you're free: harder the harder they squeeze, and the less breath you've left.</summary>
    internal void Struggle() {
        if(!OnYou) return;
        fight = MathF.Min(1, fight + Pull);
        Free += PullFree * (1 - .45f * Hard) * (.45f + .55f * breath.Left);
        if(Free < 1) return;
        Free = 0;
        foreach(var remote in pairs.All) if(HasMe(remote)) consents.Choke.Broke(remote.Uid);
    }

    /// <summary>(Every game tick, before the game reads its keys) Space struggles while somebody has you, and you don't jump.</summary>
    internal void StruggleKey() {
        if(!OnYou || keys.Typing || keys.Capturing != 0) { spaceDown = false; return; }
        var down = (Keys.GetAsyncKeyState((int)VirtualKey.SPACE) & 0x8000) != 0 && Keys.GameInFront();
        if(down && !spaceDown) Struggle();
        spaceDown = down;
        if(Services.Keys[VirtualKey.SPACE]) Services.Keys[VirtualKey.SPACE] = false;
    }

    private static bool HasMe(RemotePlayer remote) => (remote.Consent.Choke.Holds ?? Older(remote)) is { } said && said.To == Presence.MyIdent();

    /// <summary>(Off, logged out, unloading)</summary>
    internal void Clear() {
        breath.Clear();
        shows.Clear();
        Poser.Clear();
        (OnYou, asking, fight, Free, Hard, whom, spaceDown) = (false, string.Empty, 0, 0, 0, 0, false);
        Hands();
        consents.Choke.Forget();
    }

    // ---------------------------------------------------------------- pairs

    // ("chk": whose hands on your throat you take, "chn": whose you don't just now, "brt": how much breath you've left, "chf": how much you struggle, "che": how
    // far you've got free. "thr": whose throat you hold or reach for - "b" with the left hand 0, the right 1, both 2; "bh" from behind; "sq" how hard; "lf" how
    // far up. Read in ChokeSaid.cs. Not there: nobody's taken, nobody's refused, all of it, not at all, nobody's)
    internal void State(StringBuilder text) {
        var yes = new StateList(text, "chk");
        var count = 0;
        foreach(var remote in pairs.All) if(count < ChokeSaid.Most && HasMe(remote) && consents.Choke.Accepted(remote.Uid)) { yes.Name(remote.Uid); count++; }
        yes.End();
        var no = new StateList(text, "chn");
        count = 0;
        foreach(var remote in pairs.All) if(count < ChokeSaid.Most && consents.Choke.ToldNo(remote.Uid)) { no.Name(remote.Uid); count++; }
        no.End();
        if(breath.Left < .99f) text.Append(",\"brt\":").Number(MathF.Round(breath.Left * 20) / 20);
        if(OnYou && fight > .05f) text.Append(",\"chf\":").Number(MathF.Round(fight * 10) / 10);
        if(OnYou && Free > .02f) text.Append(",\"che\":").Number(MathF.Round(Free * 20) / 20);
        if(whom == 0 || localOne(whom)) return;
        text.Append(",\"thr\":{\"to\":\"").Append(mine.To).Append("\",\"b\":").Append(mine.Two ? 2 : mine.Left ? 0 : 1);
        if(mine.Behind) text.Append(",\"bh\":1");
        if(mine.Squeeze > 0) text.Append(",\"sq\":").Number(MathF.Round(mine.Squeeze * 20) / 20);
        if(mine.Lift > 0) text.Append(",\"lf\":").Number(MathF.Round(mine.Lift * 20) / 20);
        text.Append('}');
    }
}
