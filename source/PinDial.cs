using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace GrabbySlappy;

/// <summary>The dial of a pin: the ring is how high the hands are held, and so are the two beside the head in it.</summary>
internal sealed class PinDial(Pins pins, Settings config) : HandDial(pins, config, "##slappypin") {
    private static readonly Vector4 Lilac = new(.80f, .66f, 1, 1), Violet = new(.62f, .42f, 1, 1);

    // (beside a choke's: both can be there)
    protected override float Aside => 2.6f;
    protected override float Fill(float ring) => ring;
    protected override string Hint => "Grab key + scroll to pin";

    protected override void Dial(ImDrawListPtr draw, Vector2 middle, float k, float high, float hard, float there, bool waits, float dt) {
        var tint = waits ? Grey : Vector4.Lerp(Lilac, Violet, high);
        Ring(draw, middle, k, high, tint, there);
        var icon = tint with { W = there * (waits || hard <= 0 && high <= .01f ? .55f : 1) };
        draw.AddCircleFilled(middle + new Vector2(0, 3 * k), 5 * k, ImGui.GetColorU32(icon), 24);
        // (from beside the shoulders to over the head)
        for(var side = -1; side <= 1; side += 2)
            Look.IconText(draw, middle + new Vector2(side * (12.5f - 5 * high * high), 9 - 20 * high) * k, FontAwesomeIcon.HandPaper, icon, .62f * k / UiScale);
    }
}
