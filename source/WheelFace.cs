using System;
using System.Buffers;
using System.Numerics;
using System.Threading;
using SlappyProps;

namespace GrabbySlappy;

// The picture on a wheel to spin: made out of what's on it, the same on everybody's screen, so only the words are ever sent. Seen from the front, the first
// part begins at the top and they go round clockwise. Off the game's thread (Background).
/// <summary>The picture on a wheel to spin: a part for each slice, its name from the rim inwards. No game in here.</summary>
internal static class WheelFace {
    internal const int Size = 1024, Mips = 11;
    // (as shares of how far it is to the rim: the lighter band along it, where the names begin and may end, the boss in the middle)
    private const float Band = .925f, Outer = .885f, Inner = .235f;
    private const float Tallest = .150f, Apart = .40f;             // (a name's height at most; how far each of two lines is from the middle of its part, for how high it is)
    private static readonly Vector3 Empty = new(.93f, .90f, .84f);


    /// <summary>What's written on that colour: a dark or a pale one of the same kind.</summary>
    internal static Vector3 InkOn(Vector3 c) => Light(c) > .52f ? c * .20f : Vector3.Lerp(c, Vector3.One, .88f);

    /// <summary>A name as it's written: on a line, or on two.</summary>
    /// <param name="Two">Null: it's on one.</param>
    /// <param name="High">How high a line is, points of the picture.</param>
    private readonly record struct Written(WheelText? One, WheelText? Two, float High) {
        // (where the letters have their middle on that line: that's what's in the middle of its part)
        private float Middle { get; } = One == null ? .5f : Two == null ? One.Middle : (One.Middle + Two.Middle) / 2;
        internal float Ink(float along, float across) => Two == null ? Ink(One, along, across) : MathF.Max(Ink(One, along, across - Apart * High), Ink(Two, along, across + Apart * High));
        // (four looks at each point: it's written slanting)
        private float Ink(WheelText? line, float along, float across) {
            if(line == null) return 0;
            float k = line.High / High, x = along * k, y = line.High * Middle - across * k, s = k * .25f;
            return x < -2 || x > line.Wide + 2 || y < -2 || y > line.High + 2 ? 0 : (line.At(x - s, y - s) + line.At(x + s, y - s) + line.At(x - s, y + s) + line.At(x + s, y + s)) / 4;
        }
    }

    /// <summary>All of it, as the game wants it (Bc1), every smaller one of it after it.</summary>
    /// <param name="picked">The part it stopped at: the others step back. -1: none.</param>
    internal static byte[] Paint(SpinWheel wheel, int picked, CancellationToken stopping) {
        var cut = wheel.Parts; var words = new Written[wheel.Slices.Length];
        for(var i = 0; i < words.Length; i++) { stopping.ThrowIfCancellationRequested(); words[i] = Write(wheel.Slices[i].Name, cut); }
        var made = ArrayPool<byte>.Shared.Rent(Size * Size * 4);
        try { return Paint(made, wheel, words, cut, picked, stopping); } finally { ArrayPool<byte>.Shared.Return(made); }
    }
    private static byte[] Paint(byte[] made, SpinWheel wheel, Written[] words, int cut, int picked, CancellationToken stopping) {
        const float half = Size / 2f;
        for(var y = 0; y < Size; y++) {
            if(y % 64 == 0) stopping.ThrowIfCancellationRequested();
            for(var x = 0; x < Size; x++) {
                float dx = x + .5f - half, dy = y + .5f - half, r = MathF.Sqrt(dx * dx + dy * dy);
                // (on a line between two parts: four looks, or it'd be steps)
                var c = Vector3.Clamp(cut == 0 ? Blank(r / half) : ToLine(dx, dy, r, cut) > .8f ? At(wheel, words, cut, picked, dx, dy) : (At(wheel, words, cut, picked, dx - .375f, dy - .125f) + At(wheel, words, cut, picked, dx + .125f, dy - .375f) + At(wheel, words, cut, picked, dx - .125f, dy + .375f) + At(wheel, words, cut, picked, dx + .375f, dy + .125f)) / 4, Vector3.Zero, Vector3.One); var to = (y * Size + x) * 4;
                made[to] = (byte)(c.Z * 255 + .5f); made[to + 1] = (byte)(c.Y * 255 + .5f); made[to + 2] = (byte)(c.X * 255 + .5f); made[to + 3] = 255;
            }
        }
        // (each smaller one: made in the place of the one before)
        var bytes = 0; for(var side = Size; side > 0; side /= 2) bytes += Bc1.Bytes(side);
        var all = new byte[bytes]; var at = 0;
        for(var side = Size; side > 0; side /= 2) { stopping.ThrowIfCancellationRequested(); Bc1.Pack(made, side, all.AsSpan(at)); at += Bc1.Bytes(side); if(side > 1) Halve(made, side); }
        return all;
    }

    // (nothing on it yet: bare, with the line its rim's drawn up by)
    private static Vector3 Blank(float r) => Empty * (1 - .12f * Line((r - Band) * Size / 2, 1.5f));
    // (1 on a line, 0 off it: how far off that is and how wide it is, points)
    private static float Line(float off, float wide) => Math.Clamp(wide + .5f - MathF.Abs(off), 0, 1);

    // (how far round that is, clockwise from the top: 0 to 1)
    private static float Round(float dx, float dy) { var round = MathF.Atan2(dx, -dy) / MathF.Tau; return round < 0 ? round + 1 : round; }
    /// <summary>How far it is to the next line between two parts, points.</summary>
    private static float ToLine(float dx, float dy, float r, int cut) { var into = Round(dx, dy) * cut; return MathF.Abs(into - MathF.Round(into)) / cut * MathF.Tau * r; }

    private static Vector3 At(SpinWheel wheel, Written[] words, int cut, int picked, float dx, float dy) {
        const float half = Size / 2f;
        var r = MathF.Sqrt(dx * dx + dy * dy); var into = Round(dx, dy) * cut; var part = Math.Min((int)into, cut - 1); into -= part; var n = part % words.Length; var c = WheelColours.To(wheel.Slices[n].Colour); var far = r / half;
        var ink = InkOn(c); var paint = c;
        if(far > Band) paint = Vector3.Lerp(paint, Vector3.One, .26f * Math.Clamp((far - Band) * half, 0, 1));
        // its name: from the rim inwards, in the middle of its part
        if(far < Outer + .02f && far > Inner - .05f) {
            var (sin, cos) = MathF.SinCos((part + .5f) / cut * MathF.Tau);
            // (from the rim inwards; to the right of that way out, clockwise: that's up)
            paint = Vector3.Lerp(paint, ink, words[n].Ink(Outer * half - (dx * sin - dy * cos), dx * cos + dy * sin));
        }
        if(picked < 0) return paint;
        // it's stopped: that one in a white line, the others in the dark
        if(part == picked) return Vector3.Lerp(paint, Vector3.One, Line(MathF.Min(into, 1 - into) / cut * MathF.Tau * r, 5));
        return Vector3.Lerp(paint, new Vector3(Light(paint)), .45f) * .42f;
    }

    /// <summary>That name as big as it can be written so that it stays in its part all the way in: on two lines, if it's bigger so.</summary>
    private static Written Write(string name, int cut) {
        const int look = 48;   // (so high they're tried: twice that, and thirty long names were a hundred megabytes)
        if(WheelText.Of(name, look) is not { } whole) return default;
        var high = Highest(whole, null, cut); var at = 0;
        // (parted where a word ends, where words aren't parted by anything anywhere: the first of them that's as big as any)
        for(var i = 1; i < name.Length; i++) {
            if(name[i] != ' ' && !(name[i] >= 0x2e80 && !char.IsSurrogate(name[i]) && !char.IsSurrogate(name[i - 1]))) continue;
            if(Math.Abs(2 * i - name.Length) > name.Length * .7f || WheelText.Of(name[..i].Trim(), look) is not { } one || WheelText.Of(name[i..].Trim(), look) is not { } two) continue;
            if(Highest(one, two, cut) is var both && both > high * (at == 0 ? 1.08f : 1)) (high, at) = (both, i);
        }
        // (written anew at one and a half times the size it has: that's as sharp as it gets)
        var points = Math.Clamp((int)MathF.Ceiling(high * 1.5f), 12, 220);
        return at == 0 ? new(WheelText.Of(name, points), null, high) : new(WheelText.Of(name[..at].Trim(), points), WheelText.Of(name[at..].Trim(), points), high);
    }
    private static float Highest(WheelText one, WheelText? two, int cut) {
        const float half = Size / 2f;
        float low = 4, high = Tallest * half; var wide = cut > 2 ? MathF.Tan(MathF.PI / cut) : 99; var middle = two == null ? one.Middle : (one.Middle + two.Middle) / 2;
        for(var i = 0; i < 20; i++) { var h = (low + high) / 2; if(Fits(one, h) && (two == null || Fits(two, h))) low = h; else high = h; }
        return low;
        // (as far as its letters go from their middle, and a little room; the same for all words that haven't much over or under them)
        bool Fits(WheelText line, float h) { var end = Outer * half - h * line.Wide / line.High; return end >= Inner * half && end * wide >= h * (MathF.Max(MathF.Max(middle - line.Top, line.End - middle) + .04f, .40f) + (two == null ? 0 : Apart)); }
    }

    // (four points of it made one)
    private static void Halve(byte[] all, int side) {
        var less = side / 2;
        for(var y = 0; y < less; y++) for(var x = 0; x < less; x++) for(var ch = 0; ch < 4; ch++) {
            int a = (2 * y * side + 2 * x) * 4 + ch, b = a + side * 4;
            all[(y * less + x) * 4 + ch] = (byte)((all[a] + all[a + 4] + all[b] + all[b + 4] + 2) / 4);
        }
    }
}
