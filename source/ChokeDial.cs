using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace GrabbySlappy;

/// <param name="reach">The other side: drawn first.</param>
/// <summary>Your own side of it while you're held by the throat: your breath, how far you've got free, and the ways out.</summary>
internal sealed class ChokeDial(Chokes chokes, Settings config, ThroatReach reach) {
    private const float Bigger = 1.35f;
    private readonly HoldDial dial = new();
    private bool shown;

    /// <summary>(The UI, every frame.)</summary>
    internal void Draw() {
        reach.Draw();
        if(!config.Enabled || !chokes.OnYou && (chokes.Left > .97f || PassedOut.Me)) { shown = false; return; }
        if(!shown) dial.Reset();
        shown = true;
        var view = ImGui.GetMainViewport();
        var k = UiScale * Bigger;
        var middle = view.Pos + view.Size * new Vector2(.5f, .72f);
        dial.Draw(ImGui.GetForegroundDrawList(), middle, k, new Gauge(chokes.Left, chokes.Hard, null, chokes.Free, config.RpPassOut), ImGui.GetTime());
        if(!chokes.OnYou) return;
        // (the way out is always in reach, and said: STOP ALL and the let go key do it too)
        BubbleWords("Tap Space to struggle free, or click X to stop", middle + new Vector2(0, 48 * k), 13 * UiScale, 1, 1);
        if(HoldCross.Draw("##slappy choke stop", middle + new Vector2(44, -34) * k, k)) chokes.GetFree();
    }
}
