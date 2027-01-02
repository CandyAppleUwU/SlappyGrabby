using System.Collections.Generic;

namespace GrabbySlappy;

/// <summary>Starts one held actor's own climax while the DPS that prompted it still runs.</summary>
internal sealed class PlaybackClimax(AnimationSync animation) {
    // The shot list belongs to the bone update. Keep a second click from starting the same actor again,
    // including before their first shot has reached that list.
    private readonly Dictionary<nint, double> started = ByAddress.Map<double>();

    internal void Clear() => started.Clear();

    internal bool Ready(nint actor, nint me, DpsLinks links, Climaxes climaxes, double now) {
        if(!Here(actor) || !links.Has(actor)) return false;
        // A single action uses every active link of this actor. A separate DPS outside playback isn't ours to affect.
        foreach(var link in links)
            if(link.Has(actor) && !Here(link.From == actor ? link.On : link.From)) return false;
        if(actor != me) {
            var timing = climaxes.Of(actor);
            if(timing.SoloT >= 0 || timing.ReceiverT(now) >= 0 || started.TryGetValue(actor, out var at) && now - at < ClimaxLength) return false;
        }
        return true;
    }

    internal bool Start(nint actor, bool external, nint me, Climaxes climaxes, double now) {
        climaxes.HeartCumFor(actor, me, now, external, immediate: true);
        if(actor == me) return climaxes.ClimaxOn || climaxes.ReceiverPending || climaxes.ReceiverClimaxOn;
        ByAddress.MakeRoom(started, 40, actor);
        started[actor] = now;
        return true;
    }

    private bool Here(nint actor) => animation.AnimHeld(actor) && ObjectAlive(actor) && !DrawnLalafell(actor) && !PassedOut.Is(actor);
}
