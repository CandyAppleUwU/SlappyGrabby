using System;
using System.Collections.Generic;
using System.Text.Json;
using Dalamud.Bindings.ImGui;

namespace GrabbySlappy;

// A knot on the shaft (its owner's setting - sent to pairs): this far from the base. Reaching the opening it's held there
// - the shaft before it squeezing up, only creeping on - until it's pushed past by as much as set, then it pops in, all at
// once. Pulled back out past it: out again.
public sealed partial class Plugin {
    private sealed class KnotHold { public bool In; public float Hold; }
    private readonly Dictionary<(nint From, nint On), KnotHold> knots = new();
    private const float KnotPopSeconds = 0.12f;   // (the pop: this quick)
    private const float KnotCreep = 0.25f;        // (held: it still goes on this much of what it's pushed)

    private (bool On, float At, float Give) KnotSettingsOf(nint shaft) {
        if(MineFor(shaft)) return (config.KnotOn, config.KnotAtCm, config.KnotGiveCm);
        return StyleFor(shaft)?.Knot ?? (false, 0f, 0f);
    }

    private string KnotState() => !config.DpsOn || SelfLalafell || !config.KnotOn ? string.Empty :
        FormattableString.Invariant($",\"kn\":[{Math.Clamp(config.KnotAtCm, 0f, 40f):0.#},{Math.Clamp(config.KnotGiveCm, 0.5f, 10f):0.#}]");

    private static void ReceiveKnot(RemotePlayer remote, JsonElement d) {
        remote.Knot = null;
        if(!d.TryGetProperty("kn", out var k) || k.ValueKind != JsonValueKind.Array || k.GetArrayLength() != 2) return;
        if(k[0].ValueKind != JsonValueKind.Number || !k[0].TryGetSingle(out var at) || !float.IsFinite(at) ||
           k[1].ValueKind != JsonValueKind.Number || !k[1].TryGetSingle(out var give) || !float.IsFinite(give)) return;
        remote.Knot = (true, Math.Clamp(at, 0f, 40f), Math.Clamp(give, 0.5f, 10f));
    }

    /// <summary>A shaft's knot this frame (its body's own space): where along it, how much it's held at the opening (0 to
    /// 1), and how far on it's crept while held. None: 0s.</summary>
    private (float At, float Hold, float Creep) DpsKnot(nint from, nint on, float far, float size, float weight) {
        var (enabled, atCm, giveCm) = KnotSettingsOf(from);
        if(!enabled || atCm <= 0.05f || weight < 0.3f) { knots.Remove((from, on)); return (0f, 0f, 0f); }
        if(!knots.TryGetValue((from, on), out var s)) {
            if(knots.Count > 32) knots.Clear();
            // (already past it when it starts: in)
            knots[(from, on)] = s = new KnotHold { In = far < atCm / 100f / size };
        }
        var at = atCm / 100f / size;
        var give = Math.Clamp(giveCm, 0.5f, 10f) / 100f / size;
        if(!s.In && far < at - give) s.In = true;                 // (pushed past the hold: in it goes)
        else if(s.In && far > at + 0.01f / size) s.In = false;      // (pulled back out past it)
        var dt = Math.Clamp(lastDt, 0.001f, 0.1f);
        s.Hold = !s.In && far < at ? 1f : MathF.Max(0f, s.Hold - dt / KnotPopSeconds);
        return (at, s.Hold, Math.Clamp(at - far, 0f, give) * KnotCreep);
    }

    /// <summary>The DPS window's Knot section.</summary>
    internal bool DrawKnot() {
        var changed = false;
        var scale = UiScale;
        changed |= ImGui.Checkbox("结##knot", ref config.KnotOn);
        if(ImGui.IsItemHovered()) ImGui.SetTooltip("在你的柱体上时：会在入口停留片刻 —— 然后弹进去。\n配对对象能看到你身上的效果。");
        ImGui.SameLine();
        ImGui.TextColored(new System.Numerics.Vector4(1f, 0.25f, 0.25f, 1f), "（实验性）");
        if(!config.KnotOn) ImGui.BeginDisabled();
        ImGui.SetNextItemWidth(160 * scale);
        changed |= ImGui.SliderFloat("从根部起算##knotat", ref config.KnotAtCm, 0f, 40f, "%.1f cm");
        if(ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip("结在柱体上的位置。");
        changed |= ResetIcon("KnotAtCm");
        ImGui.SetNextItemWidth(160 * scale);
        changed |= ImGui.SliderFloat("弹入时机##knotgive", ref config.KnotGiveCm, 0.5f, 10f, "%.1f cm");
        if(ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip("在弹进去之前，在入口处再推进多少 —— 更多：挤压更久。");
        changed |= ResetIcon("KnotGiveCm");
        if(!config.KnotOn) ImGui.EndDisabled();
        return changed;
    }
}
