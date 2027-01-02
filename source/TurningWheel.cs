using System;
using System.Collections.Generic;
using SlappyProps;

namespace GrabbySlappy;

/// <summary>A wheel to spin that's out, as it is on this screen just now: how far round it is, what it has picked, how it's painted. No game in here.</summary>
internal sealed class TurningWheel {
    private const int LastMost = 6;
    private const float Late = 2;                          // (seconds: come upon that long after it stopped, and it's no news)
    private const int LongAgo = 85800;                     // (seconds: longer, and by the clock it's still to come. They have another time than you: it's only just begun)
    private const double Between = .045;                   // (seconds from one click of a pin to the next at least: it rattles, it doesn't buzz)
    private readonly List<WheelSlice> last = [];
    private SpinWheel shown = new([], true);               // (as it was a frame ago)
    private double since, clicked = -99; private float from, way;         // (when it began to turn, how far round it was then, how far it goes)

    /// <summary>It's been heard of before: the next spin is seen from its beginning.</summary>
    internal bool Known { get; private set; }
    /// <summary>What's on it, where it's to stop.</summary>
    internal SpinWheel Wheel { get; private set; } = new([], true);
    internal bool Turns { get; private set; }
    /// <summary>How far round it is, clockwise.</summary>
    internal float Turn { get; private set; }
    /// <summary>When it stopped, if you were there for that. Else long ago.</summary>
    internal double PickedAt { get; private set; } = -99;
    /// <summary>What it stopped at so far, as it is now: the newest first.</summary>
    internal IReadOnlyList<WheelSlice> Last => last;
    /// <summary>Its picture: another number whenever that's another; the part that stands out in it. -1: none.</summary>
    internal int Look { get; private set; } internal int StandsOut { get; private set; } = -1;
    /// <summary>It's drawn as it is, and stays so.</summary>
    internal bool Still { get; private set; }
    /// <summary>Where what it picked is written over it, on the screen.</summary>
    internal SteadySpot Label { get; } = new();
    /// <summary>How far you are from it, metres; when it was last there at all.</summary>
    internal float Off { get; private set; } = 99; internal double SeenAt { get; private set; }

    internal void There(double now, float off) => (SeenAt, Off) = (now, off);
    /// <summary>As whoever keeps it says it is.</summary>
    internal void Is(SpinWheel wheel) => Wheel = wheel;
    /// <summary>Spun, by whoever keeps it.</summary>
    /// <param name="random">A number below that one.</param>
    internal void Spin(double now, Func<int, int> random) { if(!Turns && Wheel.CanSpin) Wheel = Wheel.Spin(RoastSaid.Told(now), random); }
    /// <summary>(Its bones are written) as it is now.</summary>
    internal void Drawn() => Still = !Turns;

    /// <summary>What there is to be heard of it in a frame: a pin gone by the pointer, slowly enough to be heard by itself; whether it's just stopped.</summary>
    internal readonly record struct News(bool Clicks, bool Slow, bool Stopped);

    /// <summary>(Every frame) from how it was to how it is by now.</summary>
    internal News Step(double now) {
        var (was, wheel, had) = (shown, Wheel, Known); (shown, Known) = (wheel, true); var cut = wheel.Cut; bool clicks = false, slow = false, stopped = false;
        if(!wheel.Same(was.Slices)) last.Clear();
        if(!wheel.Same(was.Slices) || wheel.Parts != was.Parts) (Look, Still) = (Look + 1, false);
        if(wheel.Spun != was.Spun && wheel.Picked != null) {
            // (come upon it as it turns: as far as it is by then. Heard of as it began: all of it, whatever the clocks say)
            var ago = had ? 0 : RoastSaid.Ago(wheel.Began, now, LongAgo);
            from = Turn % MathF.Tau; way = WheelRoll.Way(from, WheelRoll.Of(wheel.Lands, wheel.Within, cut), wheel.Spun);
            (since, Turns, Still) = (now - ago, true, false);
        } else if(wheel.Picked == null) Turns = false;
        if(Turns) {
            var before = Turn; var t = (float)Math.Min(now - since, LongAgo); Turn = from + WheelRoll.After(t, way);
            if(t < WheelRoll.Lasts) { if(WheelRoll.Pins(Turn, cut) > WheelRoll.Pins(before, cut) && now - clicked >= Between) (clicks, slow, clicked) = (true, now - clicked > 3 * Between, now); }
            else {
                (Turns, Turn) = (false, WheelRoll.Of(wheel.Lands, wheel.Within, cut)); stopped = t < WheelRoll.Lasts + Late;
                if(stopped) PickedAt = now;
                last.Insert(0, wheel.On(wheel.Lands)); if(last.Count > LastMost) last.RemoveAt(LastMost);
            }
        }
        var stands = !Turns && wheel.Picked != null ? wheel.PartAt(wheel.Lands) : -1;
        if(stands != StandsOut) (StandsOut, Look) = (stands, Look + 1);
        return new(clicks, slow, stopped);
    }
}
