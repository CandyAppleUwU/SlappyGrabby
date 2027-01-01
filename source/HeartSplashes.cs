using System;
using System.Threading;
using Dalamud.Plugin.Ipc;

namespace GrabbySlappy;

/// <summary>Passes the held cast's liquid pulses to the other plugin's heart display, at most once per UI frame.</summary>
internal sealed class HeartSplashes(AnimationSync animation) {
    private ICallGateProvider<float, float, object>? splash;
    private ICallGateProvider<float, float, float, object>? kinds;
    private float outside, inside, clear;

    internal void Register(Shots shots, Jets jets, Climaxes climaxes, Settings config) {
        splash = IpcGates.Event<float, float>("Heart.Splash");
        kinds = IpcGates.Event<float, float, float>("Heart.SplashKinds");
        // These run during posing. Keep only the strengths, never an address or a reference to a fluid run.
        shots.PanelFrame += (before, now) => Peaks(climaxes, jets, config, before, now);
        shots.Pulse += (who, strength) => { if(animation.AnimHeld(who)) Interlocked.Exchange(ref outside, strength); };
        jets.Gush += (who, strength) => { if(animation.AnimHeld(who)) Interlocked.Exchange(ref clear, strength); };
    }

    // Read the same clocks as the poses, on their thread. Never start a shot or jet for the panel.
    private void Peaks(Climaxes climaxes, Jets jets, Settings config, double before, double now) {
        var cast = animation.HeldActors;
        if(cast.IsEmpty || !config.Enabled || SelfLalafell || SelfActor() is not { } me) return;
        foreach(var actor in cast) {
            var timing = climaxes.Of(actor);
            var shot = timing.Shot(now);
            if(shot is { Inside: false } && config.CumOn) continue;   // Shots.Emit owns it, even with a simultaneous body reaction.
            var elapsed = shot is { } pulse ? now - pulse.At : timing.ReceiverT(now);
            if(elapsed < 0) continue;
            var start = now - elapsed;
            // Keep the real gushes in charge through the end of this climax, including after the stream stops.
            if(config.CumOn && jets.JetFlowing(actor == me.Address ? 0 : actor, false, start)) continue;
            if(!ObjectAlive(actor) || DrawnLalafell(actor)) continue;
            if(shot is { } timed) {
                // With world fluids off, both kinds come from the clock. Partners can peak in the same frame.
                ref var strength = ref (timed.Inside ? ref inside : ref outside);
                for(var i = 0; i < ClimaxPulses.Length; i++)
                    if(before < start + ClimaxPulses[i] && start + ClimaxPulses[i] <= now)
                        Interlocked.CompareExchange(ref strength, ClimaxPulseStrength[i], 0);
            } else {
                // A softer spray on every other wave, starting at the peak.
                for(var i = 0; i < ReceiverWaves.Length; i += 2) {
                    var at = start + ReceiverBuild + ReceiverWaves[i];
                    if(before < at && at <= now) Interlocked.CompareExchange(ref clear, .75f * ReceiverWaveStrength[i], 0);
                }
            }
        }
    }

    internal void Clear() {
        Interlocked.Exchange(ref outside, 0);
        Interlocked.Exchange(ref inside, 0);
        Interlocked.Exchange(ref clear, 0);
    }

    internal void Publish(Settings config) {
        if(Volatile.Read(ref outside) == 0 && Volatile.Read(ref inside) == 0 && Volatile.Read(ref clear) == 0) return;
        var external = Interlocked.Exchange(ref outside, 0);
        var internalShot = Interlocked.Exchange(ref inside, 0);
        var squirt = Interlocked.Exchange(ref clear, 0);
        if(!animation.AnimHolding || !AdultOptions.AdultShown(config)) return;
        // Older panels have one white channel. Keep the emitted shot in charge when they coincide.
        try { splash?.SendMessage(external != 0 ? external : internalShot, squirt); } catch(Exception ex) { IpcGates.Failed("Heart.Splash", ex); }
        try { kinds?.SendMessage(external, internalShot, squirt); } catch(Exception ex) { IpcGates.Failed("Heart.SplashKinds", ex); }
    }
}
