using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace GrabbySlappy;

/// <summary>The dial of a choke: the ring is the breath that's left, the heart fills with how hard it's squeezed.</summary>
internal sealed class ChokeDial(Chokes chokes, Settings config) : HandDial(chokes, config, "##slappychoke") {
    private static readonly Vector4 Pink = new(1, .45f, .70f, 1), Hot = new(1, .23f, .31f, 1);

    private float beat;

    protected override float Fill(float ring) => 1 - ring;
    protected override string Hint => "Grab key + scroll to squeeze";

    protected override void Dial(ImDrawListPtr draw, Vector2 middle, float k, float left, float squeeze, float there, bool waits, float dt) {
        // (faster and harder as the breath goes: two knocks, then rest)
        beat = (beat + dt * (.9f + 1.5f * (1 - left))) % 1;
        var knock = (Knock(beat, .12f) + .6f * Knock(beat, .32f)) * (.04f + .10f * (1 - left));
        var low = Math.Clamp((.45f - left) / .35f, 0, 1);
        var tint = waits ? Grey : Vector4.Lerp(Pink, Hot, low);
        Ring(draw, middle, k, left, tint, there);
        var size = new Vector2(1 - .14f * squeeze, 1) * (12.5f * (1 + knock) * k);
        Heart(draw, middle, size, C(tint, .20f * there));
        if(squeeze <= .01f) return;
        // (its tip is narrow: a third of the squeeze is to look like a third of the heart)
        var top = middle.Y + size.Y * (.93f - 1.95f * MathF.Pow(MathF.Min(squeeze, 1), .72f));
        draw.PushClipRect(new Vector2(middle.X - 2 * size.X, top), middle + 2 * size, true);
        Heart(draw, middle, size, C(tint, there));
        draw.PopClipRect();
    }

    private static float Knock(float t, float when) => MathF.Exp(-MathF.Pow((t - when) / .06f, 2));

    private static void Heart(ImDrawListPtr draw, Vector2 middle, Vector2 size, uint colour) {
        // (in two halves, each round enough to be filled at once - not smoothed, or a line's seen where they meet)
        var flags = draw.Flags;
        draw.Flags &= ~ImDrawListFlags.AntiAliasedFill;
        for(var side = -1; side <= 1; side += 2) {
            for(var i = 0; i <= 24; i++) {
                var t = side * MathF.PI * i / 24;
                var sin = MathF.Sin(t);
                draw.PathLineTo(middle + size * new Vector2(16 * sin * sin * sin, .92f * (-(13 * MathF.Cos(t) - 5 * MathF.Cos(2 * t) - 2 * MathF.Cos(3 * t) - MathF.Cos(4 * t)) - 2.5f)) / 14.5f);
            }
            draw.PathFillConvex(colour);
        }
        draw.Flags = flags;
    }
}
