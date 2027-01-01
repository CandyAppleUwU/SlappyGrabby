using System;
using System.Collections.Generic;
using System.Text;

namespace GrabbySlappy;

/// <summary>Whose hands may do one thing to you: those you've ticked, and whoever you've said yes to for this once.</summary>
/// <param name="tick">The tick for a pair.</param>
/// <param name="autoTick">...for an auto pair.</param>
internal sealed class HandYes(PairList pairList, HandYes.Tick<SyncPair> tick, HandYes.Tick<AutoPairPref> autoTick) {
    internal delegate ref bool Tick<in T>(T whose);

    private const double NoFor = 20, OnceFor = 3;   // (seconds: a no lasts, a once outlasts the hand)

    private readonly Dictionary<string, double> once = new();   // (when they last did it)
    private readonly Dictionary<string, double> denied = new();
    private readonly Func<SyncPair, bool> ticked = p => tick(p);
    private readonly Func<AutoPairPref, bool> autoTicked = a => autoTick(a);
    private static double Now => clock.Elapsed.TotalSeconds;

    // (no default for everybody: it's given to one at a time. Nor does another yes cover it, DPS neither)
    private bool Ticked(string uid) => pairList.Chosen(uid, ticked, autoTicked, false);

    internal bool ToldNo(string uid) => denied.TryGetValue(uid, out var until) && until > Now;
    internal bool Accepted(string uid) => !PassedOut.Me && !ToldNo(uid) && (once.ContainsKey(uid) || Ticked(uid));

    internal void Once(string uid) => once[uid] = Now;
    internal void Deny(string uid) {
        once.Remove(uid);
        denied[uid] = Now + NoFor;
    }

    /// <summary>(Every frame) whether they do it: a once is over when they haven't for a moment.</summary>
    internal void Note(string uid, bool does) {
        if(!once.TryGetValue(uid, out var at)) return;
        if(does) once[uid] = Now;
        else if(Now - at > OnceFor) once.Remove(uid);
    }

    internal void Unticked(string uid) => once.Remove(uid);

    // ---- the ticks

    /// <summary>A yes: for always with somewhere to keep it, else for this once.</summary>
    internal void Allow(SyncPair? pair, AutoPairPref? auto, string uid) {
        if(pair != null) tick(pair) = true;
        else if(auto != null) autoTick(auto) = true;
        else Once(uid);
    }
    internal void Set(SyncPair pair, bool to) { if(tick(pair) && !to) Unticked(pair.Uid); tick(pair) = to; }
    internal void Set(AutoPairPref auto, bool to) { if(autoTick(auto) && !to) Unticked(auto.Uid); autoTick(auto) = to; }
    /// <summary>A pair now, an auto pair till now: their tick goes along, if it was that code's.</summary>
    internal void Take(SyncPair pair, AutoPairPref had, bool same) => tick(pair) = autoTick(had) && same;
    /// <summary>An auto pair again: only what's still allowed.</summary>
    internal void Leave(AutoPairPref auto, SyncPair pair) => autoTick(auto) &= tick(pair);

    internal void EndOnce() => once.Clear();
    internal void Forget() { once.Clear(); denied.Clear(); }
}
