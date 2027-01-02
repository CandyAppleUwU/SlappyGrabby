using System;

namespace SlappyProps;

/// <summary>How a wheel to spin turns: off fast, slower and slower, and to a stop at the part it was told. Radians, clockwise as you look at it.</summary>
internal static class WheelRoll {
    /// <summary>How long it turns, seconds.</summary>
    internal const float Lasts = 8.5f;
    private const float Starts = .45f, Slows = 3.1f;               // (how long it takes to get going; how much of it is over early)
    private const int Rounds = 6;                                  // (whole ones at least)
    // (its model, metres: how far out the pins are; how far below what the pointer hangs from; how near to its middle one touches it)
    private const float PinsOut = .692f, PinsDown = .128f, Touches = .017f;

    /// <summary>Which way round it is with that part under the pointer, so far into it.</summary>
    internal static float Of(int part, int within, int cut) => cut <= 0 ? 0 : Fair(-(part + within / 100f) * MathF.Tau / cut);

    /// <summary>How far it goes all in all, from how it is now to there.</summary>
    internal static float Way(float from, float to, int spun) => Fair(to - from) + MathF.Tau * (Rounds + spun % 3);
    /// <summary>How far round it's come by then, of that way.</summary>
    internal static float After(float seconds, float way) {
        if(seconds <= 0) return 0;
        if(seconds >= Lasts) return way;
        // (at an even gain of speed first, then losing it: the two meet at the same speed)
        var share = Starts * Slows / (2 * (Lasts - Starts) + Starts * Slows);
        if(seconds < Starts) { var t = seconds / Starts; return way * share * t * t; }
        var left = 1 - (seconds - Starts) / (Lasts - Starts);
        return way * (share + (1 - share) * (1 - MathF.Pow(left, Slows)));
    }

    /// <summary>How many pins have gone by the pointer once it's come that far round.</summary>
    internal static int Pins(float turn, int cut) => cut <= 0 ? 0 : (int)MathF.Floor(turn / MathF.Tau * cut + 1e-4f);
    /// <summary>How far the pointer's pushed aside by the pin that's at it. 0: by none - so it is wherever a wheel stops.</summary>
    internal static float Push(float turn, int cut) {
        if(cut <= 0) return 0;
        // (the pins stand on the lines between the parts: how far this one's past the pointer's middle)
        var each = MathF.Tau * PinsOut / cut; var past = turn / MathF.Tau * cut; past = (past - MathF.Round(past)) * each;
        return MathF.Abs(past) > Touches ? 0 : MathF.Atan((past + Touches) / PinsDown);
    }

    private static float Fair(float turn) { turn %= MathF.Tau; return turn < 0 ? turn + MathF.Tau : turn; }
}
