using System;
using System.Text;

namespace GrabbySlappy;

/// <summary>All that a resting hand can do to somebody who's said yes, seen to together: each a kind of AskedHands.</summary>
internal sealed class HandDeeds {
    internal Breath Breath { get; } = new();
    internal Chokes Chokes { get; }
    internal Pins Pins { get; }

    /// <param name="heldPlainly">Those two hold both hands the plain way, no other one picked.</param>
    /// <param name="localOne">Only on your screen (an actor of yours, the test copy): nobody to ask.</param>
    internal HandDeeds(Holds holds, Pairs pairs, PairRoster roster, Consents consents, Func<nint, nint, bool> heldPlainly, Func<nint, bool> localOne) {
        Chokes = new Chokes(holds, pairs, roster, consents, Breath, localOne);
        Pins = new Pins(holds, pairs, roster, consents, heldPlainly, localOne);
    }

    /// <summary>(The UI, every frame, after the hands' consent.)</summary>
    internal void Update() {
        Chokes.Update();
        Pins.Update();
    }

    /// <summary>(Off, logged out, unloading)</summary>
    internal void Clear() {
        Chokes.Clear();
        Pins.Clear();
    }

    internal void State(StringBuilder text) {
        Chokes.State(text);
        Pins.State(text);
    }

    internal static void Hear(RemotePlayer remote, System.Text.Json.JsonElement d) {
        remote.Consent.Choke.Hear(d);
        remote.Consent.Pin.Hear(d);
    }
}
