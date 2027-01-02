using System;
using System.Text;
using System.Text.Json;
using GrabbySlappy;

namespace SlappyProps;

// A wheel to spin. Whoever put it up says what's on it and where it stops, everybody's screen turns it there by itself (WheelRoll.cs).
/// <summary>A wheel to spin as everybody knows it: its slices, who may spin it, how often it's been spun, where it stopped.</summary>
/// <param name="Open">Not only whoever put it up may spin it.</param>
/// <param name="Spun">How many times so far. 0: not yet.</param>
/// <param name="Lands">Between which two pins the pointer is in the end, counted round it (Cut). -1: something else is on it since.</param>
/// <param name="Within">...and how far into that part, percent.</param>
/// <param name="Began">When the last spin began, as RoastSaid tells a moment.</param>
/// <param name="Times">How often each slice is on it, if there's room for that.</param>
internal sealed record SpinWheel(WheelSlice[] Slices, bool Open, int Spun = 0, int Lands = -1, int Within = 50, int Began = 1, int Times = 1) {
    /// <summary>How few there have to be to spin it, how many fit so that they can still be read; how often each can be on it; how many pins it has at least.</summary>
    internal const int Least = 2, Most = 30, TimesMost = 3; private const int Pins = 12;
    /// <summary>How big one may be, in the size it's made.</summary>
    internal const float Biggest = 5;
    private const int SpunMost = 9999, WithinLeast = 12, WithinMost = 88;   // (never right on the line between two)

    /// <summary>How often so many slices can be on it at most.</summary>
    internal static int Fits(int slices) => Math.Clamp(Most / Math.Max(slices, 1), 1, TimesMost);
    /// <summary>How many parts it's painted in: all of its slices, as often as they're on it.</summary>
    internal int Parts => Slices.Length * Math.Min(Times, Fits(Slices.Length));
    // (a few big parts have pins within them too, as many each: it rattles as any other wheel does)
    private int Each => (Pins + Parts - 1) / Math.Max(Parts, 1);
    /// <summary>How many pins there are round it. Each part has as many of them, so each slice is as likely as any other.</summary>
    internal int Cut => Parts * Each;
    /// <summary>Which part is between those two pins.</summary>
    internal int PartAt(int pin) => pin / Each;
    /// <summary>What's on it there.</summary>
    internal WheelSlice On(int pin) => Slices[PartAt(pin) % Slices.Length];
    internal bool CanSpin => Slices.Length >= Least;
    /// <summary>What it stopped at. Null: it hasn't been spun as it is now.</summary>
    internal WheelSlice? Picked => Lands >= 0 && Lands < Cut ? On(Lands) : null;

    /// <summary>Spun once more: every slice on it as likely as any other.</summary>
    /// <param name="random">A number below that one.</param>
    internal SpinWheel Spin(int began, Func<int, int> random) =>
        this with { Spun = Spun % SpunMost + 1, Lands = random(Cut), Within = WithinLeast + random(WithinMost - WithinLeast + 1), Began = began };

    /// <summary>Those on it from now on: whatever it stopped at before isn't what it says any more.</summary>
    internal SpinWheel With(WheelSlice[] slices, int times) => Same(slices) && times == Times ? this : this with { Slices = slices, Times = times, Lands = -1 };
    internal bool Same(WheelSlice[] slices) => Slices.AsSpan().SequenceEqual(slices);

    // ---- pairs
    /// <summary>,"spin": which one it is, then all of the above.</summary>
    internal string Say(string key) {
        var text = new StringBuilder(80 + Slices.Length * 24);
        text.Append(",\"spin\":[\"").Append(key).Append("\",").Append(Open ? 1 : 0).Append(',').Append(Times).Append(',').Append(Spun).Append(',').Append(Lands).Append(',').Append(Within).Append(',').Append(Began);
        foreach(var slice in Slices) text.Append(",\"").Append(JsonEncodedText.Encode(slice.Say(), System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping).Value).Append('"');
        return text.Append(']').ToString();
    }
    /// <summary>A pair's, as they say it. Null: none, or it can't be one.</summary>
    internal static (string Key, SpinWheel Wheel)? Hear(JsonElement d) {
        if(!d.Says("spin", out var said) || said.ValueKind != JsonValueKind.Array || said.GetArrayLength() is not (>= 7 and <= 7 + Most) || said[0].ValueKind != JsonValueKind.String || said[0].GetString() is not { Length: > 0 and < 24 } key) return null;
        Span<int> numbers = stackalloc int[6];
        for(var i = 0; i < 6; i++) if(!said[i + 1].NumInt32(out numbers[i])) return null;
        var slices = new WheelSlice[said.GetArrayLength() - 7];
        for(var i = 0; i < slices.Length; i++) {
            if(said[i + 7].ValueKind != JsonValueKind.String || WheelSlice.Hear(said[i + 7].GetString()) is not { } slice) return null;
            slices[i] = slice;
        }
        var wheel = new SpinWheel(slices, numbers[0] == 1, Math.Clamp(numbers[2], 0, SpunMost), -1, Math.Clamp(numbers[4], WithinLeast, WithinMost), Math.Clamp(numbers[5], 1, 864000), Math.Clamp(numbers[1], 1, TimesMost));
        return (key, wheel with { Lands = Math.Clamp(numbers[3], -1, wheel.Cut - 1) });
    }
}
