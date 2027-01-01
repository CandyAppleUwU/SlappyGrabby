using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace GrabbySlappy;

/// <summary>A small round cross that ends a hold.</summary>
internal static class HoldCross {
    /// <summary>True: clicked.</summary>
    internal static bool Draw(string id, Vector2 at, float k) {
        var half = new Vector2(16 * k);
        ImGui.SetNextWindowPos(at - half);
        ImGui.SetNextWindowSize(half * 2);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        var clicked = false;
        if(ImGui.Begin(id, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoFocusOnAppearing)) {
            clicked = ImGui.InvisibleButton("##cross", half * 2);
            HoldDial.Cross(ImGui.GetWindowDrawList(), at, k, ImGui.IsItemHovered());
        }
        ImGui.End();
        ImGui.PopStyleVar(2);
        return clicked;
    }
}
