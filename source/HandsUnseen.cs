using System;
using System.Collections.Generic;

namespace GrabbySlappy;

/// <summary>Somebody's hands that aren't posed this frame, because nobody sees them or a hold on a throat has that arm: what's theirs goes on all the same.</summary>
internal sealed class HandsUnseen(HandPoser handPoser, LooseChains looseChains, Perf perf) {
    /// <summary>Somebody in a hold on a throat: only the arm that's not in it is posed, from where that left it - of whoever's held, neither. False: they're in none.</summary>
    internal bool BesideThroat(nint who, HandSlots set, bool local, List<nint> followed, bool cheap) {
        var body = BodyFor(who);
        if(!body.InThroatHold()) return false;
        Pass(who, set, body);
        // (out of the set meanwhile: that arm isn't put back, nor reaches for anything)
        var (left, right) = (set[0], set[1]);
        for(var side = 0; side < 2; side++) if(body.ThroatHas(side)) set.Drop(side);
        if(set[0] != null || set[1] != null) using(perf.Time("hands: beside a throat")) handPoser.ApplyHandSet(who, set, local, followed, afterKiss: true, cheap: cheap);
        if(body.ThroatHas(0)) set.Take(0, left);
        if(body.ThroatHas(1)) set.Take(1, right);
        return true;
    }

    /// <summary>A pair's hands not posed this frame (off the screen, far off): only their time goes on - a slap that's over
    /// by then is over, not played once you look; one let go of is gone once it would be.</summary>
    /// <param name="throat">Only those a hold on a throat has of this body.</param>
    internal void Pass(nint owner, HandSlots set, Body? throat = null) {
        for(var side = 0; side < 2; side++) {
            if(set[side] is not { } hold || throat?.ThroatHas(side) == false) continue;
            hold.OwnerOut = PassedOut.Is(owner);
            if(hold.Slap) { if(HandPoser.SlapStep(hold, lastDt)) hold.Strike.SlapImpact = null; }
            else hold.Weight = Math.Clamp(hold.Weight + (hold.GoesBack ? -lastDt / ReleaseTime : lastDt / HandPoser.ReachTime), 0, 1);
            if(!hold.Releasing || hold.Weight > 0) continue;
            set.Drop(side);
            if(hold.Zone == LooseChains.HairZone) looseChains.ForgetHairIfFree(hold.Actor);
        }
    }
}
