using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SlappyProps;

namespace GrabbySlappy;

/// <summary>The menu of your wheel, beside it: a row for each slice, its colour, its name, off with it.</summary>
internal sealed class SpinWheelWindow(GameParts parts, SpinWheels wheels) : FitWindow(parts, "Spin the wheel###GrabbySlappySpin") {
    private const int RowsShown = 12;                      // (more than that: scrolled)
    private const ImGuiColorEditFlags Swatch = ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoLabel | ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.NoTooltip;
    private static readonly string[] Repeats = ["Single", "Double", "Triple"];
    private int types = -1;                                // (the row that's to be typed in next. -1: none)
    private int asked, beside; private bool settles; private Vector2 size;   // (which time it's been asked for; so many frames beside its wheel; still on its way there; how big it was)

    /// <summary>Your wheel, if it's still there.</summary>
    internal RpItem? Item => wheels.Hud.AsksFor != 0 && its.Props.Find(wheels.Hud.AsksFor, out var item) && !item.Going && item.From.Length == 0 && SpinWheels.Is(item.P) ? item : null;

    /// <summary>Beside the wheel it's for, each time it's asked for: as soon as that's there to be seen, till then in the middle. Once it's there, or somebody's at it, it stays where it is.</summary>
    public override void PreDraw() {
        base.PreDraw();
        // (folded up to its title, and asked for again: all of it)
        CollapsedCondition = asked != wheels.Hud.Asked ? ImGuiCond.Always : ImGuiCond.Appearing;
        if(asked != wheels.Hud.Asked) (asked, beside, settles) = (wheels.Hud.Asked, 0, true);
        if(!settles || Item is not { } item) return;
        var view = ImGui.GetMainViewport(); Vector2 gap = new(18 * UiScale), from = view.Pos + gap / 2, to = Vector2.Max(from, view.Pos + view.Size - gap / 2 - size); var at = view.Pos + (view.Size - size) / 2;
        if(item.Shown && Edges(item, view.Pos, view.Pos + view.Size, out var left, out var right, out var high)) {
            at = new(right + gap.X <= to.X ? right + gap.X : left - gap.X - size.X, high - size.Y / 2);
            // (a few frames: how high it is is known only once it's been drawn)
            settles = ++beside < 5;
        }
        ImGui.SetNextWindowPos(Vector2.Clamp(at, from, to));
    }
    /// <summary>Where the wheel is on the screen: its left, its right, its middle's height. False: its middle isn't on it.</summary>
    private static bool Edges(RpItem item, Vector2 from, Vector2 to, out float left, out float right, out float high) {
        (left, right, high) = (0, 0, 0); var middle = SpinWheels.Middle(item);
        if(!CameraPosition(out var eye)) return false;
        var side = SafeNormal(Vector3.Cross(middle - eye, Vector3.UnitY), Vector3.UnitX) * (SpinWheels.Rim * item.P.Size);
        if(!GameGui.WorldToScreen(middle, out var on, out _) || on.X < from.X || on.Y < from.Y || on.X > to.X || on.Y > to.Y || !GameGui.WorldToScreen(middle - side, out var a, out _) || !GameGui.WorldToScreen(middle + side, out var b, out _)) return false;
        (left, right, high) = (MathF.Min(a.X, b.X), MathF.Max(a.X, b.X), on.Y);
        return true;
    }

    protected override void Body(float width) {
        size = ImGui.GetWindowSize();
        if(ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows) && (ImGui.IsAnyItemActive() || ImGui.IsMouseDown(ImGuiMouseButton.Left) && ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem))) settles = false;
        if(Item is not { } item) { wheels.Hud.AsksNoMore(); return; }
        if(wheels.Of(item) is not { } live) return;            // (just put up)
        var menu = wheels.MenuOf(item);
        Look.PanelHeading($"Slices ({menu.Rows.Count} of {SpinWheel.Most})", FontAwesomeIcon.ChartPie, width);
        ImGui.BeginDisabled(live.Turns);
        Rows(menu, width, live.Turns);
        var half = (width - Gap) / 2;
        if(Button("Add a slice", FontAwesomeIcon.Plus, half, Look.Teal, !menu.Full)) Add(menu);
        ImGui.SameLine();
        if(Button("Shuffle colours", FontAwesomeIcon.Palette, half, Look.PanelAccent)) menu.Shuffle();
        var some = live.Wheel.Slices.Length; var times = Math.Min(menu.Times, SpinWheel.Fits(some)); ImGui.SetNextItemWidth(Label("Slice repeats", width));
        if(ImGui.BeginCombo("##repeats", Repeats[times - 1])) { for(var i = 1; i <= SpinWheel.Fits(some); i++) if(ImGui.Selectable(Repeats[i - 1], i == times)) menu.Repeats(i); ImGui.EndCombo(); }
        if(ImGui.IsItemHovered()) PluginTip.Text("Each slice shows up more than once, with equal chances for all.");
        ImGui.EndDisabled();
        ImGui.Spacing();
        var others = menu.Others; if(UiToggle("Others can spin it too", ref others)) menu.Lets(others);
        ImGui.Spacing();
        var why = wheels.CantSpin(live, item);
        ImGui.BeginDisabled(why != null);
        if(Look.ToolButton(live.Turns ? "Spinning..." : "Spin the wheel", FontAwesomeIcon.SyncAlt, width, Look.Teal, high: MathF.Round(2.4f * Em))) wheels.Spin(item);
        ImGui.EndDisabled(); Look.PanelOutline(false);
        // (a line, said or not: the window stays as high as it is)
        ImGui.TextDisabled(why != null && !live.Turns ? why : live.Last.Count > 0 ? Picked(live, width) : string.Empty);
    }

    private void Rows(WheelMenu menu, float width, bool turns) {
        var high = ImGui.GetFrameHeightWithSpacing(); var many = menu.Rows.Count; var scrolls = many > RowsShown; var cut = -1;
        if(scrolls && !ImGui.BeginChild("##slices", new Vector2(width, high * RowsShown))) { ImGui.EndChild(); return; }
        var side = ImGui.GetFrameHeight(); var room = ImGui.GetContentRegionAvail().X - 2 * (side + Gap);
        for(var i = 0; i < many; i++) {
            ImGui.PushID(i);
            var slice = menu.Rows[i]; var colour = WheelColours.To(slice.Colour); var name = slice.Name;
            if(ImGui.ColorEdit3("##colour", ref colour, Swatch)) menu.Is(i, slice with { Colour = WheelColours.Of(colour) });
            if(ImGui.IsItemActive()) menu.At(i, slice, renderFrame);
            if(ImGui.IsItemHovered()) PluginTip.Text("Pick its colour");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(room);
            if(types == i) { ImGui.SetKeyboardFocusHere(); types = -1; }
            // (no more goes in than it may have. And nothing while it turns: greyed out, a box that's typed in goes on taking letters, and they'd take back what it picks)
            if(ImGui.InputTextWithHint("##name", $"Slice {i + 1}", ref name, WheelSlice.Room(name), turns ? ImGuiInputTextFlags.ReadOnly : ImGuiInputTextFlags.None)) menu.Is(i, menu.Rows[i] with { Name = WheelSlice.Fit(name) });
            if(ImGui.IsItemActive()) menu.At(i, slice, renderFrame);
            // (Enter: on to the next one, or a new one after the last)
            if(!turns && ImGui.IsItemDeactivated() && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter))) { if(i + 1 < many) types = i + 1; else Add(menu); }
            ImGui.SameLine();
            ImGui.BeginDisabled(menu.Few);
            if(Look.ToolButton("Remove", FontAwesomeIcon.Times, side, Look.Coral, iconOnly: true)) cut = i;
            ImGui.EndDisabled();
            ImGui.PopID();
        }
        if(scrolls) ImGui.EndChild();
        if(cut >= 0) menu.Remove(cut);
    }
    private void Add(WheelMenu menu) { if(menu.Add()) types = menu.Rows.Count - 1; }

    private (TurningWheel? Of, int Look, float Width, string Text) picked = (null, -1, 0, string.Empty);
    /// <summary>What it's stopped at so far, as much of it as there's room for.</summary>
    private string Picked(TurningWheel live, float width) {
        if(picked.Of != live || picked.Look != live.Look || picked.Width != width) picked = (live, live.Look, width, QuickPickWindow.Fit("Picked: " + string.Join(", ", live.Last.Select(s => s.Name)), width));
        return picked.Text;
    }
}
