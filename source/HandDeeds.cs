using System;
using System.Text;

namespace GrabbySlappy;

/// <summary>All that a resting hand can do to somebody who's said yes, seen to together: each a kind of AskedHands.</summary>
internal sealed class HandDeeds {
    internal Breath Breath { get; } = new();
    internal Giggles Giggles { get; } = new();
    internal Chokes Chokes { get; }
    internal Tickles Tickles { get; }

    /// <param name="localOne">Only on your screen (an actor of yours, the test copy): nobody to ask.</param>
    internal HandDeeds(Holds holds, Pairs pairs, PairRoster roster, Consents consents, Func<nint, bool> localOne) {
        Chokes = new Chokes(holds, pairs, roster, consents, Breath, localOne);
        Tickles = new Tickles(holds, pairs, roster, consents, Giggles, localOne);
    }

    /// <summary>(The UI, every frame, after the hands' consent.)</summary>
    internal void Update() {
        Chokes.Update();
        Tickles.Update();
    }

    /// <summary>(Off, logged out, unloading)</summary>
    internal void Clear() {
        Chokes.Clear();
        Tickles.Clear();
    }

    internal void State(StringBuilder text) {
        Chokes.State(text);
        Tickles.State(text);
    }

    internal static void Hear(RemotePlayer remote, System.Text.Json.JsonElement d) {
        remote.Consent.Choke.Hear(d);
        remote.Consent.Tickle.Hear(d);
    }
}
