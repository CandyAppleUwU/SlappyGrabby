using System;
using System.Collections.Generic;
using Dalamud.Bindings.ImGui;

namespace GrabbySlappy;

// When the keys work at all: only on the jobs picked (none picked: all of them), only in the HUD layouts ticked (none
// ticked: any), and - if asked - never with your weapon drawn. Not met: no key of ours does anything (KeyCombos.cs).
public sealed partial class Plugin {
    private List<(uint Id, string Short, string Name)>? keyJobs;

    // (职业名：按 ClassJob 的 RowId 定死，跟客户端语言无关 - 英文表里也只有英文名，中文界面上就成了英文)
    private static readonly Dictionary<uint, string> JobNamesCn = new() {
        [1] = "剑术师", [2] = "格斗家", [3] = "斧术师", [4] = "枪术师", [5] = "弓术师", [6] = "幻术师", [7] = "咒术师",
        [8] = "刻木匠", [9] = "锻铁匠", [10] = "铸甲匠", [11] = "雕金匠", [12] = "制革匠", [13] = "裁衣匠", [14] = "炼金术士", [15] = "烹调师",
        [16] = "采矿工", [17] = "园艺工", [18] = "捕鱼人",
        [19] = "骑士", [20] = "武僧", [21] = "战士", [22] = "龙骑士", [23] = "吟游诗人", [24] = "白魔法师", [25] = "黑魔法师", [26] = "秘术师",
        [27] = "召唤师", [28] = "学者", [29] = "双剑师", [30] = "忍者", [31] = "机工士", [32] = "暗黑骑士", [33] = "占星术士", [34] = "武士",
        [35] = "赤魔法师", [36] = "青魔法师", [37] = "绝枪战士", [38] = "舞者", [39] = "钐镰客", [40] = "贤者", [41] = "蝰蛇剑士",
        [42] = "绘灵法师", [43] = "驯兽师",
    };

    private List<(uint Id, string Short, string Name)> KeyJobs() {
        if(keyJobs != null) return keyJobs;
        var list = new List<(uint, string, string)>();
        try {
            foreach(var job in Data.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>()) {
                var abbreviation = job.Abbreviation.ExtractText();
                if(job.RowId == 0 || abbreviation.Length == 0) continue;
                var name = JobNamesCn.TryGetValue(job.RowId, out var cn) ? cn : job.NameEnglish.ExtractText();
                list.Add((job.RowId, abbreviation, name.Length > 0 ? name : abbreviation));
            }
        } catch(Exception e) { Log.Warning($"[keys] couldn't read the jobs: {e.Message}"); }
        return keyJobs = list;
    }

    private string KeyJobsLabel() {
        var picked = config.KeybindJobs;
        if(picked.Count == 0) return "全部（ALL）";
        var names = new List<string>();
        foreach(var job in KeyJobs()) if(picked.Contains(job.Id)) names.Add(job.Short);
        if(names.Count == 0) return "全部（ALL）";
        return names.Count <= 5 ? string.Join(", ", names) : string.Join(", ", names.GetRange(0, 5)) + $" +{names.Count - 5}";
    }

    /// <summary>Every frame: whether the keys work now.</summary>
    private unsafe bool KeysAllowedNow() {
        if(Objects.LocalPlayer is not { } self) return true;
        if(config.KeybindJobs.Count > 0 && !config.KeybindJobs.Contains(self.ClassJob.RowId)) return false;
        if(config.KeybindNoWeapon && self.StatusFlags.HasFlag(Dalamud.Game.ClientState.Objects.Enums.StatusFlags.WeaponOut)) return false;
        if((config.KeybindHuds & 15) != 0) {
            try {
                var addons = FFXIVClientStructs.FFXIV.Client.UI.Misc.AddonConfig.Instance();
                if(addons != null && addons->ActiveDataSet != null) {
                    var layout = (int)addons->ActiveDataSet->CurrentHudLayout;
                    if(layout >= 0 && layout < 4 && (config.KeybindHuds & (1 << layout)) == 0) return false;
                }
            } catch(Exception) { }
        }
        return true;
    }

    private string keyJobFind = string.Empty;

    /// <summary>Above the keys: the jobs they work on, and the other conditions.</summary>
    private bool DrawKeyConditions(float scale) {
        var changed = false;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("按键任务");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(230 * scale);
        if(ImGui.BeginCombo("##keyjobs", KeyJobsLabel(), ImGuiComboFlags.HeightLarge)) {
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##keyjobfind", "搜索……", ref keyJobFind, 32);
            if(ImGui.Selectable("全部（ALL）", config.KeybindJobs.Count == 0, ImGuiSelectableFlags.DontClosePopups) && config.KeybindJobs.Count > 0) { config.KeybindJobs.Clear(); changed = true; }
            foreach(var job in KeyJobs()) {
                if(keyJobFind.Length > 0 && !job.Name.Contains(keyJobFind, StringComparison.OrdinalIgnoreCase) && !job.Short.Contains(keyJobFind, StringComparison.OrdinalIgnoreCase)) continue;
                var on = config.KeybindJobs.Contains(job.Id);
                if(!ImGui.Selectable($"{job.Name}（{job.Short}）##keyjob{job.Id}", on, ImGuiSelectableFlags.DontClosePopups)) continue;
                if(on) config.KeybindJobs.Remove(job.Id); else config.KeybindJobs.Add(job.Id);
                changed = true;
            }
            ImGui.EndCombo();
        }
        if(ImGui.Button("附加条件")) ImGui.OpenPopup("##keyconditions");
        if(ImGui.BeginPopup("##keyconditions")) {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("仅在界面布局编辑时生效：");
            for(var i = 0; i < 4; i++) {
                ImGui.SameLine();
                var on = (config.KeybindHuds & (1 << i)) != 0;
                if(!ImGui.Checkbox($"{i + 1}##keyhud{i}", ref on)) continue;
                config.KeybindHuds = on ? config.KeybindHuds | (1 << i) : config.KeybindHuds & ~(1 << i);
                changed = true;
            }
            changed |= ImGui.Checkbox("武器出鞘时永不生效", ref config.KeybindNoWeapon);
            ImGui.EndPopup();
        }
        return changed;
    }
}
