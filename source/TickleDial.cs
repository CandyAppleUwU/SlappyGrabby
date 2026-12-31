using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace GrabbySlappy;

/// <summary>The dial of a tickle: the ring is how far gone they are, the face in it laughs along.</summary>
internal sealed class TickleDial(Tickles tickles, Settings config) : HandDial(tickles, config, "##slappytickle") {
    private static readonly Vector4 Honey = new(1, .80f, .42f, 1), Peach = new(1, .52f, .48f, 1);

    private double time;

    // (beside a choke's: both can be there)
    protected override float Aside => -2.6f;
    protected override float Fill(float ring) => ring;
    protected override string Hint => "Grab key + scroll to tickle";

    protected override void Dial(ImDrawListPtr draw, Vector2 middle, float k, float gone, float hard, float there, bool waits, float dt) {
        time += dt;
        var tint = waits ? Grey : Vector4.Lerp(Honey, Peach, gone);
        Ring(draw, middle, k, gone, tint, there);
        // (it shakes with laughing, more the further gone)
        var ha = MathF.Sin((float)(time * 4.6 % 1) * MathF.Tau) * gone;
        var icon = gone > .66f ? FontAwesomeIcon.GrinTears : gone > .25f ? FontAwesomeIcon.LaughSquint : FontAwesomeIcon.Feather;
        Look.IconText(draw, middle + new Vector2(0, 1.6f * ha * k), icon, tint with { W = there * (waits || hard <= 0 && gone <= .03f ? .55f : 1) }, 1.45f * k / UiScale * (1 + .05f * ha + .12f * hard));
    }
}
