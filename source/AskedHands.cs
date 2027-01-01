using System;
using System.Text;

namespace GrabbySlappy;

/// <summary>Hands that do more than rest where they lie, once whoever they lie on has said yes: yours on others, pairs' on you, and what's told about it.</summary>
/// <param name="kind">What's asked, and answered.</param>
/// <param name="yes">Whose hands may do it to you.</param>
/// <param name="localOne">Only on your screen (an actor of yours, the test copy): nobody to ask.</param>
internal abstract class AskedHands(Holds holds, Pairs pairs, PairRoster roster, Consents consents, Consents.ConsentKind kind, HandYes yes, Func<nint, bool> localOne) {
    private string asking = string.Empty;

    protected Holds Holds => holds;
    protected Pairs Pairs => pairs;

    /// <summary>A hand of yours that does it or could, for the dial.</summary>
    /// <param name="Hard">How hard it's to, 0 to 1.</param>
    /// <param name="Ring">What the dial's ring shows of them, 0 to 1.</param>
    /// <param name="Waits">They haven't said yes.</param>
    internal readonly record struct Held(HandHold Hand, float Hard, float Ring, bool Waits, bool Refused);

    /// <summary>Somebody does it to you now, and you've said yes.</summary>
    internal bool OnYou { get; private set; }
    /// <summary>What your own dial's ring shows, 0 to 1.</summary>
    internal abstract float Ring { get; }
    /// <summary>The dial's there although nobody does it any more: it's not over yet.</summary>
    internal abstract bool Lasts { get; }

    // ---- what's different from one such thing to another

    /// <summary>The hand lies where it can be done.</summary>
    protected abstract bool On(HandHold hand);
    /// <summary>How hard the hand is to do it, 0 to 1, and how hard it does.</summary>
    protected abstract float Hard(HandHold hand);
    protected abstract void SetHard(HandHold hand, float hard);
    protected abstract float Shown(HandHold hand);
    protected abstract void SetShown(HandHold hand, float hard);
    /// <summary>How hard a pair says that hand of theirs is to.</summary>
    protected abstract float Hard(WantedHold said);
    protected abstract HandYesSaid SaidBy(RemotePlayer remote);
    /// <summary>What the dial's ring shows of a pair. Null: of somebody only on your screen.</summary>
    protected abstract float RingOf(RemotePlayer? remote);
    /// <summary>(Every frame) the hardest that anybody does it to you, 0: nobody.</summary>
    protected abstract void Suffer(float dt, float hardest);
    protected abstract void Step(RemotePlayer remote, float dt);
    /// <summary>What's asked of whoever it's done to, and the name the question goes by.</summary>
    protected abstract (string Id, string Text) Question { get; }
    /// <summary>How quickly the hand follows, a second.</summary>
    protected virtual float Eases => 7;
    /// <summary>The dial says of a hand that only lies there what it could do.</summary>
    protected virtual bool Offers(HandHold hand) => true;
    /// <summary>A question about it gets a no by itself, and none of yours begins.</summary>
    protected virtual bool DeclinedBy(Consents by) => false;
    private bool Declines => DeclinedBy(consents);

    /// <summary>(The UI, every frame, after the hands' consent.)</summary>
    internal void Update() {
        var me = Objects.LocalPlayer?.Address ?? 0;
        var dt = Math.Clamp(lastDt, 0, .1f);
        foreach(var hand in holds.Own) {
            if(hand == null) continue;
            // (out, or they've said no: over, and not on again by itself as they wake or the no runs out)
            // (declined for all: none is begun. One that they've said yes to goes on)
            if(Declines && Shown(hand) <= 0 || !On(hand) || !Has(hand.Actor) || PassedOut.Is(hand.Actor) || pairs.For(hand.Actor) is { } its && SaidBy(its).Refuses(roster.Uid)) SetHard(hand, 0);
            Ease(hand, Hard(hand) > 0 && Takes(hand.Actor, roster.Uid) ? Hard(hand) : 0, dt);
        }
        var hardest = 0f;
        var wants = string.Empty;
        foreach(var remote in pairs.All) {
            var does = false;
            for(var side = 0; side < 2; side++) {
                if(remote.Hands[side] is not { } hand) continue;
                var hard = remote.Grabs.Wanted[side] is { } said && On(hand) && !LalaOnly(hand.Actor) && !DrawnLalafell(remote.Owner) ? Hard(said) : 0;
                var taken = hard > 0 && (hand.Actor == me ? yes.Accepted(remote.Uid) : Takes(hand.Actor, remote.Uid));
                Ease(hand, taken ? hard : 0, dt);
                if(hard <= 0 || hand.Actor != me) continue;
                does = true;
                if(taken) hardest = MathF.Max(hardest, hard);
            }
            yes.Note(remote.Uid, does);
            if(does && !yes.Accepted(remote.Uid) && !yes.ToldNo(remote.Uid) && (wants.Length == 0 || remote.Uid == asking)) wants = remote.Uid;
            Step(remote, dt);
        }
        if(Client.IsGPosing) hardest = 0;   // (a picture's being made: time stands still for it)
        OnYou = hardest > 0;
        Suffer(dt, hardest);
        Ask(wants);
    }

    private void Ease(HandHold hand, float to, float dt) => SetShown(hand, Shown(hand) + Math.Clamp(to - Shown(hand), -dt * Eases, dt * Eases));

    /// <summary>Somebody a hand of yours may ask: a pair, or only on your screen. Not yourself.</summary>
    private bool Has(nint who) => who != (Objects.LocalPlayer?.Address ?? 0) && !LalaOnly(who) && (localOne(who) || pairs.For(who) != null);

    /// <summary>Whether they've said yes to that one's hand. Of a stranger nothing's known: no.</summary>
    private bool Takes(nint who, string by) => localOne(who) || pairs.For(who) is { } remote && SaidBy(remote).Takes(by);

    private void Ask(string uid) {
        asking = uid;
        if(uid.Length == 0 || PassedOut.Me || !pairs.ByCode.TryGetValue(uid, out var remote) || remote.Owner == 0) return;
        if(Declines) { consents.DenyConsent(kind, uid); return; }
        var name = pairs.NameOf(remote.Owner);
        var (id, text) = Question;
        var answer = consents.ConsentPrompt(id, remote, name, text);
        if(answer != Consents.ConsentChoice.Pending) consents.RecordConsent(kind, answer, uid, name);
    }

    /// <summary>Enough, says whoever it's done to: a no to every hand that does it now, ticked or not. The hands may stay where they are.</summary>
    internal void GetFree() {
        var me = Objects.LocalPlayer?.Address ?? 0;
        foreach(var remote in pairs.All)
            for(var side = 0; side < 2; side++)
                if(remote.Hands[side] is { } hand && hand.Actor == me && remote.Grabs.Wanted[side] is { } said && Hard(said) > 0) consents.DenyConsent(kind, remote.Uid);
    }

    /// <summary>The hand of yours that does it or lies where it could, the hardest first. Null: none.</summary>
    internal Held? Yours() {
        HandHold? best = null;
        foreach(var hand in holds.Own) if(hand != null && On(hand) && Has(hand.Actor) && !PassedOut.Is(hand.Actor) && (best == null || Hard(hand) >= Hard(best))) best = hand;
        if(best == null) return null;
        var theirs = pairs.For(best.Actor);
        var refused = theirs != null && SaidBy(theirs).Refuses(roster.Uid);
        if(Hard(best) <= 0 && (Declines || !refused && !Offers(best))) return null;
        return new(best, Hard(best), RingOf(theirs), Hard(best) > 0 && !Takes(best.Actor, roster.Uid), refused);
    }

    /// <summary>(Off, logged out, unloading)</summary>
    internal virtual void Clear() {
        (OnYou, asking) = (false, string.Empty);
        yes.Forget();
    }

    // ---------------------------------------------------------------- pairs

    /// <summary>Whose hands you take, of those that do it, and whose you've just refused. Read in HandYesSaid.cs; how hard a hand does it is said with the
    /// hand (HandsSync.cs). Not there: nobody's taken, nobody's refused.</summary>
    protected void Answers(StringBuilder text, string yesWord, string noWord) {
        var taken = new StateList(text, yesWord);
        var count = 0;
        foreach(var remote in pairs.All) if(count < HandYesSaid.Most && Asked(remote) && yes.Accepted(remote.Uid)) { taken.Name(remote.Uid); count++; }
        taken.End();
        var refused = new StateList(text, noWord);
        count = 0;
        foreach(var remote in pairs.All) if(count < HandYesSaid.Most && yes.ToldNo(remote.Uid)) { refused.Name(remote.Uid); count++; }
        refused.End();
    }

    private bool Asked(RemotePlayer remote) {
        var mine = Presence.MyIdent();
        foreach(var said in remote.Grabs.Wanted) if(said != null && Hard(said) > 0 && said.To == mine) return true;
        return false;
    }
}
