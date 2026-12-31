using System;
using System.Text;

namespace GrabbySlappy;

/// <summary>Hands that hold both of somebody's and pin them, as high as they're held.</summary>
internal sealed class Pins(Holds holds, Pairs pairs, PairRoster roster, Consents consents, Func<nint, nint, bool> heldPlainly, Func<nint, bool> localOne)
    : AskedHands(holds, pairs, roster, consents, Consents.ConsentKind.Pin, consents.Pin, localOne) {
    private static readonly TimeSpan OffersFor = TimeSpan.FromSeconds(6);
    private float high;

    internal override float Ring => high;
    internal override bool Lasts => false;

    protected override float Eases => 1.6f;   // (an arm's length takes its time, up and down)
    protected override bool On(HandHold hand) => hand is { Releasing: false, Away: false } && HoldsFast(hand) is var by and not 0 && heldPlainly(by, hand.Actor);
    protected override float Hard(HandHold hand) => hand.Joined.Pin;
    protected override void SetHard(HandHold hand, float hard) => hand.Joined.Pin = hard;
    protected override float Shown(HandHold hand) => hand.Joined.PinShown;
    protected override void SetShown(HandHold hand, float hard) => hand.Joined.PinShown = hard;
    protected override float Hard(WantedHold said) => said.Pin;
    protected override HandYesSaid SaidBy(RemotePlayer remote) => remote.Consent.Pin;
    // (the ring is how high they're held: that's of your hands, not of them)
    protected override float RingOf(RemotePlayer? remote) {
        var most = 0f;
        foreach(var hand in Holds.Own) if(hand != null) most = MathF.Max(most, hand.Joined.PinShown);
        return most;
    }
    protected override void Suffer(float dt, float hardest) => high += Math.Clamp(hardest - high, -dt * Eases, dt * Eases);
    protected override void Step(RemotePlayer remote, float dt) { }
    protected override (string Id, string Text) Question => ("pin", "wants to pin you by your hands.");
    // (two who hold both hands mostly just do that: the dial says for a moment that it could)
    protected override bool Offers(HandHold hand) => DateTime.UtcNow - hand.PlacedAt < OffersFor;

    /// <summary>Whose hand this is, if they hold both of that one's and neither holds on in return. 0: not so.</summary>
    private nint HoldsFast(HandHold hand) {
        if(!Holds.OnTheirHand(hand, hand.Actor) || OwnerOf(hand) is not (not 0 and var by) || !Holds.HoldsBoth(by, hand.Actor)) return 0;
        var theirs = hand.Actor == SelfActor()?.Address ? Holds.Own : Pairs.For(hand.Actor)?.Hands;
        if(theirs != null) foreach(var back in theirs) if(Holds.OnTheirHand(back, by)) return 0;
        return by;
    }

    private nint OwnerOf(HandHold hand) {
        if(Holds.Own[hand.Side] == hand) return SelfActor()?.Address ?? 0;
        foreach(var remote in Pairs.All) if(remote.Hands[hand.Side] == hand) return remote.Owner;
        return 0;
    }

    internal override void Clear() {
        high = 0;
        base.Clear();
    }

    // ("pna": whose hands may pin you, "pnn": whose you've just refused. How high they'd hold yours is said with the hand: "pn", HandsSync.cs. Not there:
    // nobody's taken, nobody's refused, and both hands held as ever)
    internal void State(StringBuilder text) => Answers(text, "pna", "pnn");
}
