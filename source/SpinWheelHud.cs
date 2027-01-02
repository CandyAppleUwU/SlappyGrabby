using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SlappyProps;

namespace GrabbySlappy;

/// <summary>What a wheel picked, over the wheel, in letters nobody has to make out on it: in big ones as it stops, in small ones till it's spun again.</summary>
internal sealed class SpinWheelHud(GameParts parts, GameHub games) : Game(parts, games) {
    private const float Stays = 7, Read = 9, Bright = .74f;   // (seconds in big letters; how near the small ones are read, metres; how light its colour is there at least)
    private const string Says = "The wheel has spoken";
    private const ImGuiWindowFlags Flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoInputs;
    /// <summary>The wheel whose menu is up, 0: none; how often it's been asked for.</summary>
    internal long AsksFor { get; private set; } internal int Asked { get; private set; }
    internal void Asks(RpItem item) => (AsksFor, Asked) = (item.P.Id, Asked + 1);
    internal void AsksNoMore() => AsksFor = 0;

    /// <summary>(The UI, every frame)</summary>
    internal void Draw() {
        if(!config.Enabled || !Games.Spins.Any || GameGui.GameUiHidden || phone.IsOut || Client.IsGPosing) return;
        var view = GameRoom.Now; var k = UiScale * BubbleUsual;
        ImGui.SetNextWindowPos(view.From); ImGui.SetNextWindowSize(view.Whole); ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero); ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        try {
            if(!ImGui.Begin("##slappyspin", Flags)) return;
            var draw = ImGui.GetWindowDrawList();
            foreach(var item in props.All) if(item.Shown && SpinWheels.Is(item.P) && Games.Spins.Of(item) is { Turns: false, Wheel.Picked: { } picked } live && its.Models.Seen(item)) Over(draw, view, live, item, picked, k);
        } finally { ImGui.End(); ImGui.PopStyleVar(2); }
    }

    private static void Over(ImDrawListPtr draw, GameRoom view, TurningWheel live, RpItem item, in WheelSlice picked, float k) {
        // (stood right before it, its top's off the screen: the big ones stay on it then)
        if(!GameGui.WorldToScreen(item.P.World(SpinWheels.Hangs) + Vector3.UnitY * .16f, out var at, out _) || at.X < view.From.X || at.X > view.From.X + view.Whole.X) return;
        at = live.Label.Of(at, 2 + k, renderFrame);
        var since = (float)(RpClock - live.PickedAt); var size = item.P.Size;
        var big = since is >= 0 and < Stays ? Math.Clamp(MathF.Min(since * 5, (Stays - since) * 2.5f), 0, 1) * Math.Clamp(SpinWheels.Sees * size - live.Off, 0, 1) : 0;
        GamePanels.Result(draw, at - new Vector2(0, 42 * k), view.Size.X, k, big, picked.Name, Says, FontAwesomeIcon.Trophy, Shown(picked));
        GamePanels.Nameplate(draw, at - new Vector2(0, 14 * k), picked.Name, 18 * k, k, Math.Clamp(Read * size - live.Off, 0, 1) * (1 - big), Shown(picked));
    }
    /// <summary>Its colour, light enough to be read on a dark panel.</summary>
    private static Vector4 Shown(in WheelSlice slice) {
        var c = WheelColours.To(slice.Colour); var light = PlainMath.Light(c);
        return new(light >= Bright ? c : Vector3.Lerp(c, Vector3.One, (Bright - light) / (1 - light)), 1);
    }
}
