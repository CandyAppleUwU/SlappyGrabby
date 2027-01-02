using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using SlappyProps;

namespace GrabbySlappy;

/// <summary>What the props ask of a wheel to spin.</summary>
internal sealed class SpinWheelProps(GameParts its, GameHub Games) : TableGame {
    private SpinWheels Spins => Games.Spins;
    private static readonly string[] Dyed = ["Stand", "Rim", "Metal", "Pointer and back"];
    private static readonly (string Name, string Dyes)[] Sets = [("Classic", "4a26161b1a1cc9a562b3242c"), ("Midnight", "1b1f2e24346bb9c2d0f2c14e"), ("Rose", "f3e2dcd98aa2e2b9a6b71c3a"), ("Pine and brass", "6b4a2f1d4a38c9a562f0ead8"), ("White", "f1efeae8e4dcb9bec6d8433a")];

    internal override bool Has(string kind) => kind == "wheel";
    internal override float PeopleBefore(RpItem item, Vector3 camera) => Vector3.Distance(camera, SpinWheels.Middle(item)) - .3f;   // (nobody's ever in it)
    internal override void PutUp(RpItem item) { item.P.Size = TableSizing.Of(its.Config, item.P.Type); Spins.Hud.Asks(item); }
    internal override string PutUpSays(string type) => "Click it to spin it. Right-click for its slices. Shift + drag moves it.";
    internal override void MenuOfYours(RpItem item, nint me) => TableSizing.Menu(its, item);
    internal override (string[] Poses, string[] Tips, string[] Dyes, (string Name, string Dyes)[] Sets)? Words(string type) => ([], [], Dyed, Sets);
    /// <summary>(A notch of the mouse wheel) square to the wall it's by, once it's nearly that. A notch is fifteen degrees: there's always one that comes near enough.</summary>
    internal override bool Stands(PropScene scene, RpItem item, Vector3 spot, float yaw, bool sliding) {
        var io = ImGui.GetIO(); if(!sliding || io.KeyCtrl || MathF.Abs(io.MouseWheel) < .5f) return false;
        scene.Put(item.P.Id, spot, yaw + ToWall(spot + Vector3.UnitY * (1.1f * item.P.Size), yaw, ByWall * item.P.Size));
        return true;
    }
    private const float ByWall = 2.2f, Nearly = 7.6f * MathF.PI / 180;   // (metres; how much it's off at most)
    /// <summary>How far it's still to be turned for that. 0: there's no wall about, or it isn't nearly square to one.</summary>
    private static float ToWall(Vector3 from, float yaw, float far) {
        var least = 0f; var found = false;
        for(var i = 0; i < 8; i++) {
            var (x, z) = MathF.SinCos(i * MathF.Tau / 8);
            if(RagAround.RpHits(from, new(x, 0, z), far) is not { } wall || MathF.Abs(wall.Normal.Y) > .2f) continue;
            var off = MathF.IEEERemainder(MathF.Atan2(wall.Normal.X, wall.Normal.Z) - yaw, MathF.PI / 2);
            if(MathF.Abs(off) < Nearly && (!found || MathF.Abs(off) < MathF.Abs(least))) (least, found) = (off, true);
        }
        return least;
    }
    internal override bool Stirs(RpItem item) => Spins.Stirs(item);
    internal override bool Played(RpItem item) => Spins.Of(item) is { Turns: true };
    internal override Part[] Parts(RpItem item) => Spins.Parts(item);
    internal override (string Name, Action Does)? First(RpItem item, int free) =>
        Spins.Of(item) is not { Turns: false } live ? null
        : live.Wheel.CanSpin ? item.From.Length == 0 || live.Wheel.Open ? ("Spin it", () => Spins.Spin(item)) : null
        : item.From.Length == 0 ? ("Put something on it", () => Spins.Hud.Asks(item)) : null;
    internal override void Menu(RpItem item, nint me) {
        if(Spins.Of(item) is not { } live) return;
        ImGui.BeginDisabled(Spins.CantSpin(live, item) != null);
        if(ImGui.Selectable("Spin it")) Spins.Spin(item);
        ImGui.EndDisabled();
        if(item.From.Length == 0 && ImGui.Selectable("Slices")) Spins.Hud.Asks(item);
    }
}
