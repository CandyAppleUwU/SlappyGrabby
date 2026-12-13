using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace GrabbySlappy;

// /slappy dps dev: the DPS tests, out of the settings - drips, floods, the stringy drip, a copy of you to aim at.
public sealed partial class Plugin {
    private DpsDevWindow dpsDevWindow = null!;

    private sealed class DpsDevWindow : Window {
        private readonly Plugin plugin;

        public DpsDevWindow(Plugin plugin) : base("DPS 开发###GrabbySlappyDpsDev", ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.AlwaysAutoResize) {
            this.plugin = plugin;
        }

        public override void Draw() {
            var p = plugin;
            // (drips out of a spot - on your screen only)
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("滴落");
            ImGui.SameLine(110);
            if(ImGui.Button("阴道##driptest")) p.DripTestStart(0);
            ImGui.SameLine();
            if(ImGui.Button("后穴##driptest")) p.DripTestStart(1);
            ImGui.SameLine();
            ImGui.Checkbox("保持滴落##driptest", ref p.dripLoop);
            if(p.DripTestBusy) { ImGui.SameLine(); if(ImGui.Button("停止##driptest")) p.DripTestStop(); }
            // (a flood: pushed out of a hole)
            ImGui.BeginDisabled(p.ClimaxOn);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("洪流");
            ImGui.SameLine(110);
            if(ImGui.Button("Pussy##flood") && !p.FloodStart(0)) Say("[Slappy & Grabby] 请先设置小穴的洞（Configure Holes）");
            ImGui.SameLine();
            if(ImGui.Button("Anus##flood") && !p.FloodStart(1)) Say("[Slappy & Grabby] 请先设置肛门的洞（Configure Holes）");
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("极限喷涌");
            ImGui.SameLine(110);
            if(ImGui.Button("Pussy##floodx") && !p.FloodStart(0, true)) Say("[Slappy & Grabby] 请先设置小穴的洞（Configure Holes）");
            ImGui.SameLine();
            if(ImGui.Button("Anus##floodx") && !p.FloodStart(1, true)) Say("[Slappy & Grabby] 请先设置肛门的洞（Configure Holes）");
            ImGui.EndDisabled();
            // (the stringy drip)
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("丝状滴落");
            ImGui.SameLine(110);
            if(ImGui.Button("阴道##stringdrip")) p.StringDripStart(0);
            ImGui.SameLine();
            if(ImGui.Button("后穴##stringdrip")) p.StringDripStart(1);
            ImGui.SameLine();
            ImGui.Checkbox("继续##stringdrip", ref p.stringLoop);
            if(p.StringDripOn) { ImGui.SameLine(); if(ImGui.Button("停止##stringdrip")) p.StringDripStop(); }
            ImGui.TextDisabled("仅在你的画面上。");
            // (a copy of you to aim at - standing, or lying on its back or front)
            ImGui.Separator();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("测试复制体");
            ImGui.SameLine(110);
            if(p.testClone == 0) { if(ImGui.Button("复制一个我##cumclone")) p.SpawnTestClone(); }
            else {
                if(ImGui.Button("再放一次在这里##cumclone")) p.PlaceTestClone();
                ImGui.SameLine();
                if(ImGui.Button("移除##cumclone")) p.RemoveTestClone();
            }
            ImGui.SetNextItemWidth(220);
            ImGui.Combo("躺姿##cumclone", ref p.TestCloneLying, TestCloneLyings, TestCloneLyings.Length);
            ImGui.SetNextItemWidth(220);
            if(ImGui.SliderFloat("多远##cumclone", ref p.TestCloneDistance, 0.3f, 2.5f, "%.1f m")) p.PlaceTestClone();
            ImGui.TextDisabled("仅在你的画面上。射出的东西会落在它身上，也落在你身上。");
        }
    }
}
