using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace GrabbySlappy;

public sealed partial class Plugin {
    /// <summary>
    /// Tuning: every number of every part, live. Changes apply from the next touch. Nothing is saved - "复制数值"
    /// puts them all on the clipboard to paste back to whoever sets the defaults.
    /// </summary>
    private sealed class TuningWindow : Window {
        private readonly Plugin plugin;
        private int selected;

        // what each part started with, for "Reset"
        private static readonly ZoneDef[] DefaultAll = (ZoneDef[])ZoneDef.All.Clone();
        private static readonly ZoneDef DefaultRue = ZoneDef.RueBelly;
        private static readonly ZoneDef[] DefaultSoft = (ZoneDef[])ZoneDef.SoftThighs.Clone();
        private static readonly (float Up, float Down, float Side) DefaultBend = (GrabRules.BendUp, GrabRules.BendDown, GrabRules.BendSide);

        public TuningWindow(Plugin plugin) : base("Slappy & Grabby 调校###GrabbySlappyTuning") {
            this.plugin = plugin;
            Size = new Vector2(460, 620);
            SizeCondition = ImGuiCond.FirstUseEver;
        }

        /// <summary>A tunable part: its name and every zone it covers (left and right together).</summary>
        private sealed record Part(string Label, List<(Func<ZoneDef> Get, Action<ZoneDef> Set)> Zones);

        /// <summary>The parts, left and right grouped: Butt, Breasts, Belly, Thighs, Penis, Balls, Rue belly, Thigh jiggle bones.</summary>
        private static List<Part> Parts() {
            var parts = new List<Part>();
            Part For(string label) {
                var part = parts.Find(p => p.Label == label);
                if(part == null) parts.Add(part = new Part(label, new()));
                return part;
            }
            for(var i = 0; i < ZoneDef.All.Length; i++) {
                if(ZoneDef.All[i].Kind is ZoneKind.Skin or ZoneKind.Hand) continue;
                var index = i;
                var label = ZoneDef.All[i].Kind switch {
                    ZoneKind.Belly => "原版腹部", ZoneKind.Thighs => "原版大腿", var kind => kind.ToString(),
                };
                For(label).Zones.Add((() => ZoneDef.All[index], d => ZoneDef.All[index] = d));
            }
            For("Rue 腹部").Zones.Add((() => ZoneDef.RueBelly, d => ZoneDef.RueBelly = d));
            for(var i = 0; i < ZoneDef.SoftThighs.Length; i++) {
                var index = i;
                For("大腿晃动骨骼").Zones.Add((() => ZoneDef.SoftThighs[index], d => ZoneDef.SoftThighs[index] = d));
            }
            return parts;
        }

        public override void Draw() {
            var parts = Parts();
            selected = Math.Clamp(selected, 0, parts.Count - 1);
            ImGui.TextWrapped("改动从下一次抓或拍开始生效。这些不会保存：请用「复制数值」发给我。");
            if(ImGui.Button("复制数值")) ImGui.SetClipboardText(Dump(parts));
            ImGui.SameLine();
            if(ImGui.Button("全部重置")) {
                Array.Copy(DefaultAll, ZoneDef.All, DefaultAll.Length);
                ZoneDef.RueBelly = DefaultRue;
                Array.Copy(DefaultSoft, ZoneDef.SoftThighs, DefaultSoft.Length);
                (GrabRules.BendUp, GrabRules.BendDown, GrabRules.BendSide) = DefaultBend;
            }
            ImGui.Separator();

            ImGui.SetNextItemWidth(-1);
            if(ImGui.BeginCombo("##Part", parts[selected].Label)) {
                for(var i = 0; i < parts.Count; i++)
                    if(ImGui.Selectable(parts[i].Label, i == selected)) selected = i;
                ImGui.EndCombo();
            }

            var def = parts[selected].Zones[0].Get();
            var changed = false;
            var r = def.Radius; var f = def.Frequency; var d = def.Damping; var pull = def.MaxPull * 100; var angle = def.MaxAngle;
            var move = def.MoveShare; var tilt = def.TiltShare; var kick = def.SlapKick; var spin = def.SlapSpin;
            var bulge = def.SlapBulge * 100; var squeeze = def.Squeeze * 100; var limit = def.PullLimit * 100;
            var fingerAngle = def.FingerAngle;
            ImGui.TextDisabled("触感");
            changed |= Slider("弹跳速度（赫兹）", ref f, 0.3f, 8f, "%.2f", "它晃动的速度（在「弹跳速度」设置之前生效）。");
            changed |= Slider("阻尼", ref d, 0.02f, 1f, "%.2f", "0 = 一直晃，1 = 完全不晃。");
            ImGui.TextDisabled("抓取");
            changed |= Slider("拉伸上限（%）", ref limit, 5f, 300f, "%.0f", "该部位占「拉伸上限」设置的比例。");
            changed |= Slider("最大位移（厘米）", ref pull, 0f, 20f, "%.1f", "骨骼本身可移动的距离。");
            changed |= Slider("最大角度（度）", ref angle, 0f, 120f, "%.0f", "它能倾斜 / 扭转 / 弯曲的幅度。");
            changed |= Slider("位移占比", ref move, 0f, 2f, "%.2f", "拖动有多少转化为位移。");
            changed |= Slider("倾斜占比", ref tilt, 0f, 3f, "%.2f", "拖动有多少转化为倾斜 / 扭转 / 弯曲。");
            changed |= Slider("挤压（%）", ref squeeze, 0f, 20f, "%.1f", "被握住时的挤压程度。");
            ImGui.TextDisabled("拍打");
            changed |= Slider("推动（米/秒）", ref kick, 0f, 5f, "%.2f", "拍打推动它的力度。");
            changed |= Slider("摆动（度）", ref spin, 0f, 60f, "%.0f", "拍打让它摆动 / 扭转的幅度。");
            changed |= Slider("凸起（%）", ref bulge, 0f, 30f, "%.1f", "拍打对它的挤压程度（随后会弹回）。");
            ImGui.TextDisabled("手抓");
            changed |= Slider("手指方向（度）", ref fingerAngle, -180f, 180f, "%.0f",
                "手抓住该部位时手指的指向：0 = 沿身体向上，90 = 朝中间，180 = 向下。");
            ImGui.TextDisabled("圆圈");
            changed |= Slider("圆圈大小（米）", ref r, 0.02f, 0.3f, "%.3f", "标准体型角色上的圆圈半径。");
            if(changed) {
                var updated = def with {
                    Radius = r, Frequency = f, Damping = d, MaxPull = pull / 100, MaxAngle = angle, MoveShare = move, TiltShare = tilt,
                    SlapKick = kick, SlapSpin = spin, SlapBulge = bulge / 100, Squeeze = squeeze / 100, PullLimit = limit / 100,
                    FingerAngle = fingerAngle,
                };
                // left and right get the same numbers (each keeps its own bones)
                foreach(var (get, set) in parts[selected].Zones) {
                    var own = get();
                    set(updated with { Name = own.Name, Bone = own.Bone, Carry = own.Carry, Chains = own.Chains, Kind = own.Kind });
                }
            }

            if(def.Kind == ZoneKind.Penis) {
                ImGui.Separator();
                ImGui.TextDisabled("弯曲限制（度）");
                Slider("Up", ref GrabRules.BendUp, 0f, 179f, "%.0f", "朝向腹部。");
                Slider("向下", ref GrabRules.BendDown, 0f, 179f, "%.0f", "远离腹部。");
                Slider("Sides", ref GrabRules.BendSide, 0f, 179f, "%.0f", "左右。");
                ImGui.TextDisabled("（上面的阴茎最大角度不生效：生效的是这些限制。）");
            }

            DrawHandTest();
        }

        private int testZone;
        private int testHand;   // 0 = nearest, 1 = left, 2 = right
        private static readonly string[] HandNames = { "最近的手", "左手", "右手" };

        /// <summary>Test mode for "用手抓": hold a hand on one of your own parts and tune it live.</summary>
        private void DrawHandTest() {
            ImGui.Spacing();
            if(!ImGui.CollapsingHeader("手部（测试模式）")) return;
            var config = plugin.config;
            var changed = ImGui.Checkbox("显示手部调试", ref config.HandDebug);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("画出手臂（蓝；红 = 太远）、目标（金色十字）、表面（金色圆环）\n" +
                "以及掌心朝向（粉线）。距离/触及以米计。");
            // hold a hand on one of your own parts, no key or mouse needed
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X * 0.45f);
            if(ImGui.BeginCombo("##TestZone", ZoneDef.All[testZone].Name)) {
                for(var i = 0; i < ZoneDef.All.Length; i++)
                    if(ZoneDef.All[i].Kind is not (ZoneKind.Skin or ZoneKind.Hand) && ImGui.Selectable(ZoneDef.All[i].Name, i == testZone)) testZone = i;
                ImGui.EndCombo();
            }
            ImGui.SameLine();
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X * 0.5f);
            if(ImGui.BeginCombo("##TestHand", HandNames[testHand])) {
                for(var i = 0; i < HandNames.Length; i++)
                    if(ImGui.Selectable(HandNames[i], i == testHand)) testHand = i;
                ImGui.EndCombo();
            }
            ImGui.SameLine();
            if(plugin.TestHolding) {
                if(ImGui.Button("松开")) plugin.TestRelease();
            } else if(ImGui.Button("按住")) {
                plugin.TestHold(testZone, testHand);
                config.HandDebug = true;
            }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("把手放在你自己角色的这个部位，直到你松开。");

            ImGui.Checkbox("显示皮肤点（测试）", ref plugin.ShowSkin);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("插件认为你的臀（粉）、胸（蓝）和阴茎（金）皮肤所在处的圆点，\n" +
                "从你穿戴的每个模型上读出。它们应贴在皮肤上并随之移动。");
            if(plugin.ShowSkin) {
                ImGui.SameLine();
                if(ImGui.Button("重新读取")) plugin.ForgetSkins();
                if(!string.IsNullOrEmpty(plugin.SkinNote)) {
                    ImGui.SameLine();
                    if(ImGui.Button("复制皮肤说明")) ImGui.SetClipboardText(plugin.SkinNote);
                    ImGui.TextWrapped(plugin.SkinNote);
                }
            }
            changed |= GripTune("胸部握持", config.TuneFor(ZoneKind.Breasts));
            changed |= GripTune("臀部握持", config.TuneFor(ZoneKind.Butt));

            var cm = Plugin.HandDistanceLocked ? Plugin.LockedHandDistance * 100 : config.HandDistance * 100;
            ImGui.BeginDisabled(Plugin.HandDistanceLocked);
            if(Slider("手部距离（厘米）", ref cm, Plugin.HandCloser * 100, Plugin.HandFurther * 100, "%+.1f", "比示例握持更近（-）或更远（+）。")) { config.HandDistance = cm / 100; changed = true; }
            ImGui.EndDisabled();
            changed |= Slider("手指弯曲（度）", ref config.FingerCurl, -20f, 90f, "%.0f", "按手指关节设置。负值表示张开手。");
            changed |= Slider("拇指弯曲（度）", ref config.ThumbCurl, -45f, 90f, "%.0f", "按拇指关节分别设置。");
            changed |= Slider("掌心旋转（度）", ref config.PalmTurn, -180f, 180f, "%.0f", "对所有部位的手指方向额外旋转（各部位自己的设置在上方）。");
            changed |= Slider("肘部下沉", ref config.ElbowDrop, -1f, 2f, "%.2f", "肘部下沉的程度（负值：抬起）。");
            changed |= ImGui.Checkbox("移动 iv 胸部骨骼", ref config.MoveCarriedBones);
            changed |= Slider("握住时挤压", ref config.GrabSqueeze, 0f, 2f, "%.2f", "被抓住的部位在握持时的挤压程度（0：不挤压）。");
            changed |= Slider("肩部辅助", ref config.ShoulderHelp, 0f, 1f, "%.2f", "肩部（锁骨）朝手伸向的位置转动的程度\n（0：不转；最多不超过 10 度）。");
            if(ImGui.TreeNode("抓取他人")) {
                ImGui.TextDisabled("别人的部位低于此高度时手指朝下；高于时朝上。");
                changed |= Slider("臀部：翻转高度（厘米）", ref config.FlipHeightButt, -80f, 40f, "%.0f", "低于（-）/ 高于（+）你的肩部。");
                changed |= Slider("胸部：翻转高度（厘米）", ref config.FlipHeightBreasts, -80f, 40f, "%.0f", "低于（-）/ 高于（+）你的肩部。");
                changed |= Slider("过渡（厘米）", ref config.FlipBlend, 1f, 60f, "%.0f", "从向下转到向上所跨的高度（越小越突然，越大越平缓）。");
                changed |= Slider("超出臂长松开（%）", ref config.LetGoPast, 0f, 60f, "%.0f",
                    "被按住的位置能超出臂长（肩到腕）多少，超过后手就会松开——持续 0.3 秒\n" +
                    "（抓取距离差不多：少 5 个点） " +
                    "（默认 50）。退回到这个范围内 13 点之后才会重新抓取。\n" +
                    "更大：手臂伸展得更远（可能显得过直）才松手。");
                changed |= Slider("转开时松开（度）", ref config.FaceAwayAngle, 45f, 180f, "%.0f",
                    "你牵着的人偏离你朝向多少度后手会松开\n（90：到你的侧面，180：永不松开）。你转回来后会重新握住。");
                if(ImGui.Button("重置##flip")) { config.FlipHeightButt = -40f; config.FlipHeightBreasts = -12f; config.FlipBlend = 15f; config.FaceAwayAngle = 100f; config.LetGoPast = 50f; changed = true; }
                ImGui.SameLine();
                if(ImGui.Button("复制数值##flip")) ImGui.SetClipboardText(string.Create(CultureInfo.InvariantCulture,
                    $"翻身：臀 {config.FlipHeightButt:0} cm，胸 {config.FlipHeightBreasts:0} cm，混合 {config.FlipBlend:0} cm，放手转向 {config.FaceAwayAngle:0} 度，越过手臂 {config.LetGoPast:0}%"));
                ImGui.TreePop();
            }
            if(ImGui.TreeNode("拇指")) {
                ImGui.TextDisabled("拇指完全按示例握姿摆放；以下是在此基础上的微调。\n它的根部会稍弯以贴上皮肤；指尖保持示例中的样子。");
                changed |= Slider("张开（度）", ref config.ThumbSpread, -90f, 90f, "%.0f", "沿掌面远离（+）/ 朝向（-）食指。");
                changed |= Slider("抬起（度）", ref config.ThumbLift, -90f, 90f, "%.0f", "朝掌心侧（+）/ 手背侧（-）。");
                changed |= Slider("旋转（度）", ref config.ThumbTwist, -90f, 90f, "%.0f", "让拇指绕自身长度转动（指腹朝向哪一侧）。");
                changed |= Slider("弯曲方向（度）", ref config.ThumbHinge, -90f, 90f, "%.0f", "弯曲时倾斜的方向。");
                changed |= Slider("根关节弯曲", ref config.ThumbBaseBend, 0f, 90f, "%.0f", "拇指根关节能弯曲多少以够到皮肤（度）。");
                if(ImGui.Button("重置拇指")) {
                    config.ThumbSpread = config.ThumbLift = config.ThumbTwist = config.ThumbHinge = 0;
                    config.ThumbBaseBend = 20f;
                    changed = true;
                }
                ImGui.SameLine();
                if(ImGui.Button("复制拇指数值")) ImGui.SetClipboardText(string.Create(CultureInfo.InvariantCulture,
                    $"拇指：张开 {config.ThumbSpread:0}，抬起 {config.ThumbLift:0}，扭转 {config.ThumbTwist:0}，弯曲方向 {config.ThumbHinge:0}，" +
                    $"基础弯曲 {config.ThumbBaseBend:0}"));
                ImGui.TreePop();
            }
            if(ImGui.TreeNode("肘部（阴茎握姿）")) {
                changed |= Slider("向外", ref config.ElbowOut, -1f, 2f, "%.2f", "肘部偏离身体中线的程度。");
                changed |= Slider("向下", ref config.ElbowDown, -1f, 2f, "%.2f", "肘部朝下的程度（负值：朝上）。");
                changed |= Slider("向后", ref config.ElbowBack, -1f, 2f, "%.2f", "肘部朝后的程度（负值：朝前）。");
                changed |= Slider("旋转（度）", ref config.ElbowTurn, -180f, 180f, "%.0f", "让肘部绕肩到手连线转动。");
                changed |= ImGui.Checkbox("肘部反向弯曲", ref config.ElbowFlip);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("如果手臂在肘部向后弯就勾选。");
                changed |= ImGui.Checkbox("让手臂不陷进身体", ref config.AvoidBody);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("阴茎握姿：如果手臂会陷进你的腰 / 腹 / 髋，就把肘部偏出去一点（最多 75 度）。\n轻轻接触以及肩部 / 腋下不算。");
                changed |= Slider("手臂粗细", ref config.ArmClearance, 0.3f, 2.5f, "%.2f", "避免手臂穿进身体时视为的手臂粗细（1 ≈ 上臂 8 cm、前臂 6.5 cm）。");
                changed |= Slider("肘部跟随速度", ref config.ElbowEase, 1f, 30f, "%.0f", "肘部跟随的快慢（越高越干脆，越低越平滑）。");
                if(ImGui.Button("重置肘部")) {
                    config.ElbowOut = 1f; config.ElbowDown = 0.5f; config.ElbowBack = 0.35f; config.ElbowTurn = 0;
                    config.AvoidBody = false; config.ArmClearance = 1f; config.ElbowEase = 6f;
                    changed = true;
                }
                ImGui.SameLine();
                if(ImGui.Button("复制肘部数值")) ImGui.SetClipboardText(string.Create(CultureInfo.InvariantCulture,
                    $"肘部：外 {config.ElbowOut:0.##}，下 {config.ElbowDown:0.##}，后 {config.ElbowBack:0.##}，转向 {config.ElbowTurn:0}，" +
                    $"避让身体 {config.AvoidBody}，手臂粗细 {config.ArmClearance:0.##}，速度 {config.ElbowEase:0}"));
                ImGui.TreePop();
            }
            var thick = config.PenisRadius * 200;
            if(Slider("阴茎粗细（厘米）", ref thick, 1.2f, 12f, "%.1f", "手所握住的管径（横向），当无法从模型测量时使用。\n随柱体的 Customize+ 缩放而增大。")) { config.PenisRadius = thick / 200; changed = true; }
            changed |= Slider("阴茎贴合", ref config.PenisFit, 0.5f, 2f, "%.2f", "从模型测量时：1 = 实测粗细，越大越松。按住时可用滚轮调整。");
            var penisGap = config.PenisHandDistance * 100;
            if(Slider("阴茎与手的距离（cm）", ref penisGap, -2f, 2f, "%.2f", "阴茎握持专用的手距（不是通用那个）：0 = 掌心正好贴在柱体上，\n越小越紧，越大越松。")) { config.PenisHandDistance = penisGap / 100; changed = true; }
            changed |= ImGui.Checkbox("更多肘部示例", ref config.MoreArmExamples);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("开启：当预设示例手臂都不接近实际伸手方式时（髋部、大腿、侧向肩部……），\n由计算得出的方案给出肘部。关闭：只用预设示例，与之前一致 —— 便于对比。");
            changed |= ImGui.Checkbox("稳定肘部", ref config.SteadyElbows);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("开启：拿着东西的手臂保持肘部原位 —— 它随上半身倾斜和转动，\n但表情动作挥手不会把它拽走。关闭：肘部跟随动画（与之前一致）。");
            changed |= ImGui.Checkbox("阴茎握姿随手臂", ref config.PenisAdaptiveGrip);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("开启：手按手臂来的方向自然环握 —— 前方、身后、侧面、上方，\n你自己 —— 拇指朝尖端或根部。关闭：永远用动画里那一种握法。");
            if(config.PenisAdaptiveGrip) changed |= Slider("阴茎握持倾角（度）", ref config.PenisGripTilt, 0f, 60f, "%.0f", "手沿柱体的倾斜度（以拇指方向为准）—— 手臂越顺着它，数值略大（最多 30）。");
            if(!string.IsNullOrEmpty(plugin.measureNote)) ImGui.TextDisabled(plugin.measureNote);
            changed |= ImGui.Checkbox("让手贴合皮肤", ref config.SnapToSkin);
            changed |= ImGui.Checkbox("撤销抓取手臂上的 Customize+", ref config.CancelArmChanges);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("手抓着的时候，你 Customize+ 档案对那条手臂的改动（手臂上的旋转、\n" +
                "手与手指骨骼，沿链传递的部分）会被撤销，手臂就完全按摆出的姿势绘制。\n关：改为绕开它们瞄准手（没那么精确）。");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("掌心落在真实皮肤上（从你的模型读出）并平贴其上；\n" +
                "手指会卷曲直到碰到它。之后滚轮让掌心靠近 / 远离。");
            changed |= ImGui.Checkbox("手指环握", ref config.WrapFingers);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("开启：每根手指朝自己能弯的方向弯，直到触到柱体。\n关闭：保持动画里的握法，手只停在测得的粗细上。");
            if(ImGui.Button("重新测量")) plugin.ForgetMeasurements();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("忘掉已测的粗细；下次抓取时重新测量（换过身体模组之后用）。");
            changed |= ImGui.Checkbox("翻转掌心", ref config.FlipPalm);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("如果手背而非掌心朝向该部位。");
            if(changed) plugin.Save();

            for(var side = 0; side < 2; side++) {
                var d = plugin.handDebug[side];
                if(!d.Valid) continue;
                ImGui.TextUnformatted(string.Create(CultureInfo.InvariantCulture,
                    $"{(side == 0 ? "左" : "右")} hand: {d.Distance:0.00} m to reach, arm {d.Reach:0.00} m - {(d.InReach ? "够得到" : "太远")}"));
            }
            if(ImGui.Button("复制手部数值")) ImGui.SetClipboardText(string.Create(CultureInfo.InvariantCulture,
                $"手：距离 {config.HandDistance * 100:0.#} cm，手指蜷曲 {config.FingerCurl:0}，拇指蜷曲 {config.ThumbCurl:0}，" +
                $"掌心转向 {config.PalmTurn:0}，肘部下垂 {config.ElbowDrop:0.##}，阴茎粗细 {config.PenisRadius * 200:0.#} cm，翻转掌心 {config.FlipPalm}"));
        }

        private static readonly (string Label, float Min, float Max, string Tip)[] TuneRows = {
            ("左右（厘米）", -10, 10, "手朝外侧（+）或朝中间（-）。"),
            ("上下（厘米）", -10, 10, "手向上（+）或向下（-）。"),
            ("前后（厘米）", -10, 10, "手向前（+）或向后（-）。"),
            ("旋转（度）", -180, 180, "让手绕掌心朝向旋转（在部位上转平）。"),
            ("倾斜（度）", -180, 180, "手指朝部位（+）或远离部位（-）倾斜。"),
            ("侧转（度）", -180, 180, "让手绕手指方向转动（拇指侧 / 小指侧）。"),
            ("手指弯曲（度）", -45, 60, "按手指关节设置，叠加在示例姿势之上。负值表示张开。"),
            ("拇指弯曲（度）", -45, 60, "按拇指关节设置，叠加在示例姿势之上。负值表示张开。"),
            ("肘部（度）", -180, 180, "让肘部绕手臂轴线旋转。"),
        };

        /// <summary>The breast / butt grip's tuning, on top of the example pose. Both sides tune alike (mirrored).</summary>
        private static bool GripTune(string name, float[] tune) {
            if(!ImGui.TreeNode(name)) return false;
            var changed = false;
            for(var i = 0; i < TuneRows.Length && i < tune.Length; i++)
                changed |= Slider($"{TuneRows[i].Label}##{name}", ref tune[i], TuneRows[i].Min, TuneRows[i].Max, "%.1f", TuneRows[i].Tip);
            if(ImGui.Button($"Reset##{name}")) { Array.Clear(tune); changed = true; }
            ImGui.SameLine();
            if(ImGui.Button($"复制数值##{name}")) {
                var text = new StringBuilder($"{name}: ");
                for(var i = 0; i < TuneRows.Length && i < tune.Length; i++)
                    text.Append(string.Create(CultureInfo.InvariantCulture, $"{TuneRows[i].Label} {tune[i]:0.#}{(i + 1 < TuneRows.Length ? ", " : string.Empty)}"));
                ImGui.SetClipboardText(text.ToString());
            }
            ImGui.TreePop();
            return changed;
        }

        private static bool Slider(string label, ref float value, float min, float max, string format, string tip) {
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X * 0.55f);
            var changed = ImGui.SliderFloat(label, ref value, min, max, format);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip(tip + "\nCtrl + 点击可直接输入数值。");
            return changed;
        }

        private static string Dump(List<Part> parts) {
            var text = new StringBuilder("Slappy & Grabby 调校\n");
            foreach(var part in parts) {
                var label = part.Label;
                var d = part.Zones[0].Get();
                text.Append(string.Create(CultureInfo.InvariantCulture,
                    $"{label}: hz {d.Frequency:0.##}, damping {d.Damping:0.##}, pull limit {d.PullLimit * 100:0}%, slide {d.MaxPull * 100:0.#} cm, " +
                    $"angle {d.MaxAngle:0}, slide share {d.MoveShare:0.##}, tilt share {d.TiltShare:0.##}, squeeze {d.Squeeze * 100:0.#}%, " +
                    $"push {d.SlapKick:0.##}, swing {d.SlapSpin:0}, bulge {d.SlapBulge * 100:0.#}%, circle {d.Radius:0.###}, fingers {d.FingerAngle:0}\n"));
            }
            text.Append(string.Create(CultureInfo.InvariantCulture,
                $"Penis bend: up {GrabRules.BendUp:0}, down {GrabRules.BendDown:0}, sides {GrabRules.BendSide:0}\n"));
            return text.ToString();
        }
    }
}
