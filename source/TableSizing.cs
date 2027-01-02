using System;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SlappyProps;

namespace GrabbySlappy;

/// <summary>How big a card table, a wheel or a board of yours is: set in its menu, and the next one's as big.</summary>
// (its own metres stay what they are, for the cards, the chairs, the hands: CardFrame. No smaller than it's made, so that everybody who fits it does)
internal static class TableSizing {
    internal static float Fair(float size) => Fair(size, CardTable.Most);
    private static float Fair(float size, float most) => float.IsFinite(size) ? Math.Clamp(size, CardTable.Least, most) : CardTable.Least;

    /// <summary>How big one may be, by its type (a pair's: PropWords.SizeTold). Nobody sits at a wheel to spin, that's for a whole crowd to see.</summary>
    private static float MostOf(string type) => type == "rp_spinwheel" ? SpinWheel.Biggest : CardTable.Most;
    /// <summary>What has no size of its own among the settings: as big as you've last had one of that sort.</summary>
    internal static float Of(Settings config, string type) => config.RpSizes is { } all && all.TryGetValue(type, out var size) ? Fair(size, MostOf(type)) : 1;
    internal static void Menu(GameParts its, RpItem item) {
        var type = item.P.Type; var had = Of(its.Config, type); var kept = had; Menu(its, item, PropNames.RpName(type), ref kept);
        if(kept != had) (its.Config.RpSizes ??= [])[type] = kept;
    }

    /// <summary>(The menu of yours. Not while somebody's at it: the chairs would go from under them - it's all greyed out then)</summary>
    internal static void Menu(GameParts its, RpItem item, string what, ref float kept) {
        Look.PanelHeading(what, FontAwesomeIcon.ArrowsAlt, 234 * UiScale);
        ImGui.SetNextItemWidth(150 * UiScale);
        var big = item.P.Size * 100;
        var changed = ImGui.SliderFloat("Size", ref big, CardTable.Least * 100, MostOf(item.P.Type) * 100, "%.0f%%", ImGuiSliderFlags.AlwaysClamp);
        if(ImGui.IsItemHovered() && !ImGui.IsItemActive()) PluginTip.Text("Right-click to reset to default.");
        var again = ImGui.IsItemClicked(ImGuiMouseButton.Right); if(again) (big, changed) = (100, true);
        if(changed && its.Owners.RpAdopt(item)) {
            kept = item.P.Size = Fair(MathF.Round(big) / 100, MostOf(item.P.Type));
            its.Props.Scene?.Put(item.P.Id, item.P.PutAt, item.P.PutYaw);
        }
        if(again || ImGui.IsItemDeactivatedAfterEdit()) its.Save();
    }
}
