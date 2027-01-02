using System;
using System.Collections.Generic;

namespace GrabbySlappy;

/// <summary>The latest bone pass's shaft measurements for the exact links that produced them, in metres.</summary>
internal sealed class DpsDepth {
    private readonly Dictionary<(nint From, nint On, int Which), (uint Giver, uint Receiver, float Inside, float Length)> samples =
        ByAddress.Map<(nint From, nint On, int Which), (uint, uint, float, float)>(key => key.From, key => key.On);
    private int frame;
    private long at;

    // Bones and the IPC gate both run on the game's thread. Even a skipped bend must forget the last reading.
    internal void Begin() {
        samples.Clear();
        frame = renderFrame;
        at = Environment.TickCount64;
    }

    internal void Note(nint from, nint on, int which, float inside, float length) {
        if(which is < 0 or > DpsLink.Tits || !float.IsFinite(inside) || !float.IsFinite(length) || length <= 0) return;
        samples[(from, on, which)] = (Presence.Number(from), Presence.Number(on), Math.Clamp(inside, 0, length), length);
    }

    internal (float Inside, float Length) Read(nint from, nint on, int which) {
        if(frame != renderFrame || Environment.TickCount64 - at > 250 ||
            !samples.TryGetValue((from, on, which), out var sample) ||
            sample.Giver != Presence.Number(from) || sample.Receiver != Presence.Number(on)) return default;
        return (sample.Inside, sample.Length);
    }
}
