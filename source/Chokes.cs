using System;
using System.Text;

namespace GrabbySlappy;

/// <summary>Hands that squeeze the throat they rest on, and what that takes of your breath.</summary>
internal sealed class Chokes(Holds holds, Pairs pairs, PairRoster roster, Consents consents, Breath breath, Func<nint, bool> localOne)
    : AskedHands(holds, pairs, roster, consents, Consents.ConsentKind.Choke, consents.Choke, localOne) {
    internal override float Ring => breath.Left;
    internal override bool Lasts => breath.Left < .97f && !PassedOut.Me;

    protected override bool On(HandHold hand) => hand.OnThroat;
    protected override float Hard(HandHold hand) => hand.Wrap.Squeeze;
    protected override void SetHard(HandHold hand, float hard) => hand.Wrap.Squeeze = hard;
    protected override float Shown(HandHold hand) => hand.Wrap.SqueezeShown;
    protected override void SetShown(HandHold hand, float hard) => hand.Wrap.SqueezeShown = hard;
    protected override float Hard(WantedHold said) => said.Squeeze;
    protected override HandYesSaid SaidBy(RemotePlayer remote) => remote.Consent.Choke.Hands;
    protected override float RingOf(RemotePlayer? remote) => remote?.Consent.Choke.Breath ?? 1;
    protected override void Suffer(float dt, float hardest) => breath.Step(dt, hardest);
    protected override void Step(RemotePlayer remote, float dt) => remote.Consent.Choke.Step(dt);
    protected override (string Id, string Text) Question => ("choke", "wants to choke you (18+).");
    // (the 18+ options out of sight)
    protected override bool DeclinedBy(Consents by) => by.DeclinesChoke;

    internal override void Clear() {
        breath.Clear();
        base.Clear();
    }

    // ("chk": whose squeezing hand you take, "chn": whose you've just refused, "brt": how much breath you've left. Read in ChokeSaid.cs. How hard a hand squeezes
    // is said with the hand: "sq", HandsSync.cs. Not there: nobody's taken, nobody's refused, all of it)
    internal void State(StringBuilder text) {
        Answers(text, "chk", "chn");
        if(breath.Left < .99f) text.Append(",\"brt\":").Number(MathF.Round(breath.Left * 20) / 20);
    }
}
