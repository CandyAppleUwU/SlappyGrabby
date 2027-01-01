using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace GrabbySlappy;

/// <summary>What the dial of a hold shows.</summary>
/// <param name="Lift">0-1; null when they can't be lifted.</param>
/// <param name="Sleeps">With no breath left they pass out.</param>
/// <param name="Free">0-1: how far they've got themselves free.</param>
/// <param name="Lower">The throat's out of reach: they'd have to come down.</param>
internal readonly record struct Gauge(float Air, float Squeeze, float? Lift, float Free = 0, bool Sleeps = false, bool Waiting = false, bool Lower = false, bool Wrong = false);

/// <summary>A hold at a glance, without a word: the ring is breath, the heart fills with the squeeze, the track beside it is how far up they are.</summary>
internal sealed class HoldDial
{
    private const float Ring = 27, Wide = 5;
    private static Vector4 Rgb(uint c) => new((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f, 1);
    private static uint U(Vector4 colour, float alpha = 1) => ImGui.ColorConvertFloat4ToU32(colour with { W = colour.W * alpha });
    private static readonly Vector4 Ink = Rgb(0xF3F3F6), Pink = Rgb(0xF472B6), Sky = Rgb(0x7DD3FC), Gold = Rgb(0xFBBF24);
    private static readonly Vector4 Hot = Rgb(0xFF3B4E), Light = Rgb(0xFFB3D0), Night = Rgb(0x120F16);
    private float air = 1, squeeze, lift, free, track, seen, beat;
    private double before;

    /// <summary>A small round cross, lit when the pointer's on it.</summary>
    internal static void Cross(ImDrawListPtr draw, Vector2 at, float s, bool over)
    {
        const float Round = 13;
        draw.AddCircleFilled(at, Round * s, U(Night, 0.85f), 32);
        draw.AddCircle(at, Round * s, U(over ? Hot : Ink, over ? 1 : 0.5f), 32, 1.5f * s);
        var arm = new Vector2(4.5f * s);
        draw.AddLine(at - arm, at + arm, U(Ink), 2.2f * s);
        draw.AddLine(at + (arm with { Y = -arm.Y }), at + (arm with { X = -arm.X }), U(Ink), 2.2f * s);
    }

    /// <summary>A new hold: nothing glides over from the one before.</summary>
    internal void Reset() => (air, squeeze, lift, free, track, seen, beat, before) = (1, 0, 0, 0, 0, 0, 0, 0);

    internal void Draw(ImDrawListPtr draw, Vector2 at, float s, in Gauge now, double time)
    {
        var step = before == 0 ? 0 : (float)Math.Clamp(time - before, 0, 0.1);
        before = time;
        var ease = 1 - MathF.Exp(-step * 12);
        air += (now.Air - air) * ease;
        squeeze += (now.Squeeze - squeeze) * ease;
        lift += ((now.Lift ?? 0) - lift) * ease;
        free += (now.Free - free) * ease;
        track += ((now.Lift is null ? 0 : 1) - track) * ease;
        seen += (1 - seen) * ease;
        // Faster as the breath goes, and harder.
        beat = (beat + (step * (0.9f + (1.6f * (1 - air))))) % 1;
        var thump = Thump(beat) * (0.05f + (0.13f * (1 - air)));
        var low = Math.Clamp((0.45f - air) / 0.35f, 0, 1);
        var tint = Vector4.Lerp(Pink, Hot, low);
        var shown = seen;
        uint C(Vector4 color, float alpha = 1) => U(color, alpha * shown);

        // A soft dark ground, so it reads on snow as well.
        for (var i = 5; i >= 0; i--)
        {
            draw.AddCircleFilled(at, (Ring + 4 + (i * 2.4f)) * s, C(Night, i == 0 ? 0.5f : 0.05f), 64);
        }

        if (low > 0)
        {
            for (var i = 1; i <= 4; i++)
            {
                draw.AddCircle(at, (Ring + 2 + (i * 2.2f)) * s, C(Hot, low * 0.2f * (0.35f + (4 * thump)) / i), 64, 3 * s);
            }
        }

        draw.AddCircle(at, Ring * s, C(Ink, 0.14f), 64, Wide * s);
        if (now.Waiting)
        {
            // Reaching for them: a short light going round.
            Arc(draw, at, Ring * s, (float)(time * 0.9 % 1), 0.22f, Wide * s, C(Pink, 0), C(Light));
        }
        else if (air > 0.005f)
        {
            Arc(draw, at, Ring * s, 0, air, Wide * s, C(tint), C(Vector4.Lerp(Light, tint, low * 0.6f)));
        }

        if (free > 0.02f)
        {
            Arc(draw, at, (Ring + 6.5f) * s, 0, Math.Min(1, free), 2.2f * s, C(Gold, 0.5f), C(Gold));
        }

        if (now.Sleeps && !now.Waiting)
        {
            Moon(draw, at - new Vector2(0, Ring * s), 5.6f * s, C(Night), C(Gold));
        }

        if (now.Wrong)
        {
            draw.AddLine(at - new Vector2(0, 9 * s), at + new Vector2(0, 2 * s), C(Gold), 4 * s);
            draw.AddCircleFilled(at + new Vector2(0, 8.5f * s), 2.4f * s, C(Gold), 16);
        }
        else if (now.Lower)
        {
            Chevrons(draw, at + new Vector2(0, 1 * s), 8 * s, 1, time, C, Gold, 1);
        }
        else
        {
            // Pressed together by the squeeze a little, and it beats against that.
            var size = 12.5f * s * (1 + thump);
            var shape = new Vector2(size * (1 - (0.14f * squeeze)), size);
            Heart(draw, at, shape, C(tint, 0.16f));
            if (squeeze > 0.01f)
            {
                // The tip is narrow: a third of the squeeze is to look like a third of the heart.
                var top = at.Y + (shape.Y * (0.93f - (1.95f * MathF.Pow(squeeze, 0.72f))));
                draw.PushClipRect(new Vector2(at.X - (2 * size), top), at + new Vector2(2 * size), true);
                Heart(draw, at, shape, C(tint));
                draw.PopClipRect();
            }

            Outline(draw, at, shape, C(Vector4.Lerp(Light, tint, squeeze)), 1.7f * s);
        }

        if (track > 0.02f)
        {
            Track(draw, at + new Vector2((Ring + 17) * s, 0), s, time, C);
        }
    }

    /// <summary>They have to be asked first: a small bubble with a question in it, on the ring round their throat.</summary>
    internal static void Ask(ImDrawListPtr draw, Vector2 at, float radius, float s, double time)
    {
        var swell = 0.5f + (0.5f * MathF.Sin((float)time * 3.4f));
        draw.AddCircle(at, radius + (3 * swell * s), U(Pink, 0.25f), 64, 5 * s);
        draw.AddCircle(at, radius, U(Pink), 64, 2.5f * s);
        var bubble = at + (new Vector2(0.72f, -0.72f) * radius) + (new Vector2(9, -9) * s);
        draw.AddTriangleFilled(bubble + (new Vector2(-10, 1) * s), bubble + (new Vector2(-1, 10) * s), bubble + (new Vector2(-14, 14) * s), U(Pink));
        draw.AddCircleFilled(bubble, 12 * s, U(Pink), 32);
        // Its hook, its foot and its point, drawn: no letter of any font.
        draw.PathArcTo(bubble - new Vector2(0, 3 * s), 3.7f * s, -MathF.PI * 0.95f, MathF.PI * 0.4f, 16);
        draw.PathLineTo(bubble + new Vector2(0, 3 * s));
        draw.PathStroke(U(Ink), ImDrawFlags.None, 2.2f * s);
        draw.AddCircleFilled(bubble + new Vector2(0, 6.8f * s), 1.5f * s, U(Ink), 12);
    }

    private void Track(ImDrawListPtr draw, Vector2 at, float s, double time, Func<Vector4, float, uint> color)
    {
        var (half, wide) = (21 * s, 3 * s);
        var (top, foot) = (at - new Vector2(0, half), at + new Vector2(0, half));
        draw.AddRectFilled(top - new Vector2(wide + (2 * s)), foot + new Vector2(wide + (2 * s)), color(Night, 0.5f * track), wide + (2 * s));
        draw.AddRectFilled(top - new Vector2(wide), foot + new Vector2(wide), color(Ink, 0.16f * track), wide);
        if (lift < 0.02f)
        {
            // It can be done, and this is the way.
            Chevrons(draw, at, 5 * s, -1, time, color, Sky, track);
            return;
        }

        // Tickled, it is a place and no height: nothing is filled below it.
        var level = foot - new Vector2(0, 2 * half * lift);
        draw.AddRectFilled(level - new Vector2(wide), foot + new Vector2(wide), color(Sky, track), wide);
        draw.AddCircleFilled(level, 5.4f * s, color(Night, track), 24);
        draw.AddCircleFilled(level, 4 * s, color(Ink, track), 24);
    }

    /// <summary>Two arrowheads, one after the other: up or down.</summary>
    private static void Chevrons(ImDrawListPtr draw, Vector2 at, float r, int way, double time, Func<Vector4, float, uint> color, Vector4 tint, float alpha)
    {
        for (var i = 0; i < 2; i++)
        {
            var glow = 0.35f + (0.65f * MathF.Pow(0.5f + (0.5f * MathF.Cos((float)((time * 5) - (i * 1.3)))), 2));
            var middle = at + new Vector2(0, way * r * ((i * 1.1f) - 0.55f));
            draw.PathLineTo(middle + new Vector2(-r, -way * r * 0.45f));
            draw.PathLineTo(middle + new Vector2(0, way * r * 0.45f));
            draw.PathLineTo(middle + new Vector2(r, -way * r * 0.45f));
            draw.PathStroke(color(tint, alpha * glow), ImDrawFlags.None, r * 0.36f);
        }
    }

    /// <summary>Clockwise from the top, from one colour into another, with round ends. Both are parts of the whole way round.</summary>
    internal static void Arc(ImDrawListPtr draw, Vector2 at, float r, float from, float part, float thick, uint first, uint last)
    {
        var pieces = Math.Max(2, (int)(part * 72));
        Vector2 On(float turn) => at + (new Vector2(MathF.Sin(turn * MathF.Tau), -MathF.Cos(turn * MathF.Tau)) * r);
        var (a, b) = (ImGui.ColorConvertU32ToFloat4(first), ImGui.ColorConvertU32ToFloat4(last));
        for (var i = 0; i < pieces; i++)
        {
            // Each reaches a hair under the next, so no gap is seen between them.
            var end = from + (part * Math.Min(pieces, i + 1.12f) / pieces);
            draw.AddLine(On(from + (part * i / pieces)), On(end), ImGui.ColorConvertFloat4ToU32(Vector4.Lerp(a, b, (i + 0.5f) / pieces)), thick);
        }

        draw.AddCircleFilled(On(from), thick / 2, first, 16);
        draw.AddCircleFilled(On(from + part), thick * 0.62f, last, 20);
    }

    internal static void Moon(ImDrawListPtr draw, Vector2 at, float r, uint ground, uint light)
    {
        draw.AddCircleFilled(at, r * 1.45f, ground, 24);
        // A crescent: the outer edge there, the inner one back.
        const int Steps = 14;
        for (var i = 0; i < Steps; i++)
        {
            Vector2 Outer(float t) => at + (new Vector2(MathF.Cos(Angle(t)), MathF.Sin(Angle(t))) * r);
            Vector2 Inner(float t) => Vector2.Lerp(Outer(t), at + new Vector2(r * 0.42f, -r * 0.3f), 0.62f * MathF.Sin(t * MathF.PI));
            var (p, q) = (i / (float)Steps, (i + 1.05f) / Steps);
            draw.AddQuadFilled(Outer(p), Outer(Math.Min(1, q)), Inner(Math.Min(1, q)), Inner(p), light);
        }

        static float Angle(float t) => (0.12f + (1.36f * t)) * MathF.PI;
    }

    private static Vector2 Edge(float t)
    {
        var (sin, cos) = MathF.SinCos(t);
        return new Vector2(16 * sin * sin * sin, -((13 * cos) - (5 * MathF.Cos(2 * t)) - (2 * MathF.Cos(3 * t)) - MathF.Cos(4 * t)) - 2.5f) / 14.5f * new Vector2(1, 0.92f);
    }

    internal static void Heart(ImDrawListPtr draw, Vector2 at, Vector2 size, uint color)
    {
        // In two halves, each round enough to be filled at once; not smoothed, or a line is seen where they meet.
        var flags = draw.Flags;
        draw.Flags &= ~ImDrawListFlags.AntiAliasedFill;
        for (var side = -1; side <= 1; side += 2)
        {
            for (var i = 0; i <= 24; i++)
            {
                draw.PathLineTo(at + (Edge(side * MathF.PI * i / 24) * size));
            }

            draw.PathFillConvex(color);
        }

        draw.Flags = flags;
    }

    internal static void Outline(ImDrawListPtr draw, Vector2 at, Vector2 size, uint color, float thick)
    {
        // Half by half, and round where they meet: one line all the way would grow spikes there.
        for (var side = -1; side <= 1; side += 2)
        {
            for (var i = 2; i <= 22; i++)
            {
                draw.PathLineTo(at + (Edge(side * MathF.PI * i / 24) * size));
            }

            draw.PathLineTo(at + (Edge(MathF.PI) * size));
            draw.PathStroke(color, ImDrawFlags.None, thick);
        }

        draw.AddCircleFilled(at + (Edge(MathF.PI) * size), thick / 2, color, 12);
        draw.AddCircleFilled(at + (Edge(MathF.PI / 12) * size with { X = 0 }), thick * 0.62f, color, 12);
    }

    /// <summary>Two knocks, then rest.</summary>
    internal static float Thump(float t) => MathF.Exp(-MathF.Pow((t - 0.12f) / 0.055f, 2)) + (0.6f * MathF.Exp(-MathF.Pow((t - 0.32f) / 0.065f, 2)));
}
