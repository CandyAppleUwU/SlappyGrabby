using System;
using System.Collections.Generic;

namespace SlappyProps;

/// <summary>What's written on a wheel of yours, as it is in its menu: a row for each slice, empty ones too, how often each is on it, and whether others may spin it. Each new wheel begins with an empty one.
/// A row somebody's still at stays on the wheel as it was: pairs aren't told of every letter, and nobody's wheel is painted anew for it.</summary>
/// <param name="random">A number below that one.</param>
internal sealed class WheelMenu(Func<int, int> random) {
    private readonly List<WheelSlice> rows = Fresh(random);
    private WheelSlice[]? named;
    private (int Row, WheelSlice Was, int Frame) at = (-1, default, -9);   // (the row somebody's at, what was on it before, when they last were)
    private bool waits;                                    // (that one's left out of what's named)

    internal IReadOnlyList<WheelSlice> Rows => rows;
    internal bool Others { get; private set; }
    internal void Lets(bool others) => Others = others;
    /// <summary>How often each slice is on it, if there's room.</summary>
    internal int Times { get; private set; } = 1;
    internal void Repeats(int times) => Times = Math.Clamp(times, 1, SpinWheel.TimesMost);
    internal bool Full => rows.Count >= SpinWheel.Most;
    internal bool Few => rows.Count <= SpinWheel.Least;
    /// <summary>There'd be enough on it to spin it, with what's being typed.</summary>
    internal bool Enough { get { var some = 0; foreach(var row in rows) if(row.Name.Length > 0) some++; return some >= SpinWheel.Least; } }

    /// <summary>(Every frame somebody types into that row, or goes through its colours) on the wheel it's as it was, till they've done with it.</summary>
    /// <param name="was">As it was before this frame.</param>
    internal void At(int row, WheelSlice was, int frame) {
        if(at.Row != row) named = null;                    // (on to another one: the last one's done)
        at = (row, at.Row == row && frame - at.Frame is 0 or 1 ? at.Was : was, frame);
    }
    /// <summary>All of it goes on the wheel as it is now.</summary>
    internal void Done() => at = (-1, default, -9);
    /// <summary>What's on the wheel: those with something written on them, but for what's still being done.</summary>
    internal WheelSlice[] Named(int frame) {
        var now = at.Row >= 0 && frame - at.Frame is 0 or 1;
        if(named != null && waits == now) return named;
        waits = now;
        var those = new List<WheelSlice>(); for(var i = 0; i < rows.Count; i++) if((now && i == at.Row ? at.Was : rows[i]) is { Name.Length: > 0 } row) those.Add(row);
        return named = those.ToArray();
    }

    internal void Is(int row, WheelSlice slice) { if(rows[row] != slice) (rows[row], named) = (slice, null); }
    /// <summary>One more, in a colour none of the others has. False: there's no room.</summary>
    internal bool Add() { if(Full) return false; rows.Add(Blank(rows, random)); return true; }
    internal void Remove(int row) { if(Few) return; Done(); rows.RemoveAt(row); named = null; }
    /// <summary>All of them in other colours.</summary>
    internal void Shuffle() {
        Done();
        var had = new List<WheelSlice>(); foreach(var row in rows) had.Add(Blank(had, random) with { Name = row.Name });
        rows.Clear(); rows.AddRange(had); named = null;
    }

    private static List<WheelSlice> Fresh(Func<int, int> random) { var rows = new List<WheelSlice>(); while(rows.Count < SpinWheel.Least) rows.Add(Blank(rows, random)); return rows; }
    private static WheelSlice Blank(List<WheelSlice> had, Func<int, int> random) => new(string.Empty, WheelColours.Next(had.ConvertAll(slice => slice.Colour), random));
}
