using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace GrabbySlappy;

/// <summary>One hand's strokes in a hand DPS (HandDps.cs).</summary>
public sealed class HandStroke {
    public float Speed = 80f;     // strokes a minute
    public float Amount = 0.6f;   // how much of the shaft each goes along (0.1 - 1)
    public int From;              // where round it: 0 the side (where the arm comes from), 1 the top, 2 underneath
    public float Left, Up;        // moved off the shaft: left / right, up / down of it (metres)
    public float FingerLeft, FingerHigh, FingerForward;   // fingering, moved off her pussy: toward her left / right, up / down her, her front / her back (metres, 5 cm at most)
    public float Thick;           // the shaft taken as this much thicker for the grip (metres, on its radius)
    public int Thumb;             // the thumb toward: 0 the tip, 1 the base
}

/// <summary>What a piece of clothing turns into when it's taken off (nothing, unless picked) - and its dyes.</summary>
public sealed class UndressPiece {
    public uint Item;        // (the game's item; 0: nothing)
    public byte Dye1, Dye2;  // (the game's dyes; 0: none)
}

// The options window (the cog in the main window's title bar): Undress and Sound.
//   Undress - laid out as Glamourer's equipment list (dyes, item, slot): what each slot becomes once it's "关闭" - nothing,
//     unless something's picked, with its dyes; and each accessory can go with a piece: off (or swapped) when that piece is.
//     All of it is about YOUR character: it's your own game that takes your clothes off (Undress.cs).
public sealed partial class Plugin {
    // (Glamourer's slots: ears 9, neck 10, wrists 11, right ring 12, left ring 14)
    private static readonly (int Slot, string Name)[] UndressExtras = { (9, "耳环"), (10, "项链"), (11, "手镯"), (12, "右手戒指"), (14, "左手戒指"), (UndressFacewear, "面部饰品") };
    private const int UndressFacewear = 100;   // (not one of Glamourer's equipment slots: its "附加物品" - glasses and the like; no dyes)
    // (every row, named and ordered as Glamourer's own equipment list)
    private static readonly (int Slot, string Name)[] UndressRows = {
        (3, "头部"), (4, "身体"), (5, "手部"), (7, "腿部"), (8, "脚部"), (9, "耳部"), (10, "颈部"), (11, "腕部"), (12, "右手戒指"), (14, "左手戒指"), (UndressFacewear, "面部饰品"),
    };
    private static readonly (int Slot, string Name)[] UndressPieceNames = { (3, "头部"), (4, "身体"), (5, "手部"), (7, "腿部"), (8, "脚部") };

    /// <summary>The area whose undressing changes this slot (0: none - it stays on). As it comes: clothes with their own area, accessories stay on.</summary>
    private static int UndressGoesWith(Settings config, int slot) => GoesWith(config.UndressWith, slot);
    private static int GoesWith(Dictionary<int, int> with, int slot) =>
        with.TryGetValue(slot, out var picked) ? picked : UndressSlotKnown(slot) ? slot : 0;

    private Dictionary<int, List<(uint Id, string Name)>>? wearables;     // per slot, by name
    private Dictionary<uint, string>? wearableNames;
    private List<(byte Id, string Name, Vector4 Colour)>? dyes;

    private const string UndressSmallclothes = "内衣（NPC）";
    private static uint UndressSmallclothesId(int slot) => uint.MaxValue - 256u - (uint)slot;   // (as Glamourer numbers it)

    /// <summary>The game's clothes per slot and its dyes, read once.</summary>
    private void LoadWearables() {
        if(wearables != null) return;
        var bySlot = new Dictionary<int, List<(uint, string)>>();
        foreach(var (slot, _) in UndressRows) bySlot[slot] = new List<(uint, string)>();
        var names = new Dictionary<uint, string>();
        var dyeList = new List<(byte, string, Vector4)>();
        try {
            foreach(var item in Data.GetExcelSheet<Lumina.Excel.Sheets.Item>()) {
                if(item.RowId == 0 || item.EquipSlotCategory.ValueNullable is not { } category) continue;
                var name = item.Name.ExtractText();
                if(name.Length == 0) continue;
                void Add(int slot) { bySlot[slot].Add((item.RowId, name)); names[item.RowId] = name; }
                if(category.Head == 1) Add(3);
                else if(category.Body == 1) Add(4);
                else if(category.Gloves == 1) Add(5);
                else if(category.Legs == 1) Add(7);
                else if(category.Feet == 1) Add(8);
                else if(category.Ears == 1) Add(9);
                else if(category.Neck == 1) Add(10);
                else if(category.Wrists == 1) Add(11);
                else if(category.FingerR == 1 || category.FingerL == 1) { Add(12); Add(14); }
            }
            // (facewear: its own sheet - kept apart from the items' ids)
            foreach(var glasses in Data.GetExcelSheet<Lumina.Excel.Sheets.Glasses>()) {
                if(glasses.RowId == 0) continue;
                var name = glasses.Name.ExtractText();
                if(name.Length > 0) bySlot[UndressFacewear].Add((glasses.RowId, name));
            }
            foreach(var list in bySlot.Values) list.Sort((a, b) => string.Compare(a.Item2, b.Item2, StringComparison.OrdinalIgnoreCase));
            // (Glamourer's own "内衣（NPC）" - not an item in the game's list: its made-up id for each slot, first in the list)
            foreach(var slot in new[] { 3, 4, 5, 7, 8 }) {
                var smallclothes = UndressSmallclothesId(slot);
                bySlot[slot].Insert(0, (smallclothes, UndressSmallclothes));
                names[smallclothes] = UndressSmallclothes;
            }
            foreach(var stain in Data.GetExcelSheet<Lumina.Excel.Sheets.Stain>()) {
                if(stain.RowId == 0 || stain.RowId > byte.MaxValue) continue;
                var name = stain.Name.ExtractText();
                if(name.Length == 0) continue;
                var c = stain.Color;
                dyeList.Add(((byte)stain.RowId, name, new Vector4(((c >> 16) & 0xFF) / 255f, ((c >> 8) & 0xFF) / 255f, (c & 0xFF) / 255f, 1f)));
            }
        } catch(Exception ex) {
            Log.Warning($"[undress] the game's clothes couldn't be read: {ex.Message}");
        }
        wearables = bySlot;
        wearableNames = names;
        dyes = dyeList;
    }

    private sealed class OptionsWindow : Window {
        private readonly Plugin plugin;
        private string itemFind = string.Empty, dyeFind = string.Empty;
        private const int MostShown = 250;

        // (an ordinary window: one size for every tab, dragged bigger or smaller like any other - it scrolls when it's
        // smaller than what's in it)
        public OptionsWindow(Plugin plugin) : base("Slappy & Grabby - 设置###GrabbySlappyOptions") {
            this.plugin = plugin;
            Size = new System.Numerics.Vector2(640, 620);
            SizeCondition = ImGuiCond.FirstUseEver;
            SizeConstraints = new WindowSizeConstraints { MinimumSize = new System.Numerics.Vector2(360, 240), MaximumSize = new System.Numerics.Vector2(4000, 4000) };
        }

        private static float Scale => UiScale;

        internal bool collapseSpots = true;
        private bool selectDps;
        public override void OnOpen() { collapseSpots = true; }

        /// <summary>(/slappy dps) The window up, on its DPS tab.</summary>
        public void ShowDps() { IsOpen = true; selectDps = true; }

        private bool selectGeneral;
        /// <summary>(The main window's "设置":) the window up, on its General tab.</summary>
        public void ShowGeneral() { IsOpen = true; selectGeneral = true; }

        /// <summary>The General tab: on or off, where, and the plugin's chat lines.</summary>
        private static bool General(Settings config) {
            var changed = false;
            ImGui.Spacing();
            changed |= ImGui.Checkbox("开启", ref config.Enabled);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("抓取、拍打、牵手，以及配对对象的手放在你身上。\n关闭：整个插件停止 —— 一切松手并断开同步。\n战斗中或 PvP 中永不生效。");
            ImGui.SameLine(0, 16 * Scale);
            ImGui.BeginDisabled(!config.Enabled);
            changed |= ImGui.Checkbox("GPose 中", ref config.InGpose);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("GPose 中也能抓和拍。");
            ImGui.SameLine(0, 16 * Scale);
            changed |= ImGui.Checkbox("副本中", ref config.InDuty);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("副本中也能抓和拍（战斗中永不行）。\n被牵手牵着走或挂锁链，在副本和 PvP 中永不生效。");
            ImGui.EndDisabled();
            ImGui.Spacing();
            if(ImGui.Checkbox("关闭 Slappy 聊天消息", ref config.ChatMuted)) { ChatQuiet = config.ChatMuted; changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("插件在聊天栏输出的话 —— 命令做了什么、谁在请求等等。\n命令列表（输入未知的 /slappy ... 时）仍会显示。");
            changed |= ImGui.Checkbox("显示在服务器信息栏", ref config.ServerInfoBar);
            changed |= ImGui.Checkbox("动态互动系统（18+）", ref config.DpsOn);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("关闭：完全没有 DPS —— 谁的都不会进入你，你的也不进入任何人，你也看不到配对对象的。");
            return changed;
        }

        private bool selectKeys;
        /// <summary>(The main window's "按键配置":) the window up, on its Keybinds tab.</summary>
        public void ShowKeys() { IsOpen = true; selectKeys = true; }

        // (GPose: who's picked as the giver / the receiver, and the spot)
        private nint poseGiver, poseReceiver;
        private int poseAction;
        // (Type: 0 a shaft in a spot (Hole: which); 1 a hand (Hole: 0 left, 1 right - Kind: 0 a stroke, 1 fingering her pussy, 2 the butthole);
        // 2 carried; 3 a hand held; 4 a leash; 5 a balloon; 6 a rimjob - the giver's mouth)
        private static readonly (string Label, int Type, int Hole, int Kind)[] PoseActions = {
            ("私处", 0, 0, 0), ("臀部", 0, 1, 0), ("口部", 0, 2, 0), ("Rimjob", 6, 0, 0), ("胸部", 0, DpsTits, 0),
            ("右手撸动", 1, 1, 0), ("左手撸动", 1, 0, 0), ("右手 手指私处", 1, 1, 1), ("左手 手指私处", 1, 0, 1), ("右手 手指肛门", 1, 1, 2), ("左手 手指肛门", 1, 0, 2),
            ("抱起", 2, 0, 0), ("牵手", 3, 0, 0), ("锁链", 4, 0, 0), ("气球", 5, 0, 0),
        };

        public override void Draw() {
            var config = plugin.config;
            var changed = false;
            if(ImGui.BeginTabBar("##slappyoptions")) {
                var keysFlags = selectKeys ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
                selectKeys = false;
                var generalFlags = selectGeneral ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
                selectGeneral = false;
                if(ImGui.BeginTabItem("常规", generalFlags)) { changed |= General(config); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("按键", keysFlags)) { ImGui.BeginDisabled(!config.Enabled); changed |= plugin.settingsWindow.DrawKeys(config); ImGui.EndDisabled(); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("抓取")) { ImGui.BeginDisabled(!config.Enabled); changed |= Grab(config); ImGui.EndDisabled(); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("许可")) { ImGui.BeginDisabled(!config.Enabled); changed |= Consent(config); ImGui.EndDisabled(); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("脱衣")) { ImGui.BeginDisabled(!config.Enabled); changed |= Undress(config); ImGui.EndDisabled(); ImGui.EndTabItem(); }
                var dpsFlags = selectDps ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
                selectDps = false;
                if(ImGui.BeginTabItem("DPS", dpsFlags)) { ImGui.BeginDisabled(!config.Enabled); changed |= Dps(config); ImGui.EndDisabled(); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("玩具")) { ImGui.BeginDisabled(!config.Enabled); changed |= plugin.DrawToys(); ImGui.EndDisabled(); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("行走")) { ImGui.BeginDisabled(!config.Enabled); changed |= Walking(config); ImGui.EndDisabled(); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("声音")) {
                    ImGui.BeginDisabled(!config.Enabled);
                    changed |= Sound(config);
                    // (the DPS's own, all of them - as in the DPS settings' Sounds)
                    ImGui.Spacing();
                    ImGui.TextColored(new Vector4(0.95f, 0.55f, 0.85f, 1f), "DPS");
                    ImGui.Separator();
                    ImGui.BeginDisabled(!config.SoundDps);
                    changed |= DpsSoundsBody(config);
                    ImGui.EndDisabled();
                    ImGui.EndDisabled();
                    ImGui.EndTabItem();
                }
                if(ImGui.BeginTabItem("统计")) { changed |= Stats(); ImGui.EndTabItem(); } else statsResetStep = 0;
                ImGui.EndTabBar();
            }
            if(changed) plugin.Save();
        }

        // ---------------------------------------------------------------- stats

        private int statsResetStep;   // (the reset: 0 not asked, 1 asked once, 2 asked twice)

        private bool Stats() {
            var main = plugin.mainConfig;
            var changed = ImGui.Checkbox("统计（本地统计，绝不发送到任何地方）##statson", ref main.StatsOn);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("关闭：不统计任何东西。");
            if(ImGui.Button("显示统计##statsshow")) plugin.statsWindow.Toggle();
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            switch(statsResetStep) {
                case 0:
                    if(ImGui.Button("重置统计##statsreset")) statsResetStep = 1;
                    break;
                case 1:
                    ImGui.TextColored(new Vector4(1f, 0.75f, 0.3f, 1f), "将所有统计重置为 0？");
                    if(ImGui.Button("是的，重置##statsreset1")) statsResetStep = 2;
                    ImGui.SameLine();
                    if(ImGui.Button("取消##statscancel1")) statsResetStep = 0;
                    break;
                default:
                    ImGui.TextColored(new Vector4(1f, 0.4f, 0.4f, 1f), "确定吗？此操作无法撤销。");
                    if(ImGui.Button("全部重置##statsreset2")) { plugin.ResetStats(); statsResetStep = 0; Say("[Slappy & Grabby] 统计已重置。"); }
                    ImGui.SameLine();
                    if(ImGui.Button("取消##statscancel2")) statsResetStep = 0;
                    break;
            }
            return changed;
        }

        // ---------------------------------------------------------------- consent

        private static bool Consent(Settings config) {
            ImGui.TextUnformatted("所有人的默认许可设置");
            ImGui.TextDisabled("勾选：无需询问即允许。用于你还没做任何设置的人。");
            ImGui.Spacing();
            var changed = ImGui.Checkbox("牵手##defconsent", ref config.DefHandsOk); ConsentTip("手部"); changed |= AutoDeny(config.DefHandsOk, "hands", ref config.AutoDenyHands);
            changed |= ImGui.Checkbox("锁链##defconsent", ref config.DefLeashOk); ConsentTip("锁链"); changed |= AutoDeny(config.DefLeashOk, "leash", ref config.AutoDenyLeash);
            changed |= ImGui.Checkbox("抱起##defconsent", ref config.DefCarryOk); ConsentTip("抱起"); changed |= AutoDeny(config.DefCarryOk, "carry", ref config.AutoDenyCarry);
            changed |= ImGui.Checkbox("亲吻##defconsent", ref config.DefKissOk); ConsentTip("亲吻"); changed |= AutoDeny(config.DefKissOk, "kiss", ref config.AutoDenyKiss);
            changed |= ImGui.Checkbox("脱衣##defconsent", ref config.DefUndressOk); ConsentTip("脱衣"); changed |= AutoDeny(config.DefUndressOk, "undress", ref config.AutoDenyUndress);
            changed |= ImGui.Checkbox("DPS##defconsent", ref config.DefDpsOk); ConsentTip("DPS"); changed |= AutoDeny(config.DefDpsOk, "dps", ref config.AutoDenyDps);
            changed |= ImGui.Checkbox("触摸##defconsent", ref config.DefTouchOk); ConsentTip("触碰");
            return changed;
        }

        /// <summary>On the right of an unticked default: its requests said no to at once, no prompt shown.</summary>
        private static bool AutoDeny(bool allowed, string id, ref bool on) {
            if(allowed) return false;
            ImGui.SameLine(110 * Scale);
            return ImGui.Checkbox($"自动拒绝##autodeny{id}", ref on);
        }

        // ---------------------------------------------------------------- grabbing

        private static bool Grab(Settings config) {
            var changed = ImGui.Checkbox("蹲下和跪下以够到##grabcrouch", ref config.GrabCrouchOn);
            ImGui.SameLine();
            ImGui.TextColored(new System.Numerics.Vector4(1f, 0.25f, 0.25f, 1f), "（实验性）");
            ImGui.TextDisabled("抓的位置太低或手臂够不到时：身体会靠近一步、蹲下\n或跪下以够到。");
            changed |= ImGui.Checkbox("蹲下和跪下以亲吻##kisscrouch", ref config.KissCrouch);
            changed |= ImGui.Checkbox("走过去抓够不到的人##grabapproach", ref config.GrabApproach);
            changed |= ImGui.Checkbox("转向你抓的对象##grabtwist", ref config.GrabTwist);
            changed |= ImGui.Checkbox("忽略我的发型##hairoff", ref config.HairOff);
            ImGui.TextDisabled("没人能抓或拉你的头发——手会落到头发下面的头上。");
            return changed;
        }

        // ---------------------------------------------------------------- DPS (the dynamic penetration system)

        // (the order they're listed in)
        private static readonly int[] DpsOrder = { 0, 2, 1 };
        private static readonly int[] DpsGoOrder = { 0, 2, 1, DpsTits, DpsLeftHand, DpsRightHand };

        internal bool Dps(Settings config) {
            var changed = false;
            ImGui.Spacing();
            if(SelfLalafell) {
                // (none of it for a Lalafell: nothing to set up, nothing shown)
                plugin.dpsPicking = -1;
                plugin.dpsPropOn = false;
                ImGui.TextDisabled("拉拉肥无法使用动态互动系统。");
                return false;
            }
            // (top left: lining up on Give / Receive; top right: the configurations - your spots, the test prop)
            changed |= ImGui.Checkbox("自动对齐", ref config.AutoAlign);
            ImGui.SameLine();
            const string configLabel = "DPS 配置";
            var configWidth = ImGui.CalcTextSize(configLabel).X + ImGui.GetStyle().FramePadding.X * 2;
            ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetWindowContentRegionMax().X - configWidth));
            if(ImGui.Button(configLabel + "##dpsconfig")) plugin.dpsConfigWindow.Toggle();
            // with your target: yours into theirs (top), theirs into yours (bottom) - the same as the commands (not in GPose)
            if(!Client.IsGPosing) {
                ImGui.TextColored(new Vector4(1f, 0.6f, 0.85f, 1f), "与你的目标");
                ImGui.Separator();
                for(var role = 0; role < 2; role++) {
                    ImGui.AlignTextToFramePadding();
                    ImGui.TextUnformatted(role == 0 ? "主动" : "被动");
                    if(ImGui.IsItemHovered()) ImGui.SetTooltip(role == 0 ? "你进入对方 —— /slappy top <部位>" : "对方进入你 —— /slappy bot <部位>");
                    foreach(var i in DpsGoOrder) {
                        ImGui.SameLine(i == DpsGoOrder[0] ? 50 * Scale : 0);
                        var goLabel = char.ToUpperInvariant(DpsNames[i][0]) + DpsNames[i][1..];
                        if(ImGui.Button($"{goLabel}##dpsgo{role}{i}", new Vector2(ImGui.CalcTextSize(goLabel).X + 16 * Scale, 0))) plugin.DpsCommand(i, role == 1);
                    }
                }
                if(ImGui.Button("停止##dpsstop", new Vector2(70 * Scale, 0))) plugin.DpsStopAll();
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("结束它 —— 你的，以及和你在一起的人的。另有：/slappy stop，或走开 5 米。");
                ImGui.SameLine();
                ImGui.TextDisabled("先选中一个配对对象。系统会先询问对方，除非对方已为你勾选 DPS。");
                // (together without a DPS: just to come on each other)
                if(ImGui.Button("与目标同组##cumgroup")) plugin.CumGroupToggle();
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("不用 DPS：你们可以互相射在对方身上—— /slappy group");
                if(plugin.cumGroup.Count > 0) {
                    ImGui.SameLine();
                    if(ImGui.Button("清除组##cumgroup")) plugin.CumGroupClear();
                    ImGui.SameLine();
                    ImGui.TextDisabled($"{plugin.cumGroup.Count} added");
                }
            }

            ImGui.Spacing();
            // (presets: all of it saved by name - loaded, deleted)
            changed |= plugin.DpsPresetsBar(Scale);
            changed |= DpsSections(config);
            DpsPose();
            return changed;
        }

        /// <summary>The DPS settings' dropdowns: the hands, sounds, jiggle, bulge, the mouth, the spots, faces, moans, knot,
        /// dangling - each lit while what it's about is going on.</summary>
        internal bool DpsSections(Settings config) {
            var changed = false;
            // (your hands' strokes - each its own dropdown, green while that hand's going)
            changed |= plugin.HandDpsSettings(config, Scale);
            if(dpsResetDone) { dpsResetDone = false; changed = true; }
            // (lit while they're in use: something in your pussy or butthole - or yours in someone's)
            var takingLow = TakingIn(0) || TakingIn(1);
            var givingLow = plugin.GivingIn(0) || plugin.GivingIn(1);
            var givingHand = plugin.GivingIn(DpsLeftHand) || plugin.GivingIn(DpsRightHand);
            var titsBusy = plugin.GivingIn(DpsTits);   // (yours between someone's breasts)   // (yours in a hand - someone's, or your own)
            // (what's going on with you now - which sounds are in use: their names lit)
            var handNow = givingHand || TakingIn(DpsLeftHand) || TakingIn(DpsRightHand);
            var titsNow = titsBusy || TakingIn(DpsTits);
            var mouthNow = TakingIn(2) || plugin.GivingIn(2) || plugin.LickingNow();
            var anyNow = takingLow || givingLow || handNow || titsNow || mouthNow;
            if(DpsSection(17, "音效###dpssounds", anyNow || plugin.ClimaxOn || plugin.SequenceOn, isNew: true)) {
                ImGui.Indent();
                changed |= DpsSoundsBody(config);
                ImGui.Unindent();
            }
            if(DpsSection(3, "晃动###dpsjiggle", takingLow || givingLow)) {
                ImGui.Indent();
                JiggleSettings(config);
                var styles = JigglePartStyles(config);
                // (every part's style at once - each can still be changed on its own, on its row)
                var same = styles[0] == styles[1] && styles[1] == styles[2];   // (the belly's in Bulge)
                // (the word over the sliders, the dropdown over the parts' own dropdowns)
                ImGui.SetCursorPosX(110 * Scale);
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted("风格");
                ImGui.SameLine(110 * Scale + 160 * Scale + 4 * Scale);
                ImGui.SetNextItemWidth(90 * Scale);
                if(ImGui.BeginCombo("##jigglestyleall", same ? JiggleStyleNames[styles[0]] : "混合")) {
                    for(var n = 0; n < JiggleStyleNames.Length; n++)
                        if(ImGui.Selectable(JiggleStyleNames[n], same && styles[0] == n)) { for(var j = 0; j < 3; j++) styles[j] = n; changed = true; }
                    ImGui.EndCombo();
                }
                changed |= plugin.ResetIcon("JigglePartStyle[0]", "JigglePartStyle[1]", "JigglePartStyle[2]");
                for(var j = 0; j < 3; j++) {
                    changed |= ImGui.Checkbox($"{JiggleNames[j]}##jiggle{j}", ref config.JiggleOn![j]);
                    ImGui.SameLine(110 * Scale);
                    ImGui.SetNextItemWidth(160 * Scale);
                    var percent = config.JiggleStrength![j] * 100f;
                    if(ImGui.SliderFloat($"##jigglestrength{j}", ref percent, 0f, JiggleMostOf(j) * 100f, "%.0f%%")) { config.JiggleStrength[j] = Math.Clamp(percent / 100f, 0f, JiggleMostOf(j)); changed = true; }
                    // (how this part jiggles)
                    ImGui.SameLine(0, 4 * Scale);
                    ImGui.SetNextItemWidth(90 * Scale);
                    var style = styles[j];
                    if(ImGui.Combo($"##jigglestyle{j}", ref style, JiggleStyleNames, JiggleStyleNames.Length)) { styles[j] = style; changed = true; }
                    changed |= plugin.ResetIcon($"JiggleStrength[{j}]", $"JigglePartStyle[{j}]");
                }
                changed |= ImGui.Checkbox("身体##react", ref config.ReactOn);
                ImGui.SameLine(110 * Scale);
                ImGui.SetNextItemWidth(160 * Scale);
                var reactPercent = config.ReactStrength * 100f;
                if(ImGui.SliderFloat("##reactstrength", ref reactPercent, 0f, 300f, "%.0f%%")) { config.ReactStrength = Math.Clamp(reactPercent / 100f, 0f, 3f); changed = true; }
                changed |= plugin.ResetIcon("ReactStrength");
                ImGui.Unindent();
            }
            if(DpsSection(4, "隆起###dpsbulge", takingLow)) {
                ImGui.Indent();
                const int belly = 3;
                changed |= ImGui.Checkbox($"{JiggleNames[belly]}##jiggle{belly}", ref config.JiggleOn![belly]);
                ImGui.SameLine(110 * Scale);
                ImGui.SetNextItemWidth(160 * Scale);
                var bellyPercent = config.JiggleStrength![belly] * 100f;
                if(ImGui.SliderFloat($"##jigglestrength{belly}", ref bellyPercent, 0f, JiggleMostOf(belly) * 100f, "%.0f%%")) { config.JiggleStrength[belly] = Math.Clamp(bellyPercent / 100f, 0f, JiggleMostOf(belly)); changed = true; }
                changed |= plugin.ResetIcon("JiggleStrength[3]");
                // (the belly: from how deep in it starts, to how deep it's all the way)
                var depthFrom = config.BellyDepthFrom * 100f;
                var depthTo = config.BellyDepthTo * 100f;
                ImGui.SetCursorPosX(110 * Scale);
                ImGui.SetNextItemWidth(78 * Scale);
                if(ImGui.SliderFloat("##bellyfrom", ref depthFrom, 0f, BellyDeepest * 100f, "%.0f cm")) { config.BellyDepthFrom = Math.Clamp(depthFrom / 100f, 0f, BellyDeepest); if(config.BellyDepthTo < config.BellyDepthFrom + 0.01f) config.BellyDepthTo = MathF.Min(config.BellyDepthFrom + 0.01f, BellyDeepest); changed = true; }
                ImGui.SameLine(0, 4 * Scale);
                ImGui.SetNextItemWidth(78 * Scale);
                if(ImGui.SliderFloat("深度##bellyto", ref depthTo, 0f, BellyDeepest * 100f, "%.0f cm")) { config.BellyDepthTo = Math.Clamp(depthTo / 100f, 0f, BellyDeepest); if(config.BellyDepthFrom > config.BellyDepthTo - 0.01f) config.BellyDepthFrom = MathF.Max(config.BellyDepthTo - 0.01f, 0f); changed = true; }
                changed |= plugin.ResetIcon("BellyDepthFrom", "BellyDepthTo");
                ImGui.Unindent();
            }
            // (the mouth's own: lit while something's in yours - not while it's on a pussy)
            var mouthBusy = TakingIn(2) && !plugin.LickingNow();
            if(DpsSection(5, "口交###dpsblowjob", mouthBusy)) {
                ImGui.Indent();
                // (the head bobbing on it by itself: how fast, from how far in to how far)
                changed |= ImGui.Checkbox("头部摆动##oralbob", ref config.OralBob);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("你的头部自行前后摆动——在阴茎上。你的设置：配对对象看到的头部摆动跟你设定的一致。");
                if(!config.OralBob) ImGui.BeginDisabled();
                ImGui.SameLine(130 * Scale);
                ImGui.SetNextItemWidth(160 * Scale);
                var bobSpeed = Math.Clamp(config.OralBobSpeed, 10f, 120f);
                if(ImGui.SliderFloat("##oralbobspeed", ref bobSpeed, 10f, 120f, "%.0f 次/分")) { config.OralBobSpeed = Math.Clamp(bobSpeed, 10f, 120f); changed = true; }
                changed |= plugin.ResetIcon("OralBobSpeed");
                var bobFrom = config.OralBobFrom * 100f;
                var bobTo = config.OralBobTo * 100f;
                ImGui.SetCursorPosX(130 * Scale);
                ImGui.SetNextItemWidth(78 * Scale);
                if(ImGui.SliderFloat("##oralbobfrom", ref bobFrom, 2f, 95f, "%.0f%%")) { config.OralBobFrom = Math.Clamp(bobFrom / 100f, 0.02f, 0.93f); if(config.OralBobTo < config.OralBobFrom + 0.02f) config.OralBobTo = MathF.Min(config.OralBobFrom + 0.02f, 0.95f); changed = true; }
                ImGui.SameLine(0, 4 * Scale);
                ImGui.SetNextItemWidth(78 * Scale);
                if(ImGui.SliderFloat("深度##oralbobto", ref bobTo, 2f, 95f, "%.0f%%")) { config.OralBobTo = Math.Clamp(bobTo / 100f, 0.04f, 0.95f); if(config.OralBobFrom > config.OralBobTo - 0.02f) config.OralBobFrom = MathF.Max(config.OralBobTo - 0.02f, 0.02f); changed = true; }
                changed |= plugin.ResetIcon("OralBobFrom", "OralBobTo");
                if(!config.OralBob) ImGui.EndDisabled();
                // (the mouth: the face goes with it)
                changed |= ImGui.Checkbox("嘴张开##mouthopens", ref config.MouthOpens);
                ImGui.SameLine(130 * Scale);
                ImGui.SetNextItemWidth(160 * Scale);
                // (how wide: 100% as the shape was made - kept as the jaw's degrees, 18 to the 100%)
                var openPercent = Math.Clamp(config.MouthJaw / 18f, 0.25f, 2f) * 100f;
                if(ImGui.SliderFloat("##mouthjaw", ref openPercent, 25f, 200f, "%.0f%%")) { config.MouthJaw = Math.Clamp(openPercent / 100f, 0.25f, 2f) * 18f; changed = true; }
                changed |= plugin.ResetIcon("MouthJaw");
                changed |= ImGui.Checkbox("喉咙隆起##throaton", ref config.ThroatOn);
                ImGui.SameLine(130 * Scale);
                ImGui.SetNextItemWidth(160 * Scale);
                var throatPercent = config.ThroatStrength * 100f;
                if(ImGui.SliderFloat("##throatstrength", ref throatPercent, 0f, 300f, "%.0f%%")) { config.ThroatStrength = Math.Clamp(throatPercent / 100f, 0f, 3f); changed = true; }
                changed |= plugin.ResetIcon("ThroatStrength");
                // (the throat: from how deep in it starts, to how deep it's all the way - its own, not the belly's)
                var throatFrom = config.ThroatDepthFrom * 100f;
                var throatTo = config.ThroatDepthTo * 100f;
                ImGui.SetCursorPosX(130 * Scale);
                ImGui.SetNextItemWidth(78 * Scale);
                if(ImGui.SliderFloat("##throatfrom", ref throatFrom, 0f, ThroatDeepest * 100f, "%.0f cm")) { config.ThroatDepthFrom = Math.Clamp(throatFrom / 100f, 0f, ThroatDeepest); if(config.ThroatDepthTo < config.ThroatDepthFrom + 0.01f) config.ThroatDepthTo = MathF.Min(config.ThroatDepthFrom + 0.01f, ThroatDeepest); changed = true; }
                ImGui.SameLine(0, 4 * Scale);
                ImGui.SetNextItemWidth(78 * Scale);
                if(ImGui.SliderFloat("深度##throatto", ref throatTo, 0f, ThroatDeepest * 100f, "%.0f cm")) { config.ThroatDepthTo = Math.Clamp(throatTo / 100f, 0f, ThroatDeepest); if(config.ThroatDepthFrom > config.ThroatDepthTo - 0.01f) config.ThroatDepthFrom = MathF.Max(config.ThroatDepthTo - 0.01f, 0f); changed = true; }
                changed |= plugin.ResetIcon("ThroatDepthFrom", "ThroatDepthTo");
                ImGui.Unindent();
            }
            // (your mouth on a pussy: the head licks by itself - lit while it's on one)
            // (between the breasts: lit while a shaft's between yours)
            if(DpsSection(16, "乳交###dpstitjob", TakingIn(DpsTits), isNew: true)) {
                ImGui.Indent();
                ImGui.SetNextItemWidth(160 * Scale);
                var titsMove = Math.Clamp(config.TitsMove, 0f, 2f) * 100f;
                if(ImGui.SliderFloat("胸部运动##titsmove", ref titsMove, 0f, 200f, "%.0f%%")) { config.TitsMove = Math.Clamp(titsMove / 100f, 0f, 2f); changed = true; }
                if(ImGui.IsItemClicked(ImGuiMouseButton.Right)) { config.TitsMove = 0.5f; changed = true; }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("你的乳房上下套弄它多远（右键：50%）");
                changed |= plugin.ResetIcon("TitsMove");
                changed |= ImGui.Checkbox("镜像胸部##titsmirror", ref config.TitsMirror);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("一个上升，另一个就下降。");
                changed |= ImGui.Checkbox("蹲下对准柱体##titscrouch", ref config.TitsCrouch);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("开始时你会蹲下，让胸部正对柱体。\n按住蹲下键并滚动可调整。");
                ImGui.SetNextItemWidth(160 * Scale);
                var titsBob = Math.Clamp(config.TitsBob, 0f, 3f) * 100f;
                if(ImGui.SliderFloat("身体起伏##titsbob", ref titsBob, 0f, 300f, "%.0f%%")) { config.TitsBob = Math.Clamp(titsBob / 100f, 0f, 3f); changed = true; }
                if(ImGui.IsItemClicked(ImGuiMouseButton.Right)) { config.TitsBob = 0.25f; changed = true; }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("你的身体随之起伏多少（右键：25%）");
                changed |= plugin.ResetIcon("TitsBob");
                ImGui.SetNextItemWidth(160 * Scale);
                var titsDepth = Math.Clamp(config.TitsDepth, -0.1f, 0.04f) * 100f;
                if(ImGui.SliderFloat("深度##titsdepth", ref titsDepth, -10f, 4f, "%.1f cm")) { config.TitsDepth = Math.Clamp(titsDepth / 100f, -0.1f, 0.04f); changed = true; }
                if(ImGui.IsItemClicked(ImGuiMouseButton.Right)) { config.TitsDepth = 0f; changed = true; }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("夹在中间有多深：越大越贴近你的胸口（右键：0）");
                changed |= plugin.ResetIcon("TitsDepth");
                ImGui.Unindent();
            }
            if(DpsSection(15, "舔舐（私处、舔肛）###dpslicking", plugin.LickingNow(), isNew: true)) {
                ImGui.Indent();
                changed |= ImGui.Checkbox("舔舐##orallick", ref config.OralLick);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("你的头部自行上下舔舐私处（不显示阴茎）。");
                if(!config.OralLick) ImGui.BeginDisabled();
                ImGui.SameLine(130 * Scale);
                ImGui.SetNextItemWidth(160 * Scale);
                var lickSpeed = Math.Clamp(config.OralLickSpeed, 10f, 150f);
                if(ImGui.SliderFloat("##orallickspeed", ref lickSpeed, 10f, 150f, "%.0f 次/分")) { config.OralLickSpeed = Math.Clamp(lickSpeed, 10f, 150f); changed = true; }
                changed |= plugin.ResetIcon("OralLickSpeed");
                // (each lick this long: kept in m - the lips sweep half of it, the head nodding)
                ImGui.SetCursorPosX(130 * Scale);
                ImGui.SetNextItemWidth(160 * Scale);
                var lickLength = Math.Clamp(config.OralLickLength, 0.01f, 0.1f) * 100f;
                if(ImGui.SliderFloat("长度##orallicklength", ref lickLength, 1f, 10f, "%.0f cm")) { config.OralLickLength = Math.Clamp(lickLength / 100f, 0.01f, 0.1f); changed = true; }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("每次舔舐的时长。头部点头、身体轻晃，所以嘴唇会在阴蒂上上下移动这值的四分之一。");
                changed |= plugin.ResetIcon("OralLickLength");
                changed |= ImGui.Checkbox("伸出舌头##oraltongue", ref config.OralTongue);
                ImGui.SameLine(130 * Scale);
                ImGui.SetNextItemWidth(160 * Scale);
                var lickPercent = Math.Clamp(config.OralLickVolume, 0f, 2f) * 100f;
                if(ImGui.SliderFloat("舔舐音效##orallickvolume", ref lickPercent, 0f, 200f, "%.0f%%")) { config.OralLickVolume = Math.Clamp(lickPercent / 100f, 0f, 2f); changed = true; }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("舔舐的音量。越高越响，越低越轻。");
                changed |= plugin.ResetIcon("OralLickVolume");
                if(!config.OralLick) ImGui.EndDisabled();
                // (how close the mouth gets - each its own: a pussy, a rimjob; whether it licks by itself or not)
                ImGui.SetCursorPosX(130 * Scale);
                ImGui.SetNextItemWidth(160 * Scale);
                var gapFront = Math.Clamp(config.OralLickGap, -20f, 20f);
                if(ImGui.SliderFloat("距离，私处##orallickgap", ref gapFront, -20f, 20f, "%.1f cm")) { config.OralLickGap = Math.Clamp(gapFront, -20f, 20f); changed = true; }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("你的嘴离她私处更远，或（低于 0）贴得更近。右键：回到 0。");
                if(ImGui.IsItemClicked(ImGuiMouseButton.Right)) { config.OralLickGap = 0f; changed = true; }
                changed |= plugin.ResetIcon("OralLickGap");
                ImGui.SetCursorPosX(130 * Scale);
                ImGui.SetNextItemWidth(160 * Scale);
                var gapBehind = Math.Clamp(config.OralRimGap, -20f, 20f);
                if(ImGui.SliderFloat("距离，肛门##oralrimgap", ref gapBehind, -20f, 20f, "%.1f cm")) { config.OralRimGap = Math.Clamp(gapBehind, -20f, 20f); changed = true; }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("舔肛时你的嘴离他们肛门更远，或（低于 0）贴得更近。右键：回到 0。");
                if(ImGui.IsItemClicked(ImGuiMouseButton.Right)) { config.OralRimGap = 0f; changed = true; }
                changed |= plugin.ResetIcon("OralRimGap");
                ImGui.Unindent();
            }
            // (the butthole, the pussy: they open round it - each lit while something's in it)
            changed |= HoleHeader(6, "臀部###dpsbutthole", 1, ref config.ButtholeOpens, ref config.ButtholeStrength, ref config.ButtholeGapes, config);
            changed |= HoleHeader(7, "私处###dpspussy", 0, ref config.PussyOpens, ref config.PussyStrength, ref config.PussyGapes, null);
            if(DpsSection(8, "面部表情###dpsfaces", takingLow || givingLow || plugin.GivingIn(2) || givingHand || titsBusy)) {
                ImGui.Indent();
                changed |= plugin.DrawFaces();
                ImGui.Unindent();
            }
            if(DpsSection(10, "结（实验性）###dpsknot", takingLow)) {
                ImGui.Indent();
                changed |= plugin.DrawKnot();
                ImGui.Unindent();
            }
            if(DpsSection(14, "高潮###dpsclimax", plugin.ClimaxOn, isNew: true)) {
                ImGui.Indent();
                changed |= ImGui.Checkbox("启用高潮 UI##climaxui", ref config.ClimaxUi);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("心形按钮：射精、设置、清理、推出——滚轮上还有 DPS 速度。");
                ImGui.SameLine();
                changed |= ImGui.Checkbox("随界面隐藏##heartuihide", ref plugin.mainConfig.HeartHideWithUi);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("随游戏自带界面一起隐藏。关闭：它保持显示。");
                if(!config.ClimaxUi) ImGui.BeginDisabled();
                ImGui.SetNextItemWidth(220 * Scale);
                var heartSize = (int)MathF.Round(config.HeartScale * 100f);
                if(ImGui.SliderInt("高潮 UI 大小##climaxui", ref heartSize, 50, 200, "%d%%")) { config.HeartScale = Math.Clamp(heartSize / 100f, 0.5f, 2f); changed = true; }
                changed |= plugin.ResetIcon("HeartScale");
                ImGui.SetNextItemWidth(220 * Scale);
                var heartOpacity = (int)MathF.Round(config.HeartOpacity * 100f);
                if(ImGui.SliderInt("高潮 UI 不透明度##climaxui", ref heartOpacity, 10, 100, "%d%%")) { config.HeartOpacity = Math.Clamp(heartOpacity / 100f, 0.1f, 1f); changed = true; }
                changed |= plugin.ResetIcon("HeartOpacity");
                if(!config.ClimaxUi) ImGui.EndDisabled();
                ImGui.Unindent();
            }
            if(DpsSection(12, "射精###dpscum", plugin.DripTestBusy || plugin.ClimaxOn || takingLow || givingLow || givingHand || plugin.GivingIn(2) || titsBusy, isNew: true)) {   // (lit: your holes used, yours stroked or sucked - not while you stroke or suck someone)
                ImGui.Indent();
                changed |= CumSettings(config);
                ImGui.Unindent();
            }
            if(DpsSection(13, "阴茎###dpspenis", plugin.ClimaxOn, isNew: true)) {
                ImGui.Indent();
                changed |= PenisSettings(config);
                ImGui.Unindent();
            }
            if(DpsSection(11, "垂荡四肢###dpsdangle", false)) {
                ImGui.Indent();
                changed |= ImGui.Checkbox("永久垂挂##dpspermadangle", ref config.PermaDangle);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("你的松垂肢体保持开启：STOP ALL 和 /slappy stop 不会关闭它们。");
                changed |= plugin.DrawDangleParts(110f);
                ImGui.Unindent();
            }
            if(dpsResetDone) { dpsResetDone = false; changed = true; }
            return changed;
        }

        // (the DPS window's settings as a list on the left and the one picked on the right: just that one's settings drawn,
        // no bars - and each one's "in use" kept for the list)
        internal int dpsDetail = -1;
        internal static readonly string[] DpsSectionNames = { "手部", "", "撞击音效", "晃动", "隆起", "口交", "臀部", "私处", "面部", "呻吟", "结", "垂肢体", "射精", "阴茎", "高潮", "Licking" };
        internal readonly bool[] dpsSectionLit = new bool[18];
        internal bool dpsResetDone;   // (a dropdown's Reset clicked: saved like any change)
        internal static readonly Vector4 SoundLit = new(1f, 0.55f, 0.82f, 1f);

        /// <summary>A dropdown inside a section - its name lit while it's in use.</summary>
        private static bool LitTreeNode(string label, bool lit) {
            if(lit) ImGui.PushStyleColor(ImGuiCol.Text, SoundLit);
            var open = ImGui.TreeNode(label);
            if(lit) ImGui.PopStyleColor();
            return open;
        }

        /// <summary>One of the DPS settings' sections: its bar (lit while in use) - or, the window showing one at a time,
        /// whether it's the one picked.</summary>
        internal bool DpsSection(int index, string label, bool lit, Vector4? litColour = null, bool isNew = false) {
            if(index is >= 0 and < 18) dpsSectionLit[index] = lit;
            if(dpsDetail >= 0) return index == dpsDetail;
            var colour = litColour ?? new Vector4(0.75f, 0.25f, 0.55f, 0.85f);
            if(lit) {
                ImGui.PushStyleColor(ImGuiCol.Header, colour);
                ImGui.PushStyleColor(ImGuiCol.HeaderHovered, colour * new Vector4(1.12f, 1.12f, 1.12f, 1f));
            }
            var open = ImGui.CollapsingHeader(label, ImGuiTreeNodeFlags.AllowItemOverlap);   // (Reset over its bar: clicked, not the bar)
            if(lit) ImGui.PopStyleColor(2);
            var barMin = ImGui.GetItemRectMin();
            var barMax = ImGui.GetItemRectMax();
            // (new: a yellow "NEW!" at the bar's far right)
            if(isNew) {
                const string tag = "NEW!";
                var min = ImGui.GetItemRectMin();
                var max = ImGui.GetItemRectMax();
                var size = ImGui.CalcTextSize(tag);
                ImGui.GetWindowDrawList().AddText(new Vector2(max.X - size.X - ImGui.GetStyle().FramePadding.X * 2, min.Y + (max.Y - min.Y - size.Y) / 2), 0xFF33DDFF, tag);
            }
            // (open: Reset at the bar's far right - everything in it back to as it comes)
            if(open && plugin.DpsSectionHasReset(index)) {
                var back = ImGui.GetCursorScreenPos();
                var same = plugin.DpsSectionIsDefault(index);
                const string word = "重置";
                var h = barMax.Y - barMin.Y - 4 * Scale;
                var w = ImGui.CalcTextSize(word).X + 20 * Scale;
                var right = barMax.X - (isNew ? ImGui.CalcTextSize("NEW!").X + ImGui.GetStyle().FramePadding.X * 3 : ImGui.GetStyle().FramePadding.X);
                ImGui.SetCursorScreenPos(new Vector2(right - w, barMin.Y + 2 * Scale));
                ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, h / 2);
                ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(10 * Scale, 0));
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0f, 0f, 0f, 0.35f));
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.85f, 0.3f, 0.6f, 0.9f));
                ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.95f, 0.4f, 0.7f, 1f));
                ImGui.BeginDisabled(same);
                if(ImGui.Button($"{word}##dpsreset{index}", new Vector2(w, h))) { plugin.DpsSectionReset(index); dpsResetDone = true; }
                ImGui.EndDisabled();
                if(ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip(same ? "这里的所有项都是默认值" : "把这里的所有项恢复为默认值");
                ImGui.PopStyleColor(3);
                ImGui.PopStyleVar(2);
                ImGui.SetCursorScreenPos(back);
            }
            return open;
        }

        private Vector3? cumColourEdit;   // (the colour being picked - put on once it's let go of: each new colour is a new model)

        /// <summary>The Cum dropdown: its colour, glow, how solid, how thick - and the test, dripping out of a spot.</summary>
        private bool CumSettings(Settings config) {
            var changed = false;
            changed |= ImGui.Checkbox("射精##cumon", ref plugin.mainConfig.CumOn);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("关闭：完全不显示液体——你的或任何人的。仅在你的屏幕上。");
            ImGui.BeginDisabled(!plugin.mainConfig.CumOn);
            var colour = cumColourEdit ?? config.CumColor;
            ImGui.SetNextItemWidth(220 * Scale);
            if(ImGui.ColorEdit3("颜色##cum", ref colour, ImGuiColorEditFlags.NoInputs)) cumColourEdit = colour;
            if(cumColourEdit is { } picked && !ImGui.IsItemActive() && !ImGui.IsPopupOpen("##cumpicker", ImGuiPopupFlags.AnyPopupId)) {
                config.CumColor = picked;
                cumColourEdit = null;
                changed = true;
                changed |= plugin.ResetIcon("CumColor");
            }
            // (ropes only, or droplets with them)
            ImGui.SetNextItemWidth(220 * Scale);
            var style = config.CumDroplets ? 1 : 0;
            if(ImGui.Combo("样式##cum", ref style, CumStyleNames, CumStyleNames.Length)) { config.CumDroplets = style == 1; changed = true; }
            changed |= plugin.ResetIcon("CumDroplets");
            ImGui.SetNextItemWidth(220 * Scale);
            var shape = config.CumSplats ? 1 : 0;
            if(ImGui.Combo("形状##cum", ref shape, CumShapeNames, CumShapeNames.Length)) { config.CumSplats = shape == 1; changed = true; }
            changed |= plugin.ResetIcon("CumSplats");
            ImGui.SetNextItemWidth(220 * Scale);
            var thick = (int)MathF.Round(config.CumThickness * 100f);
            if(ImGui.SliderInt("浓稠度##cum", ref thick, 40, 200, "%d%%")) { config.CumThickness = Math.Clamp(thick / 100f, 0.4f, 2f); changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("滴落与滴液的多少。");
            changed |= plugin.ResetIcon("CumThickness");
            // (each rope's thickness: somewhere between the two - on top of the thickness)
            var thin = (int)MathF.Round(config.CumRopeThickMin * 100f);
            var fat = (int)MathF.Round(config.CumRopeThickMax * 100f);
            ImGui.SetNextItemWidth(100 * Scale);
            if(ImGui.SliderInt("##cumropethin", ref thin, 30, 100, "%d%%")) { config.CumRopeThickMin = Math.Clamp(thin / 100f, 0.3f, 1f); if(config.CumRopeThickMax < config.CumRopeThickMin) config.CumRopeThickMax = config.CumRopeThickMin; changed = true; }
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("到");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(100 * Scale);
            if(ImGui.SliderInt("绳索粗细##cum", ref fat, 30, 100, "%d%%")) { config.CumRopeThickMax = Math.Clamp(fat / 100f, 0.3f, 1f); if(config.CumRopeThickMin > config.CumRopeThickMax) config.CumRopeThickMin = config.CumRopeThickMax; changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("每根绳的粗细取这两者之间。");
            changed |= plugin.ResetIcon("CumRopeThickMin", "CumRopeThickMax");
            ImGui.SetNextItemWidth(220 * Scale);
            var amountPercent = (int)MathF.Round(config.CumAmount * 100f);
            if(ImGui.SliderInt("量##cum", ref amountPercent, 25, 300, "%d%%")) { config.CumAmount = Math.Clamp(amountPercent / 100f, 0.25f, 3f); changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("射出的量。");
            changed |= plugin.ResetIcon("CumAmount");
            // (how far: each throb somewhere between the two)
            var near = (int)MathF.Round(config.CumDistanceMin * 100f);
            var far = (int)MathF.Round(config.CumDistanceMax * 100f);
            ImGui.SetNextItemWidth(100 * Scale);
            if(ImGui.SliderInt("##cumnear", ref near, 10, 150, "%d%%")) { config.CumDistanceMin = Math.Clamp(near / 100f, 0.1f, 1.5f); if(config.CumDistanceMax < config.CumDistanceMin) config.CumDistanceMax = config.CumDistanceMin; changed = true; }
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("到");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(100 * Scale);
            if(ImGui.SliderInt("距离##cum", ref far, 10, 150, "%d%%")) { config.CumDistanceMax = Math.Clamp(far / 100f, 0.1f, 1.5f); if(config.CumDistanceMin > config.CumDistanceMax) config.CumDistanceMin = config.CumDistanceMax; changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("射出的距离。");
            changed |= plugin.ResetIcon("CumDistanceMin", "CumDistanceMax");
            ImGui.SetNextItemWidth(220 * Scale);
            var spreadPercent = (int)MathF.Round(config.CumSpread * 100f);
            if(ImGui.SliderInt("扩散##cum", ref spreadPercent, 0, 100, "%d%%")) { config.CumSpread = Math.Clamp(spreadPercent / 100f, 0f, 1f); changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("射出的分散程度——每一道各自取向，液丝蜿蜒。");
            changed |= plugin.ResetIcon("CumSpread");
            if(ImGui.Checkbox("射在里面时眼睛会有反应##cum", ref config.CumEyeClose)) changed = true;
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("落在眼睛上或旁边会闭上那只眼。");
            ImGui.SameLine();
            ImGui.BeginDisabled(plugin.KeptCount == 0);
            if(ImGui.Button("清理##cum")) plugin.CleanUpCum();
            ImGui.EndDisabled();
            ImGui.EndDisabled();
            return changed;
        }

        private static readonly string[] CumStyleNames = { "成股", "成股+滴液" };
        private static readonly string[] CumShapeNames = { "平滑", "飞溅" };

        /// <summary>The Penis dropdown: whether you shoot taking it - and the tip's opening, where the shots come from.</summary>
        private bool PenisSettings(Settings config) {
            var changed = false;
            changed |= ImGui.Checkbox("动态阴茎##penisrests", ref config.PenisRests);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("放着不管会变软，被触碰会变硬。");
            changed |= ImGui.Checkbox("永久疲软##penispermasoft", ref config.PenisPermaSoft);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("始终保持疲软 —— 无论被触碰、被使用、发生什么。");
            changed |= ImGui.Checkbox("阴茎物理##penisphysicson", ref config.PenisPhysicsOn);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("随你移动而摆动弹跳——硬时幅度小，软时更大。");
            // (which one you wear - read off your body, looked at again now: only its opening shown)
            // (an actor's settings shown: its body's, not yours)
            var theirs = plugin.EditingAnActor;
            var whose = theirs ? plugin.HoleActor : SelfActor()?.Address ?? 0;
            var mode = whose != 0 ? plugin.PenisModeOf(whose) : PenisNone;
            if(whose != 0) plugin.RequestSkin(whose);
            ImGui.TextUnformatted(theirs
                ? mode switch { PenisErect => "它装着勃起的阴茎。", PenisFlaccid => "它装着疲软的阴茎。", _ => "它没有阴茎 —— 承受时不会射出。" }
                : mode switch { PenisErect => "你佩戴的是勃起阴茎。", PenisFlaccid => "你佩戴的是疲软阴茎。", _ => "未佩戴阴茎——承受时不会射。" });
            if(mode == PenisNone) return false;
            if(mode == PenisErect) {
                changed |= ImGui.Checkbox("射后变软经过##penissoftens", ref config.PenisSoftens);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("持续抚摸时只会半软——之后 10-20 秒又会变硬。 /slappy soft | hard | penis 0-100 可自行设定。");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(90 * Scale);
                var cums = config.PenisSoftAfterCums;
                if(ImGui.InputInt("##penissoftcums", ref cums)) { config.PenisSoftAfterCums = Math.Clamp(cums, 1, 10); changed = true; }
                changed |= plugin.ResetIcon("PenisSoftAfterCums");
                ImGui.SameLine();
                ImGui.TextUnformatted(config.PenisSoftAfterCums == 1 ? "time" : "次");
                if(config.PenisRests) {
                    ImGui.SetNextItemWidth(220 * Scale);
                    changed |= ImGui.SliderFloat("保持硬挺##penisstays", ref config.PenisStaysHard, 0.5f, 30f, "%.1f minutes");
                    if(ImGui.IsItemHovered()) ImGui.SetTooltip("放着这么久无人理会，它开始变软。触碰、抚摸或拍打会让它重新变硬。");
                    changed |= plugin.ResetIcon("PenisStaysHard");
                }
                ImGui.TextDisabled("软：");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("朝腹部##penisup", ref config.PenisSwingUp, 0f, 180f, "%.0f\u00b0");
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("在硬挺朝向的基础上，可向上朝身体偏多少——站立或躺下时。");
                changed |= plugin.ResetIcon("PenisSwingUp");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("朝腿部##penisdown", ref config.PenisSwingDown, 0f, 180f, "%.0f\u00b0");
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("在硬挺朝向的基础上，可向下朝腿部偏多少。");
                changed |= plugin.ResetIcon("PenisSwingDown");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("左 / 右##penisside", ref config.PenisSwingSides, 0f, 180f, "%.0f\u00b0");
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("它可向你左右偏移多远，偏离硬起时的方向。");
                changed |= plugin.ResetIcon("PenisSwingSides");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("偏移 外 / 内##penissoftout", ref config.PenisSoftOut, -5f, 5f, "%.2f cm");
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("疲软：让它向外离开身体（+）或向内（-）。Ctrl+点击 可输入数值。");
                changed |= plugin.ResetIcon("PenisSoftOut");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("偏移 上 / 下##penissoftup", ref config.PenisSoftUp, -5f, 5f, "%.2f cm");
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("疲软：让它向上（+）或向下（-）。Ctrl+点击 可输入数值。");
                changed |= plugin.ResetIcon("PenisSoftUp");
            }
            ImGui.Spacing();
            ImGui.TextDisabled("睾丸：");
            changed |= ImGui.Checkbox("睾丸物理##ballphysics", ref config.BallPhysics);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("它们随你移动而摆动，躺下或弯腰时朝地面垂。");
            if(config.BallPhysics) {
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("下垂##balldroop", ref config.BallDroop, 0f, 100f, "%.0f%%");
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("躺下或弯腰时朝地面垂多少。");
                changed |= plugin.ResetIcon("BallDroop");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("下垂极限##balldroopmost", ref config.BallDroopMost, 0f, 120f, "%.0f\u00b0");
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("偏离正常垂位的最远距离。");
                changed |= plugin.ResetIcon("BallDroopMost");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("软时垂得更低##balllower", ref config.BallLower, 0f, 3f, "%.1f cm");
                changed |= plugin.ResetIcon("BallLower");
            }
            changed |= ImGui.Checkbox("射后收缩##ballsshrink", ref config.BallsShrink);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("3 分钟后恢复正常。");
            ImGui.Spacing();
            if(!ImGui.TreeNode(mode == PenisFlaccid ? "尖端开口（疲软）###penistip" : "尖端开口（勃起）###penistip")) return changed;
            plugin.penisSettingsSeenAt = Environment.TickCount64;   // (its marker: only while this is open)
            // (the very end: clicked on your model - where drips come out)
            var tipSet = mode == PenisFlaccid ? config.PenisTipSetF : config.PenisTipSet;
            // (an actor's settings shown: picked on the actor, into its own)
            if(ImGui.Button(plugin.penisTipPicking ? (theirs ? "点击角色上的尖端……##picktip" : "点击你角色上的尖端……##picktip") : tipSet ? "重新选取尖端##picktip" : "选取尖端##picktip")) {
                plugin.penisTipPicking = !plugin.penisTipPicking;
                plugin.penisTipFor = theirs ? plugin.HoleActor : 0;
            }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip(theirs ? "点击该角色阴茎的最末端：滴液会从那里流出（蓝点）。" : "点击你角色阴茎的最末端：滴液从那里出来（蓝点）。");
            ImGui.SameLine();
            if(mode == PenisFlaccid) { if(tipSet && ImGui.Button("清除##cleartip")) { config.PenisTipSetF = false; changed = true; } }
            else if(ImGui.Button("默认##cleartip")) { config.PenisTip = Settings.DefaultPenisTip; config.PenisTipSet = true; changed = true; }
            ImGui.TextDisabled("射后滴液，从尖端移开（蓝点）：");
            ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("沿柱方向##driptip", ref config.DripTipAlong, -5f, 5f, "%.1f cm");
            changed |= plugin.ResetIcon("DripTipAlong");
            ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("下 / 上##driptip", ref config.DripTipUp, -3f, 3f, "%.1f cm");
            changed |= plugin.ResetIcon("DripTipUp");
            ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("左 / 右##driptip", ref config.DripTipSide, -3f, 3f, "%.1f cm");
            changed |= plugin.ResetIcon("DripTipSide");
            if(ImGui.Button("重置##driptip")) { config.DripTipAlong = 1.5f; config.DripTipUp = -0.8f; config.DripTipSide = -0.2f; changed = true; }
            ImGui.Separator();
            ImGui.TextDisabled("射出位置（粉点）：");
            changed |= ImGui.Checkbox("显示##cumtip", ref config.CumShowTip);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("射出位置的粉点——带一条指示方向的线。仅在此窗口打开时显示。");
            if(mode == PenisFlaccid) {
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("沿柱方向##cumtipf", ref config.CumTipAlongF, -5f, 5f, "%.1f cm");
                changed |= plugin.ResetIcon("CumTipAlongF");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("下 / 上##cumtipf", ref config.CumTipUpF, -3f, 3f, "%.1f cm");
                changed |= plugin.ResetIcon("CumTipUpF");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("左 / 右##cumtipf", ref config.CumTipSideF, -3f, 3f, "%.1f cm");
                changed |= plugin.ResetIcon("CumTipSideF");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("瞄准 下 / 上##cumtipf", ref config.CumTipPitchF, -180f, 180f, "%.0f\u00b0");
                changed |= plugin.ResetIcon("CumTipPitchF");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("瞄准 左 / 右##cumtipf", ref config.CumTipYawF, -180f, 180f, "%.0f\u00b0");
                changed |= plugin.ResetIcon("CumTipYawF");
                if(ImGui.Button("重置##cumtipf")) { config.CumTipAlongF = config.CumTipUpF = config.CumTipSideF = config.CumTipPitchF = config.CumTipYawF = 0; changed = true; }
            } else {
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("沿柱方向##cumtip", ref config.CumTipAlong, -5f, 5f, "%.1f cm");
                changed |= plugin.ResetIcon("CumTipAlong");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("下 / 上##cumtip", ref config.CumTipUp, -3f, 3f, "%.1f cm");
                changed |= plugin.ResetIcon("CumTipUp");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("左 / 右##cumtip", ref config.CumTipSide, -3f, 3f, "%.1f cm");
                changed |= plugin.ResetIcon("CumTipSide");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("瞄准 下 / 上##cumtip", ref config.CumTipPitch, -180f, 180f, "%.0f\u00b0");
                changed |= plugin.ResetIcon("CumTipPitch");
                ImGui.SetNextItemWidth(220 * Scale); changed |= ImGui.SliderFloat("瞄准 左 / 右##cumtip", ref config.CumTipYaw, -180f, 180f, "%.0f\u00b0");
                changed |= plugin.ResetIcon("CumTipYaw");
                if(ImGui.Button("重置##cumtip")) { config.CumTipAlong = config.CumTipSide = config.CumTipPitch = config.CumTipYaw = 0; config.CumTipUp = 0.5f; changed = true; }
            }
            ImGui.TreePop();
            return changed;
        }

        /// <summary>A dropdown, lit while what it's about is going on.</summary>
        private static bool LitHeader(string label, bool lit) {
            if(lit) {
                ImGui.PushStyleColor(ImGuiCol.Header, new Vector4(0.75f, 0.25f, 0.55f, 0.85f));
                ImGui.PushStyleColor(ImGuiCol.HeaderHovered, new Vector4(0.85f, 0.32f, 0.63f, 0.9f));
            }
            var open = ImGui.CollapsingHeader(label);
            if(lit) ImGui.PopStyleColor(2);
            return open;
        }

        /// <summary>A spot's own dropdown: whether it opens round it, and how much - lit while something's in it.</summary>
        private bool HoleHeader(int section, string label, int which, ref bool opens, ref float strength, ref bool gapes, Settings? belly) {
            var changed = false;
            if(!DpsSection(section, label, TakingIn(which))) return false;
            ImGui.Indent();
            changed |= ImGui.Checkbox($"张开##holeopens{which}", ref opens);
            ImGui.SameLine(130 * Scale);
            ImGui.SetNextItemWidth(160 * Scale);
            var percent = Math.Clamp(strength, 0f, 2f) * 100f;
            if(ImGui.SliderFloat($"##holestrength{which}", ref percent, 0f, 200f, "%.0f%%")) { strength = Math.Clamp(percent / 100f, 0f, 2f); changed = true; }
            changed |= plugin.ResetIcon(which == 1 ? "ButtholeStrength" : "PussyStrength");
            changed |= ImGui.Checkbox($"贴合其中的东西##holesfit{which}", ref plugin.mainConfig.HolesFit);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("张开的宽度与粗细一致。");
            changed |= ImGui.Checkbox($"撑开后保持张开##holegapes{which}", ref gapes);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("在里面高潮之后，或使用超过 2 分钟。");
            if(belly != null) {
                changed |= ImGui.Checkbox("腹部隆起##bellyfills", ref belly.BellyFills);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("每次在里面高潮都会胀大。推出可排空。");
            }
            ImGui.Unindent();
            return changed;
        }

        /// <summary>The DPS configurations: DPS itself, your spots (and their markers), the test prop.</summary>
        internal bool DpsConfig(Settings config) {
            var changed = false;
            ImGui.Spacing();
            if(SelfLalafell) {
                // (none of it for a Lalafell: nothing to set up, nothing shown)
                plugin.dpsPicking = -1;
                plugin.dpsPropOn = false;
                ImGui.TextDisabled("拉拉肥无法使用动态互动系统。");
                return false;
            }
            // (DPS itself: on or off in Settings, General - your spots shown on you whenever one's open here)
            ImGui.Spacing();
            var width = 160 * Scale;
            var collapse = collapseSpots;
            collapseSpots = false;
            foreach(var i in DpsOrder) {
                var name = i switch { 0 => "私处", 1 => "臀部", _ => "口部" };
                if(collapse) ImGui.SetNextItemOpen(false);   // (closed whenever the window's opened)
                var lit = TakingIn(i);   // (yours in use: lit)
                if(lit) {
                    ImGui.PushStyleColor(ImGuiCol.Header, new Vector4(0.75f, 0.25f, 0.55f, 0.85f));
                    ImGui.PushStyleColor(ImGuiCol.HeaderHovered, new Vector4(0.85f, 0.32f, 0.63f, 0.9f));
                }
                var spotOpen = ImGui.CollapsingHeader($"{name}###dpshole{i}");
                if(lit) ImGui.PopStyleColor(2);
                if(!spotOpen) continue;
                plugin.dpsShowMask |= 1 << i;   // (open: its points are shown on you)
                var hole = plugin.MyHole(i);
                ImGui.Indent();
                var picking = plugin.dpsPicking == i;
                if(ImGui.Button(picking ? $"在自己身上点它……（Esc）###dpsset{i}" : $"点一下它的位置###dpsset{i}", new Vector2(190 * Scale, 0)))
                { plugin.dpsPicking = picking ? -1 : i; plugin.dpsPickActor = plugin.HoleActor; plugin.dpsPickSettings = config; }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip(Client.IsGPosing || plugin.EditingAnActor ? $"然后在角色上点击 {DpsNames[i]}：其起点就设在那里。" : $"然后在你自己的角色身上点一下你的 {DpsNames[i]}：起点会放在那里。");
                ImGui.SameLine();
                if(ImGui.Button($"清除##dpsclear{i}")) { config.DpsHoles![i] = DpsDefault(i); hole = config.DpsHoles[i]; changed = true; }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("恢复初始设置。");

                // the start: the opening
                ImGui.TextColored(new Vector4(0.8f, 0.8f, 0.8f, 1f), "起点（开口处）");
                ImGui.SetNextItemWidth(width);
                var centimetres = hole.InOut * 100;
                if(ImGui.SliderFloat($"进出##dps{i}", ref centimetres, -5f, 5f, "%.1f cm")) { hole.InOut = centimetres / 100; changed = true; }
                // (the start moved a little: left / right, up / down, forward / back)
                var start = hole.StartBy * 100;
                ImGui.SetNextItemWidth(width);
                if(ImGui.SliderFloat($"左 / 右##dpsstart{i}", ref start.X, -5f, 5f, "%.1f cm")) { hole.StartBy = start / 100; changed = true; }
                ImGui.SetNextItemWidth(width);
                if(ImGui.SliderFloat($"上 / 下##dpsstart{i}", ref start.Y, -5f, 5f, "%.1f cm")) { hole.StartBy = start / 100; changed = true; }
                ImGui.SetNextItemWidth(width);
                if(ImGui.SliderFloat($"前 / 后##dpsstart{i}", ref start.Z, -5f, 5f, "%.1f cm")) { hole.StartBy = start / 100; changed = true; }

                // the middle: as deep as it goes - past it, it's pushed into itself
                ImGui.TextColored(new Vector4(0.8f, 0.8f, 0.8f, 1f), "中部（到底的深度 —— 超过就会顶进自身）");
                ImGui.SetNextItemWidth(width);
                var along = hole.MidAlong * 100;
                if(ImGui.SliderFloat($"末端有多远##dpsmid{i}", ref along, 5f, 95f, "%.0f%%")) { hole.MidAlong = along / 100; changed = true; }
                var off = hole.Mid * 100;
                ImGui.SetNextItemWidth(width);
                if(ImGui.SliderFloat($"左 / 右##dpsmid{i}", ref off.X, -15f, 15f, "%.1f cm")) { hole.Mid = off / 100; changed = true; }
                ImGui.SetNextItemWidth(width);
                if(ImGui.SliderFloat($"上 / 下##dpsmid{i}", ref off.Y, -15f, 15f, "%.1f cm")) { hole.Mid = off / 100; changed = true; }
                ImGui.SetNextItemWidth(width);
                if(ImGui.SliderFloat($"前 / 后##dpsmid{i}", ref off.Z, -15f, 15f, "%.1f cm")) { hole.Mid = off / 100; changed = true; }

                // the end: where inside the body it heads for
                ImGui.TextColored(new Vector4(0.8f, 0.8f, 0.8f, 1f), i == 2 ? "终点（朝向位置 —— 从颈部算起）" : "终点（朝向位置 —— 从脊柱中部算起）");
                var by = hole.Inside * 100;
                ImGui.SetNextItemWidth(width);
                if(ImGui.SliderFloat($"左 / 右##dpsin{i}", ref by.X, -15f, 15f, "%.1f cm")) { hole.Inside = by / 100; changed = true; }
                ImGui.SetNextItemWidth(width);
                if(ImGui.SliderFloat($"上 / 下##dpsin{i}", ref by.Y, -25f, 25f, "%.1f cm")) { hole.Inside = by / 100; changed = true; }
                ImGui.SetNextItemWidth(width);
                if(ImGui.SliderFloat($"前 / 后##dpsin{i}", ref by.Z, -20f, 20f, "%.1f cm")) { hole.Inside = by / 100; changed = true; }
                ImGui.Unindent();
                ImGui.Spacing();
            }
            return changed;
        }

        /// <summary>GPose: givers and receivers picked by hand - any number of givers on a receiver, a giver a receiver too.</summary>
        internal void DpsPose() {
            if(!Client.IsGPosing) { ImGui.TextDisabled("GPose 中在这里指定谁主动、谁被动。"); return; }
            var actors = plugin.DpsPoseActors();
            // (a DPS brought in with someone who has no actor here is listed all the same)
            if(actors.Count < 2 && plugin.dpsPose.Count == 0) { ImGui.TextDisabled("GPose 中需要两个角色。"); return; }
            string NameOfActor(nint a) { foreach(var (address, name) in actors) if(address == a) return name; return "..."; }
            // (as the rest of the DPS window: rounded, the tiles' colours)
            SettingsWindow.DpsComboStyle(true);
            try { DpsPoseBody(actors, NameOfActor); } finally { SettingsWindow.DpsComboStyle(false); }
        }

        private void DpsPoseBody(List<(nint Address, string Name)> actors, Func<nint, string> NameOfActor) {
            // (the room to the right of it: the climax heart, brought up and put away)
            {
                var back = ImGui.GetCursorPos();
                var side = ImGui.GetFrameHeight() * 2 + ImGui.GetStyle().ItemSpacing.Y;
                var rightEdge = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
                if(rightEdge - side > back.X + 330 * Scale) {
                    ImGui.SetCursorPos(new Vector2(rightEdge - side, back.Y));
                    var up = plugin.heartForced;
                    ImGui.PushStyleColor(ImGuiCol.Button, up ? new Vector4(0.86f, 0.36f, 0.63f, 1f) : new Vector4(0.86f, 0.36f, 0.63f, 0.35f));
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.95f, 0.45f, 0.72f, 1f));
                    ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, side / 2);   // (round)
                    ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Vector2.Zero);
                    SharpFonts.PushIcon();
                    var pressed = ImGui.Button($"{Dalamud.Interface.FontAwesomeExtensions.ToIconString(Dalamud.Interface.FontAwesomeIcon.Heart)}##dpsposeheart", new Vector2(side));
                    ImGui.PopFont();
                    ImGui.PopStyleVar(2);
                    ImGui.PopStyleColor(2);
                    if(pressed) plugin.HeartToggle();
                    if(ImGui.IsItemHovered()) ImGui.SetTooltip(up ? "收起高潮爱心" : "显示高潮爱心");
                    ImGui.SetCursorPos(back);
                }
            }
            void Pick(string label, ref nint picked) {
                // (the eye: that one targeted in GPose - to see who's who)
                var known = picked != 0 && NameOfActor(picked) != "...";
                if(!known) ImGui.BeginDisabled();
                SharpFonts.PushIcon();
                var look = ImGui.Button($"{Dalamud.Interface.FontAwesomeExtensions.ToIconString(Dalamud.Interface.FontAwesomeIcon.Eye)}##eye{label}");
                ImGui.PopFont();
                if(!known) ImGui.EndDisabled();
                if(ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip("在 GPose 中选中他们。");
                if(look && known) plugin.DpsPoseTarget(picked);
                ImGui.SameLine();
                ImGui.SetNextItemWidth(190 * Scale);
                if(!ImGui.BeginCombo(label, NameOfActor(picked))) return;
                foreach(var (address, name) in actors) if(ImGui.Selectable($"{name}##{address}", address == picked)) picked = address;
                ImGui.EndCombo();
            }
            Pick("Giver##dpspose", ref poseGiver);
            // (Stop all: to the right of who gives and receives)
            ImGui.SameLine();
            // (what's posed here - not what you have going with a pair out of GPose: that's kept, and goes on after)
            if(SettingsWindow.DpsPill("dpsposestop", "全部停止", new Vector2(ImGui.CalcTextSize("全部停止").X + 20 * Scale, ImGui.GetFrameHeight()), SettingsWindow.Stop)) { plugin.dpsPose.Clear(); plugin.dpsPropOn = false; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("结束这里正在进行的一切。");
            Pick("Receiver##dpspose", ref poseReceiver);
            // (what the giver does with the receiver: a DPS - or one of the other things two of them do)
            poseAction = Math.Clamp(poseAction, 0, PoseActions.Length - 1);
            ImGui.SetNextItemWidth(190 * Scale);
            if(ImGui.BeginCombo("Action##dpspose", PoseActions[poseAction].Label)) {
                ImGui.TextDisabled("DPS");
                for(var i = 0; i < PoseActions.Length; i++) {
                    if(i > 0 && PoseActions[i].Type is >= 2 and <= 5 && PoseActions[i - 1].Type is < 2 or 6) { ImGui.Separator(); ImGui.TextDisabled("Other"); }
                    if(ImGui.Selectable($"{PoseActions[i].Label}##poseaction{i}", i == poseAction)) poseAction = i;
                }
                ImGui.EndCombo();
            }
            var action = PoseActions[poseAction];
            var ok = poseGiver != 0 && poseReceiver != 0 && (poseGiver != poseReceiver || action.Type == 1) && NameOfActor(poseGiver) != "..." && NameOfActor(poseReceiver) != "...";
            if(!ok) ImGui.BeginDisabled();
            if(ImGui.Button("添加##dpspose", new Vector2(90 * Scale, 0))) {
                switch(action.Type) {
                    case 0: plugin.DpsPoseAdd(poseGiver, poseReceiver, action.Hole); break;                      // (the giver's, into the receiver's spot)
                    case 1: plugin.DpsPoseAddHand(poseGiver, poseReceiver, action.Hole, action.Kind); break;      // (the giver's hand, on the receiver)
                    case 2: plugin.SceneCarryAdd(poseGiver, poseReceiver); break;
                    case 3: plugin.GposeHandHold(poseGiver, poseReceiver); break;
                    case 4: plugin.GposeLeashAdd(poseGiver, poseReceiver, false); break;
                    case 5: plugin.GposeLeashAdd(poseGiver, poseReceiver, true); break;
                    case 6: plugin.DpsPoseAddRim(poseGiver, poseReceiver); break;                                 // (the giver's mouth, on the receiver's anus)
                }
            }
            if(!ok) ImGui.EndDisabled();
            if(ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip("DPS: the giver's goes into the receiver's spot - a hand: the giver's hand on the receiver.\nOther: the giver carries the receiver, holds their hand, has them on a leash or as a balloon.\nEach one going is in the rows at the top - ended there, and for a carry or a hand held, which way.");
            ImGui.SameLine();
            if(ImGui.Button("全部清除##dpspose")) plugin.dpsPose.Clear();
            // (added with it on: the giver's put there - turned as the receiver faces, its shaft's bone on the spot's)
            // (the switch, as out of GPose)
            ImGui.SameLine();
            {
                var auto = plugin.mainConfig.AutoAlign;
                var at = ImGui.GetCursorScreenPos();
                var wide = ImGui.CalcTextSize("自动对齐").X + 8 * Scale + 36 * Scale;
                if(SettingsWindow.DpsSwitch("dpsposeautoalign", "自动对齐", ref auto, new Vector2(at.X + 6 * Scale + wide, at.Y + (ImGui.GetFrameHeight() - 18 * Scale) / 2))) { plugin.mainConfig.AutoAlign = auto; plugin.Save(); }
            }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("A pussy or a butthole added: the giver is moved and turned onto it.\nThe align nudge moves it from there.");
            // (every DPS posed here at this speed - under Add, over the list)
            plugin.settingsWindow.DpsSpeedSlider(ImGui.GetContentRegionAvail().X, "这里摆出的每个 DPS 的速度（右键：100%）");
            // (each one going: in the rows at the top of the window - ended there)
        }

        /// <summary>One of your spots in use: something of a pair's in it - or the test prop at it.</summary>
        private bool TakingIn(int which) => plugin.ReceivingIn(which) || (plugin.dpsPropOn && plugin.dpsPropShown == which);

        private int propEditSpot;   // (whose offset the test prop's sliders show)

        /// <summary>The test toy's settings (the DPS window, its Test Toy button on): which spot, how fast, how big, and each
        /// spot's own offset for it.</summary>
        internal bool DpsToySettings(Settings config) {
            var changed = false;
            ImGui.SetNextItemWidth(160 * Scale);
            var into = plugin.dpsPropHole;
            const string none = "逐个位置";
            string[] spotNames = { "私处", "臀部", "口部", "左手", "右手", "双手相握" };
            if(ImGui.BeginCombo("进入##dpsprop", into is >= 0 and <= 5 ? spotNames[into] : none)) {
                if(ImGui.Selectable(none, into < 0)) { plugin.dpsPropHole = -1; changed = true; }
                for(var i = 0; i < spotNames.Length; i++) {
                    if(i == 3) ImGui.Separator();
                    if(ImGui.Selectable(spotNames[i], into == i)) { plugin.dpsPropHole = i; changed = true; }
                }
                ImGui.EndCombo();
            }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("双手：举在你身前，用自己的手抚弄 —— 速度与长度\n在「左手 / 右手」设置里。仅本机可见。");
            if(!plugin.dpsPropOn) return changed;
            var inHands = plugin.dpsPropHole is >= 3 and <= 5;
            ImGui.SetNextItemWidth(220 * Scale);
            if(!inHands) changed |= ImGui.SliderFloat("每分钟次数##dpsprop", ref config.DpsToySpeed, 5f, 150f, "%.0f");
            ImGui.SetNextItemWidth(220 * Scale);
            changed |= ImGui.SliderFloat("缩放##dpsprop", ref config.DpsToySize, 0.5f, 2f, "%.2f");
            // (each spot's own offset for it: the one it's going into now - or the one picked here)
            var spot = inHands ? 3 : plugin.dpsPropHole is >= 0 and <= 2 ? plugin.dpsPropHole : plugin.dpsPropInto >= 0 ? plugin.dpsPropInto : plugin.dpsPropShown is >= 0 and <= 2 ? plugin.dpsPropShown : propEditSpot;
            if(spot is >= 0 and <= 3) propEditSpot = spot;
            if(!inHands && propEditSpot == 3) propEditSpot = 0;
            ImGui.Spacing();
            // (its own dropdown in this one - shut till opened; one id whichever spot, so it stays as it was left)
            var offsetLabel = $"Offset toy for {(propEditSpot switch { 0 => "私处", 1 => "臀部", 2 => "口部", _ => "hands" })}###dpspropoffsetnode";
            if(!ImGui.TreeNodeEx(offsetLabel, ImGuiTreeNodeFlags.SpanAvailWidth)) return changed;
            if(plugin.dpsPropHole < 0) ImGui.TextDisabled("（当前所在的位置）");
            var by = plugin.DpsPropOffset(propEditSpot) * 100f;
            var angles = plugin.DpsPropAngles(propEditSpot);
            var moved = false;
            var reach = propEditSpot == 3 ? 40f : 15f;
            var swing = propEditSpot == 3 ? 180f : 60f;
            ImGui.SetNextItemWidth(220 * Scale); moved |= ImGui.SliderFloat("左 / 右##dpspropx", ref by.X, -reach, reach, "%.1f cm");
            ImGui.SetNextItemWidth(220 * Scale); moved |= ImGui.SliderFloat("下 / 上##dpspropy", ref by.Y, -reach, reach, "%.1f cm");
            ImGui.SetNextItemWidth(220 * Scale); moved |= ImGui.SliderFloat("后 / 前##dpspropz", ref by.Z, -reach, reach, "%.1f cm");
            ImGui.SetNextItemWidth(220 * Scale); moved |= ImGui.SliderFloat("俯仰##dpsproptilt", ref angles.X, -swing, swing, "%.0f 度");
            ImGui.SetNextItemWidth(220 * Scale); moved |= ImGui.SliderFloat("转向##dpspropturn", ref angles.Y, -swing, swing, "%.0f 度");
            ImGui.SetNextItemWidth(220 * Scale); moved |= ImGui.SliderFloat("侧滚##dpsproproll", ref angles.Z, -180f, 180f, "%.0f 度");
            if(ImGui.Button("重置##dpspropoffset")) { by = Vector3.Zero; angles = Vector3.Zero; moved = true; }
            if(moved) { plugin.SetDpsPropOffset(propEditSpot, by / 100f, angles); changed = true; }
            ImGui.TreePop();
            return changed;
        }

        // ---------------------------------------------------------------- Sound

        // ---- walking: how you follow a pair
        private static bool Walking(Settings config) {
            var changed = ImGui.Checkbox("延迟随机跟随", ref config.DelayedFollowing);
            var hovered = ImGui.IsItemHovered();
            ImGui.SameLine();
            ImGui.TextColored(new System.Numerics.Vector4(1f, 0.25f, 0.25f, 1f), "（实验性）");
            hovered |= ImGui.IsItemHovered();
            if(hovered) ImGui.SetTooltip("牵手跟着配对对象时，你会在他们起步、转向、停下之后稍晚一点再动\n（延迟按下面的设置，每次略有浮动）—— 走同样的路线，停在他们旁边的同一位置。\n只影响你自己角色怎么跟 —— 配对对象不必开启。");
            ImGui.BeginDisabled(!config.DelayedFollowing);
            ImGui.SetNextItemWidth(220 * Scale);
            var late = Math.Clamp(config.DelayedFollowSeconds, 0.05f, 1f);
            if(ImGui.SliderFloat("延迟##walk", ref late, 0.05f, 1f, "%.2f s")) { config.DelayedFollowSeconds = Math.Clamp(late, 0.05f, 1f); changed = true; }
            if(ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip("你大致在他们身后多远移动 —— 这个值本身会有小幅浮动。\nCtrl + 点击可直接输入数字。");
            ImGui.EndDisabled();
            ImGui.TextDisabled("仅用于试用：只管牵手，不管锁链。");
            return changed;
        }

        /// <summary>The DPS's sounds - each on or off, loud, heard how far; impacts, moans, mouth sounds as dropdowns; room
        /// echo. (The DPS settings' Sounds, and the Sound tab's DPS part.)</summary>
        internal bool DpsSoundsBody(Settings config) {
            var changed = false;
            var takingLow = TakingIn(0) || TakingIn(1);
            var givingLow = plugin.GivingIn(0) || plugin.GivingIn(1);
            var givingHand = plugin.GivingIn(DpsLeftHand) || plugin.GivingIn(DpsRightHand);
            var titsBusy = plugin.GivingIn(DpsTits);
            var handNow = givingHand || TakingIn(DpsLeftHand) || TakingIn(DpsRightHand);
            var titsNow = titsBusy || TakingIn(DpsTits);
            var mouthNow = TakingIn(2) || plugin.GivingIn(2) || plugin.LickingNow();
            var anyNow = takingLow || givingLow || handNow || titsNow || mouthNow;
            changed |= plugin.DpsSoundSettings(config, Scale, handNow, titsNow, takingLow || givingLow, plugin.ClimaxOn || plugin.SequenceOn, plugin.SequenceOn || plugin.SoloSeqOn, plugin.FingeringAnyNow());
            // (the impacts, moans and mouth sounds: each its own dropdown in here)
            if(LitTreeNode("拍击音效##sndimpacts", takingLow || givingLow)) {
            const string offReceiver = "撞击声来自被进入的一方 —— 用他们的音效，音量按他们设定的来。\n口部没有撞击声。";
            changed |= ImGui.Checkbox("##plapon", ref config.PlapOn);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip(offReceiver);
            ImGui.SameLine();
            if(!config.PlapOn) ImGui.BeginDisabled();
            ImGui.SetNextItemWidth(160 * Scale);
            var plap = Math.Clamp(config.PlapSound, 0, PlapNames.Length - 1);
            if(ImGui.Combo("撞击音效##plap", ref plap, PlapNames, PlapNames.Length)) { config.PlapSound = plap; changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip(offReceiver);
            changed |= plugin.ResetIcon("PlapSound");
            // (how loud: 100% is already twice the clips as they come - they're quiet - and it goes to twice that)
            ImGui.SameLine();
            ImGui.SetNextItemWidth(110 * Scale);
            var boost = Math.Clamp(config.PlapBoost, 0f, 2f) * 100f;
            if(ImGui.SliderFloat("##plapboost", ref boost, 0f, 200f, "%.0f%%")) { config.PlapBoost = Math.Clamp(boost / 100f, 0f, 2f); changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip(offReceiver);
            changed |= plugin.ResetIcon("PlapBoost");
            if(!config.PlapOn) ImGui.EndDisabled();
                changed |= plugin.SoundFarSlider("可听范围##plapfar", ref plugin.mainConfig.PlapFar, 16f, Scale, reset: "PlapFar");
                ImGui.TreePop();
            }
            if(LitTreeNode("呻吟（音量）##sndmoans", anyNow)) {
                changed |= plugin.DrawMoans();
                changed |= plugin.SoundFarSlider("可听范围##moanfar", ref plugin.mainConfig.MoanFar, 13f, Scale, reset: "MoanFar");
                ImGui.TreePop();
            }
            if(LitTreeNode("口交吮吸与干呕##sndmouth", mouthNow)) {
            // (its sounds: sucking, and gagging past where the throat starts - each on or off, which, how loud)
            changed |= ImGui.Checkbox("吸吮##bjsucks", ref config.BjSucks);
            ImGui.SameLine(130 * Scale);
            ImGui.SetNextItemWidth(160 * Scale);
            var suckPick = Math.Clamp(config.BjSuckSound, 0, BjSuckNames.Length - 1);
            if(ImGui.Combo("##bjsuckpick", ref suckPick, BjSuckNames, BjSuckNames.Length)) { config.BjSuckSound = suckPick; changed = true; }
            changed |= plugin.ResetIcon("BjSuckSound");
            ImGui.SameLine(0, 4 * Scale);
            ImGui.SetNextItemWidth(90 * Scale);
            var suckPercent = Math.Clamp(config.BjVolume, 0f, 2f) * 100f;
            if(ImGui.SliderFloat("##bjvolume", ref suckPercent, 0f, 200f, "%.0f%%")) { config.BjVolume = Math.Clamp(suckPercent / 100f, 0f, 2f); changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("有多响。更高 = 更响，更低 = 更轻。");
            changed |= plugin.ResetIcon("BjVolume");
            changed |= ImGui.Checkbox("收束##bjgags", ref config.BjGags);
            ImGui.SameLine(130 * Scale);
            ImGui.SetNextItemWidth(160 * Scale);
            var gagPick = Math.Clamp(config.BjGagSound, 0, BjGagNames.Length - 1);
            if(ImGui.Combo("##bjgagpick", ref gagPick, BjGagNames, BjGagNames.Length)) { config.BjGagSound = gagPick; changed = true; }
            changed |= plugin.ResetIcon("BjGagSound");
            ImGui.SameLine(0, 4 * Scale);
            ImGui.SetNextItemWidth(90 * Scale);
            var gagPercent = Math.Clamp(config.BjGagVolume, 0f, 2f) * 100f;
            if(ImGui.SliderFloat("##bjgagvolume", ref gagPercent, 0f, 200f, "%.0f%%")) { config.BjGagVolume = Math.Clamp(gagPercent / 100f, 0f, 2f); changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("有多响。更高 = 更响，更低 = 更轻。");
            changed |= plugin.ResetIcon("BjGagVolume");
                changed |= plugin.SoundFarSlider("可听范围（含舔舐）##mouthfar", ref plugin.mainConfig.MouthFar, 10f, Scale, reset: "MouthFar");
                ImGui.TreePop();
            }
            changed |= ImGui.Checkbox("空间回声##roomecho", ref config.RoomEcho);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("你（作为被进入方）的撞击声会带空间感 —— 一点回声，越远越闷。\n所有人听到的都是这样。");
            return changed;
        }

        internal static bool Sound(Settings config) {
            var changed = false;
            ImGui.Spacing();
            changed |= ImGui.Checkbox("锁链/链条音效##snd", ref config.SoundLeash);
            changed |= ImGui.Checkbox("拍打音效##snd", ref config.SoundSlaps);
            changed |= ImGui.Checkbox("亲吻音效##snd", ref config.SoundKiss);
            changed |= ImGui.Checkbox("DPS（18+）音效##snd", ref config.SoundDps);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("呻吟、撞击、吸吮与干呕。");
            ImGui.Indent();
            ImGui.BeginDisabled(!config.SoundDps);
            changed |= ImGui.Checkbox("他人的 DPS 音效##snd", ref config.SoundDpsOthers);
            if(ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip("附近其他配对在做 DPS 时的音效——你不在其中的那些。\n关：只听得见你所在的场景——你、和你做 DPS 的人，以及和他们做 DPS 的人。");
            ImGui.EndDisabled();
            ImGui.Unindent();
            ImGui.Spacing();
            ImGui.SetNextItemWidth(220 * Scale);
            var percent = (int)MathF.Round(config.SoundVolume * 100);
            if(ImGui.SliderInt("音量##snd", ref percent, 0, 200, "%d%%")) { config.SoundVolume = percent / 100f; changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("叠加在游戏本身音效音量之上。");
            ImGui.SetNextItemWidth(220 * Scale);
            var meters = (int)MathF.Round(config.SoundDistance);
            if(ImGui.SliderInt("距离（离镜头）##snd", ref meters, 5, 35, "%d m")) { config.SoundDistance = meters; changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("离镜头多远内还能听到 —— 声音随距离衰减，超过此距离完全无声。");
            ImGui.TextDisabled("切出窗口时：游戏自身静音时也随之静音（系统设置，声音）。");
            return changed;
        }

        // ---------------------------------------------------------------- Undress

        private bool underwearShown;   // (which layer the tab shows: naked or underwear)

        private bool Undress(Settings config) {
            var changed = false;
            plugin.LoadWearables();
            ImGui.Spacing();
            changed |= ImGui.Checkbox("允许部分脱衣", ref config.PartialUndress);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("只脱掉手下的那一件，前提是你的模组提供了这个选项。");
            ImGui.Spacing();
            // the two layers: a button each (top left) - the one shown, highlighted
            foreach(var (label, underwear) in new[] { ("裸体层", false), ("内衣层", true) }) {
                if(underwear) ImGui.SameLine();
                var selected = underwearShown == underwear;
                if(selected) {
                    ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ImGui.GetColorU32(ImGuiCol.ButtonActive));
                }
                if(ImGui.Button($"{label}##undresslayer")) underwearShown = underwear;
                if(selected) ImGui.PopStyleColor(2);
            }
            ImGui.Separator();
            ImGui.Spacing();
            var wearAs = underwearShown ? config.UnderwearAs : config.UndressAs;
            var wearWith = underwearShown ? config.UnderwearWith : config.UndressWith;
            if(underwearShown) {
                changed |= ImGui.Checkbox("启用内衣层", ref config.UnderwearOn);
                ImGui.TextDisabled("开启：衣物先脱到这一层 —— 再脱就是裸体层。");
                ImGui.Spacing();
                if(!config.UnderwearOn) ImGui.BeginDisabled();
            }
            ImGui.TextDisabled(underwearShown ? "你自己的角色：各部位作为内衣时变成什么（通过 Glamourer）。"
                : "你自己的角色：各部位被脱掉后变成什么（通过 Glamourer）。");
            ImGui.Spacing();
            var style = ImGui.GetStyle();
            var square = ImGui.GetFrameHeight();
            var itemWidth = 300 * Scale;
            var labelWidth = 90 * Scale;
            foreach(var (slot, name) in UndressRows) {
                wearAs.TryGetValue(slot, out var piece);
                // the two dyes (facewear has none)
                if(slot == UndressFacewear) ImGui.Dummy(new Vector2(square * 2 + style.ItemInnerSpacing.X, square));
                else {
                    if(DyeSquare($"##dye1{slot}", piece?.Dye1 ?? 0, false, square, out var dye1)) { PieceFor(wearAs, slot).Dye1 = dye1; changed = true; }
                    ImGui.SameLine(0, style.ItemInnerSpacing.X);
                    if(DyeSquare($"##dye2{slot}", piece?.Dye2 ?? 0, false, square, out var dye2)) { PieceFor(wearAs, slot).Dye2 = dye2; changed = true; }
                }
                // the item
                ImGui.SameLine(0, style.ItemInnerSpacing.X);
                ImGui.SetNextItemWidth(itemWidth);
                if(ItemCombo(slot, piece?.Item ?? 0, out var item)) {
                    // (nothing: its dyes kept - a "nothing" can still have dyeable bits)
                    if(item == 0 && (piece == null || piece.Dye1 == 0 && piece.Dye2 == 0)) wearAs.Remove(slot);
                    else PieceFor(wearAs, slot).Item = item;
                    changed = true;
                }
                // the slot's name (as Glamourer's: a small plate)
                ImGui.SameLine(0, style.ItemInnerSpacing.X);
                ImGui.BeginDisabled();
                ImGui.Button($"{name}##slot{slot}", new Vector2(labelWidth, 0));
                ImGui.EndDisabled();
                // what it comes off with (a piece of clothing: itself, unless picked otherwise; an accessory: stays on)
                {
                    var goesWith = GoesWith(wearWith, slot);
                    ImGui.SameLine(0, style.ItemSpacing.X);
                    ImGui.SetNextItemWidth(150 * Scale);
                    if(ImGui.BeginCombo($"##with{slot}", goesWith == 0 ? "保持穿着" : $"和 {PieceName(goesWith)} 一起脱")) {
                        if(ImGui.Selectable("保持穿着", goesWith == 0)) { SetGoesWith(wearWith, slot, 0); changed = true; }
                        foreach(var (pieceSlot, pieceName) in UndressPieceNames)
                            if(ImGui.Selectable($"和 {pieceName} 一起脱", goesWith == pieceSlot)) { SetGoesWith(wearWith, slot, pieceSlot); changed = true; }
                        ImGui.EndCombo();
                    }
                    if(ImGui.IsItemHovered()) ImGui.SetTooltip("哪个区域的脱衣会改变这一格。");
                }
            }
            if(underwearShown && !config.UnderwearOn) ImGui.EndDisabled();
            ImGui.Spacing();
            if(ImGui.Button("重新穿好")) plugin.RedressCommand();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("等同 /slappy redress：把第一件衣物脱下之前的穿着恢复回来。");
            ImGui.SameLine();
            if(ImGui.Button("让目标穿好")) plugin.RedressTargetCommand();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("等同 /slappy dress target：请求你的目标（配对对象）把脱下前的衣物穿回去。\n实际是他们的游戏在执行 —— 系统会先询问对方，除非对方已为你勾选「脱衣」。");
            return changed;
        }

        /// <summary>A dye as Glamourer shows it: a square of its colour - click: pick one (with a search), right-click: none.</summary>
        private bool DyeSquare(string id, byte current, bool disabled, float size, out byte picked) {
            picked = current;
            var done = false;
            var colour = new Vector4(0.13f, 0.13f, 0.13f, 1f);
            var shown = "不染色";
            if(current != 0 && plugin.dyes != null) foreach(var d in plugin.dyes) if(d.Id == current) { colour = d.Colour; shown = d.Name; break; }
            if(disabled) ImGui.BeginDisabled();
            if(ImGui.ColorButton(id, colour, ImGuiColorEditFlags.NoTooltip, new Vector2(size, size))) { dyeFind = string.Empty; ImGui.OpenPopup(id + "pick"); }
            if(disabled) ImGui.EndDisabled();
            else {
                if(ImGui.IsItemHovered()) ImGui.SetTooltip(shown);
                if(current != 0 && ImGui.IsItemClicked(ImGuiMouseButton.Right)) { picked = 0; done = true; }
            }
            if(ImGui.BeginPopup(id + "pick")) {
                if(ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
                ImGui.SetNextItemWidth(220 * Scale);
                ImGui.InputTextWithHint("##finddye", "搜索……", ref dyeFind, 32);
                if(ImGui.BeginChild("##dyelist", new Vector2(220 * Scale, 300 * Scale), false)) {
                    if(ImGui.Selectable("不染色", current == 0)) { picked = 0; done = true; ImGui.CloseCurrentPopup(); }
                    if(plugin.dyes != null) {
                        var swatch = ImGui.GetTextLineHeight();
                        foreach(var (dye, name, dyeColour) in plugin.dyes) {
                            if(dyeFind.Length > 0 && !name.Contains(dyeFind, StringComparison.OrdinalIgnoreCase)) continue;
                            ImGui.ColorButton($"##sw{dye}", dyeColour, ImGuiColorEditFlags.NoTooltip, new Vector2(swatch, swatch));
                            ImGui.SameLine();
                            if(ImGui.Selectable($"{name}##{dye}", dye == current)) { picked = dye; done = true; ImGui.CloseCurrentPopup(); }
                        }
                    }
                }
                ImGui.EndChild();
                ImGui.EndPopup();
            }
            return done;
        }

        /// <summary>(Kept only when it isn't the slot's default.)</summary>
        private static void SetGoesWith(Dictionary<int, int> with, int slot, int with_) {
            if(with_ == (UndressSlotKnown(slot) ? slot : 0)) with.Remove(slot);
            else with[slot] = with_;
        }

        private static UndressPiece PieceFor(Dictionary<int, UndressPiece> wearAs, int slot) {
            if(!wearAs.TryGetValue(slot, out var piece) || piece == null) wearAs[slot] = piece = new UndressPiece();
            return piece;
        }

        private static string PieceName(int slot) {
            foreach(var (s, name) in UndressPieceNames) if(s == slot) return name;
            return "保持穿着";
        }

        /// <summary>A piece's clothes to pick from, with a search box.</summary>
        private bool ItemCombo(int slot, uint current, out uint picked) {
            picked = current;
            var done = false;
            var shown = current == 0 ? "无" : $"物品 {current}";
            if(current != 0 && slot == UndressFacewear) {
                if(plugin.wearables != null && plugin.wearables.TryGetValue(slot, out var faces)) foreach(var (id, name) in faces) if(id == current) { shown = name; break; }
            } else if(current != 0 && plugin.wearableNames != null && plugin.wearableNames.TryGetValue(current, out var n)) shown = n;
            if(!ImGui.BeginCombo($"##item{slot}", shown, ImGuiComboFlags.HeightLarge)) {
                if(current != 0 && ImGui.IsItemClicked(ImGuiMouseButton.Right)) { picked = 0; return true; }
                return false;
            }
            if(ImGui.IsWindowAppearing()) { itemFind = string.Empty; ImGui.SetKeyboardFocusHere(); }
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##finditem", "搜索……", ref itemFind, 64);
            if(ImGui.Selectable("无", current == 0)) { picked = 0; done = true; }
            var count = 0;
            if(plugin.wearables != null && plugin.wearables.TryGetValue(slot, out var list)) {
                foreach(var (id, name) in list) {
                    if(itemFind.Length > 0 && !name.Contains(itemFind, StringComparison.OrdinalIgnoreCase)) continue;
                    if(++count > MostShown) { ImGui.TextDisabled("……更多 —— 输入以缩小范围"); break; }
                    if(ImGui.Selectable($"{name}##{id}", id == current)) { picked = id; done = true; }
                }
            }
            ImGui.EndCombo();
            return done;
        }
    }
}
