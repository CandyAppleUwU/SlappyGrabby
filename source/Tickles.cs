using System;
using System.Text;

namespace GrabbySlappy;

/// <summary>Hands that tickle the ticklish spot they rest on, and how far gone that has you.</summary>
internal sealed class Tickles(Holds holds, Pairs pairs, PairRoster roster, Consents consents, Giggles giggles, Func<nint, bool> localOne)
    : AskedHands(holds, pairs, roster, consents, Consents.ConsentKind.Tickle, consents.Tickle, localOne) {
    private static readonly TimeSpan OffersFor = TimeSpan.FromSeconds(6);

    internal override float Ring => giggles.Level;
    internal override bool Lasts => giggles.Level > .03f && !PassedOut.Me;

    protected override bool On(HandHold hand) => hand.OnTicklish;
    protected override float Hard(HandHold hand) => hand.Wrap.Tickle;
    protected override void SetHard(HandHold hand, float hard) => hand.Wrap.Tickle = hard;
    protected override float Shown(HandHold hand) => hand.Wrap.TickleShown;
    protected override void SetShown(HandHold hand, float hard) => hand.Wrap.TickleShown = hard;
    protected override float Hard(WantedHold said) => said.Tickle;
    protected override HandYesSaid SaidBy(RemotePlayer remote) => remote.Consent.Tickle.Hands;
    protected override float RingOf(RemotePlayer? remote) => remote?.Consent.Tickle.Laughs ?? 0;
    // (in GPose they stay as gone as they are: that's what the picture is of)
    protected override void Suffer(float dt, float hardest) { if(!Client.IsGPosing) giggles.Step(dt, hardest); }
    protected override void Step(RemotePlayer remote, float dt) => remote.Consent.Tickle.Step(dt);
    protected override (string Id, string Text) Question => ("tickle", "wants to tickle you.");
    // (a hand at somebody's side is mostly just that: the dial says for a moment that it could)
    protected override bool Offers(HandHold hand) => DateTime.UtcNow - hand.PlacedAt < OffersFor;

    internal override void Clear() {
        giggles.Clear();
        base.Clear();
    }

    // ("tka": whose tickling hand you take, "tkn": whose you've just refused, "tkl": how far gone you are. Read in TickleSaid.cs. How hard a hand tickles is
    // said with the hand: "tk", HandsSync.cs. Not there: nobody's taken, nobody's refused, not laughing)
    internal void State(StringBuilder text) {
        Answers(text, "tka", "tkn");
        if(giggles.Level > .02f) text.Append(",\"tkl\":").Number(MathF.Round(giggles.Level * 20) / 20);
    }
}
