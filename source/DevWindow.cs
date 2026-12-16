using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace GrabbySlappy;

// Everything that isn't in the plain settings: grabbing, parts, feel, walking hand in hand, sync tuning, the server,
// the advanced numbers and the tuning window. Only for the dev's character - it closes for anyone else.
public sealed partial class Plugin {
    internal Window devWindow = null!;

    // the dev's character - kept only as a hash of its name and world (no names in the code)
    private const string DevHash = "6276613745d049785df27a13440144f54e7c2016f48c49259e1de28d51478cbe";
    private bool? isDev;
    private string isDevFor = string.Empty;

    /// <summary>(Test) unsynced players count as pairs - only ever for the dev, whatever the setting says.</summary>
    internal float devRing;   // (the Dev tab's ring round you - m, 0 none; not kept)

    /// <summary>(Dev) The ring on the ground round you - while the Dev window's open.</summary>
    internal void DrawDevRing() {
        if(devRing <= 0.01f || SelfActor() is not { } self) return;
        var centre = self.Position;
        var draw = ImGui.GetForegroundDrawList();
        const int Steps = 96;
        Vector2? last = null;
        for(var i = 0; i <= Steps; i++) {
            var a = i / (float)Steps * MathF.PI * 2f;
            var at = centre + new Vector3(MathF.Cos(a) * devRing, 0.02f, MathF.Sin(a) * devRing);
            if(GameGui.WorldToScreen(at, out var p)) {
                if(last is { } l) draw.AddLine(l, p, 0xFF33DDFF, 2.5f);
                last = p;
            } else last = null;
        }
        if(GameGui.WorldToScreen(centre + new Vector3(devRing, 0.05f, 0), out var label))
            draw.AddText(label, 0xFF33DDFF, $"{devRing:0.0} m");
    }

    internal bool StrangersTest => config.LeadStrangersTest && IsDev();

    /// <summary>The dev: whoever put the dev key in (/slappy devkey ...) - only its hash is here, nothing about who.</summary>
    internal bool IsDev() {
        var key = config.DevKey ?? string.Empty;
        if(isDev is { } known && isDevFor == key) return known;
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("Slappy&Grabby|key:" + key))).ToLowerInvariant();
        isDevFor = key;
        isDev = key.Length > 0 && hash == DevHash;
        return isDev.Value;
    }

    /// <summary>Every frame: the dev-only windows closed for anyone else.</summary>
    private void KeepDevWindowsClosed() {
        if(!devWindow.IsOpen && !tuningWindow.IsOpen) return;
        if(IsDev()) return;
        devWindow.IsOpen = false;
        tuningWindow.IsOpen = false;
    }

    private sealed class DevWindow : Window {
        private readonly Plugin plugin;
        private string yankFind = "landing";

        public DevWindow(Plugin plugin) : base("Slappy & Grabby - 开发者###GrabbySlappyDev") {
            this.plugin = plugin;
            Size = new Vector2(460, 560);
            SizeCondition = ImGuiCond.FirstUseEver;
        }

        public override bool DrawConditions() => plugin.IsDev();

        public override void Draw() {
            var config = plugin.config;
            var changed = false;
            DrawOnlineCount();
            if(ImGui.BeginTabBar("##devtabs")) {
                if(ImGui.BeginTabItem("抓取")) { changed |= Grab(config); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("部位")) { changed |= Parts(config); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("行走")) { changed |= Walking(config); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("锁链")) { changed |= Leash(config); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("手机")) { changed |= Phone(config); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("手势")) { changed |= Signs(config); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("同步")) { changed |= plugin.DrawSyncDevSettings(); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("音效")) { changed |= plugin.DrawSoundFx(); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("距离")) { Distance(); ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("高级")) { changed |= Advanced(config); ImGui.EndTabItem(); }
                ImGui.EndTabBar();
            }
            plugin.DrawDevRing();
            if(changed) plugin.Save();
        }

        /// <summary>A ring round you on the ground, this many metres out - to see how far a distance is. And a full
        /// puddle to drop under you.</summary>
        private void Distance() {
            ImGui.TextDisabled("你脚下地面上的一圈光环，半径这么大（0：无）。");
            ImGui.SetNextItemWidth(260);
            ImGui.SliderFloat("距离##devring", ref plugin.devRing, 0f, 60f, "%.1f m");
            ImGui.TextDisabled("参考：摆姿距相机 16 m（你周围 5 m），配对体液 4 m，晃动 18 m。");
            ImGui.Spacing();
            if(ImGui.Button("我脚下全尺寸水洼##devpuddle")) plugin.DevPuddle();
        }

        private int signEdit = 1, signEditFollows = -1;
        private string signLoadSaid = string.Empty;

        /// <summary>The hand signs: where each is held (pairs see it so too), and trying shapes from a Blender export.</summary>
        private bool Signs(Settings config) {
            var changed = false;
            void Slider(string label, ref float value, float def, float min, float max, string format, string tip) {
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat(label, ref value, min, max, format);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip(tip);
                ImGui.SameLine();
                var same = MathF.Abs(value - def) < 1e-5f;
                ImGui.BeginDisabled(same);
                if(ImGui.SmallButton("重置##" + label)) { value = def; changed = true; }
                ImGui.EndDisabled();
            }
            if(plugin.mySign != 0 && plugin.mySign != signEditFollows) { signEditFollows = plugin.mySign; signEdit = plugin.mySign; }
            ImGui.TextWrapped("手势由手机界面的条栏做出，用的是没拿手机的那只手。设置项：");
            for(var i = 0; i < SignKeys.Length; i++) {
                if(i % 4 != 0) ImGui.SameLine();
                if(ImGui.RadioButton(SignLabels[i] + "##signedit", signEdit == i + 1)) signEdit = i + 1;
            }
            var p = plugin.MySignPlace(signEdit);
            var d = SignDefault(signEdit);
            ImGui.Spacing();
            if(signEdit == FlexSign) {
                Slider("上臂外展##sg", ref p.Side, d.Side, 0f, 1.5f, "x%.2f", "拳头所在位置：向侧面，长度约等于上臂长度。");
                Slider("拳向上##sg", ref p.Up, d.Up, -0.5f, 1.5f, "x%.2f", "从肩部向上，长度约等于前臂长度。");
                Slider("向前##sg", ref p.Dist, d.Dist, -0.4f, 0.6f, "%.3f m", "从肩部向前（+）或向后（-）。");
                Slider("拳头旋转##sg", ref p.Turn, d.Turn, -180f, 180f, "%.0f 度", "拳头绕自身长度旋转。");
                Slider("拳内倾##sg", ref p.Tilt, d.Tilt, -90f, 90f, "%.0f 度", "拳头朝你的头部（+）或朝外倾斜。");
                Slider("二头肌凸起##sg", ref p.Bulge, d.Bulge, 0f, 1f, "%.2f", "上臂的圆润增加量（0：无）。");
                Slider("上臂扭转（单独）##sgf", ref p.UpperTwist, d.UpperTwist, -180f, 180f, "%.0f 度", "上臂绕自身长度扭转 —— 只转上臂（含皮肤）：肘、前臂和拳头不动。");
                Slider("前臂扭转##sgf", ref p.ForeTwist, d.ForeTwist, -180f, 180f, "%.0f 度", "前臂绕自身长度扭转，拳头随之转动 —— 肘和上臂不动。");
            } else {
                Slider("朝向镜头##sg", ref p.Dist, d.Dist, -0.2f, 1f, "%.3f m", "手从你的面部朝手机（其相机）方向伸出多远。");
                Slider("侧向##sg", ref p.Side, d.Side, -0.6f, 0.6f, "%.3f m", "朝手势手那侧（+）或横过你的脸（-）。");
                Slider("向上##sg", ref p.Up, d.Up, -0.6f, 0.6f, "%.3f m", "从你的面部向上（+）或向下（-）。");
                Slider("绕手指旋转##sg", ref p.Turn, d.Turn, -180f, 180f, "%.0f 度", "0：掌心朝向镜头；180：手背朝向镜头；中间值：侧面朝向镜头。");
                Slider("侧倾##sg", ref p.Tilt, d.Tilt, -90f, 90f, "%.0f 度", "手指从竖直位置向外（+）或向内倾斜。");
                Slider("上臂扭转（单独）##sg", ref p.UpperTwist, d.UpperTwist, -180f, 180f, "%.0f 度", "上臂绕自身长度扭转 —— 只转上臂（含皮肤）：肘、前臂和手不动。");
                Slider("前臂扭转##sg", ref p.ForeTwist, d.ForeTwist, -180f, 180f, "%.0f 度", "前臂绕自身长度扭转，手（含手指）随之转动 —— 肘和上臂不动。");
            }
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.TextWrapped("来自 Blender 的形状（Hand Signs 插件的 JSON）—— 在内置之前仅本机可见：");
            ImGui.SetNextItemWidth(Width * 1.6f);
            changed |= ImGui.InputText("##signfile", ref config.SignFile, 400);
            ImGui.SameLine();
            if(ImGui.Button("载入##signfile")) signLoadSaid = plugin.LoadSignShapes(config.SignFile.Trim().Trim('"'));
            ImGui.SameLine();
            if(ImGui.Button("内置##signfile")) { plugin.BuiltInSigns(); signLoadSaid = "恢复内置形状。"; }
            if(signLoadSaid.Length > 0) ImGui.TextDisabled(signLoadSaid);
            if(ImGui.Button("复制摆位##signs")) {
                var text = new System.Text.StringBuilder();
                for(var i = 0; i < SignKeys.Length; i++) {
                    var q = plugin.MySignPlace(i + 1);
                    text.Append(System.FormattableString.Invariant($"[{SignKeys[i]}] dist {q.Dist:0.###} side {q.Side:0.###} up {q.Up:0.###} turn {q.Turn:0.#} tilt {q.Tilt:0.#} bulge {q.Bulge:0.###} twist {q.UpperTwist:0.#}/{q.ForeTwist:0.#}\n"));
                }
                ImGui.SetClipboardText(text.ToString());
            }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("复制每个手势的摆位 —— 粘贴给我就能把它们设为默认。");
            return changed;
        }

        private int phoneEditMode = 2, phoneEditFollows = -1;
        private static readonly string[] editNames = { "Selfie", "向后", "Me", "他人所见" };
        private PhonePose EditPose(int m) => m switch { 0 => plugin.config.PhoneSelfie, 1 => plugin.config.PhoneBack, 3 => plugin.config.PhoneSeen, _ => plugin.config.PhoneMe };
        private void SetEditPose(int m, PhonePose to) {
            var config = plugin.config;
            if(m == 0) config.PhoneSelfie = to; else if(m == 1) config.PhoneBack = to; else if(m == 3) config.PhoneSeen = to; else config.PhoneMe = to;
        }
        private static readonly Settings PhoneDefaults = new();   // (the shared phone settings' defaults - for the sliders' resets)   // (which mode's settings are shown: follows the mode you switch to)

        /// <summary>The selfie phone: each mode (Selfie, Back, Me) has its own settings - the one you're in is shown (or
        /// pick one). The camera's own settings (Selfie) and the phone's size are shared.</summary>
        private bool Phone(Settings config) {
            var changed = false;
            // (each slider: its own reset - back to its default for the mode shown / the shared one)
            void Slider(string label, ref float value, float def, float min, float max, string format, string tip) {
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat(label, ref value, min, max, format);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip(tip);
                ImGui.SameLine();
                var same = MathF.Abs(value - def) < 1e-5f;
                ImGui.BeginDisabled(same);
                if(ImGui.SmallButton("重置##" + label)) { value = def; changed = true; }
                ImGui.EndDisabled();
                if(ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    ImGui.SetTooltip(same ? "已是默认值。" : $"Back to the default: {def.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}");
            }
            bool Section(string title, Vector4 colour, bool open = true) {
                ImGui.PushStyleColor(ImGuiCol.Header, colour);
                ImGui.PushStyleColor(ImGuiCol.HeaderHovered, colour * 1.15f);
                ImGui.PushStyleColor(ImGuiCol.HeaderActive, colour * 1.3f);
                var shown = ImGui.CollapsingHeader(title, open ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None);
                ImGui.PopStyleColor(3);
                return shown;
            }
            var cameraColour = new Vector4(0.75f, 0.42f, 0.10f, 1f);
            var modeColour = new Vector4(0.20f, 0.45f, 0.70f, 1f);
            var otherColour = new Vector4(0.30f, 0.30f, 0.38f, 1f);
            string[] names = { "Selfie", "向后", "Me" };
            if(ImGui.Button(plugin.phoneUp ? "收起手机" : "手机取出")) plugin.PhoneCommand();
            if(plugin.phoneUp) {
                for(var m = 0; m < 3; m++) {
                    ImGui.SameLine();
                    if(ImGui.Button(names[m] + "##phmode")) plugin.phoneCam = m;
                }
            }
            changed |= ImGui.Checkbox("显示 1:1 画框##phg", ref config.PhoneGuideSquare);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("调试：能放下的最大正方形，居中（带三分线）—— 1:1 裁剪保留的范围。");
            ImGui.SameLine();
            changed |= ImGui.Checkbox("显示 16:9 画框##phg", ref config.PhoneGuideWide);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("调试：能放下的最大 16:9 画框，居中（带三分线）—— 16:9 裁剪保留的范围。");
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("手机大小（所有模式）##ph", ref config.PhoneSize, 0.4f, 3f, "x%.2f");
            changed |= ImGui.Checkbox("自拍 / 背面视角里隐藏拿手机的手（仅本机）##phh", ref config.PhoneHideHand);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("自拍 / 背面视角下，你自己屏幕上拿手机的手会缩掉 —— 它就贴在镜头上。配对对象那边照旧能看到。");
            ImGui.Spacing();

            // ---- which mode's settings: the one you're in (switching mode switches these), or pick one
            if(plugin.phoneUp && plugin.phoneCam != phoneEditFollows) { phoneEditFollows = plugin.phoneCam; phoneEditMode = Math.Clamp(plugin.phoneCam, 0, 2); }
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("设置对象：");
            for(var m = 0; m < 4; m++) {
                ImGui.SameLine();
                if(ImGui.RadioButton(editNames[m] + "##phedit", phoneEditMode == m)) phoneEditMode = m;
            }
            var p = EditPose(phoneEditMode);
            var dp = phoneEditMode switch { 0 => PhonePose.SelfieDefault(), 1 => PhonePose.BackDefault(), 3 => PhonePose.SeenDefault(), _ => PhonePose.MeDefault() };
            var name = editNames[phoneEditMode];
            ImGui.TextDisabled(phoneEditMode switch {
                2 => "\"Me\" 在自拍之前：你怎么拿它，以及配对对象看到的你（背面也一样）。",
                3 => "配对对象看到的你自拍时怎么拿手机 —— 以及在「Me」里拍完之后（你自己也会这样看到）。你自己的自拍画面仍保持自拍模式。",
                1 => "背面：只有相机所在的位置。",
                _ => "只在你自己的画面上，当你在自拍时 —— 配对对象看到的你是「Others see」。",
            });
            if(phoneEditMode != 1) ImGui.TextDisabled("把设置复制进此模式：");
            for(var m = 0; m < 4; m++) {
                if(m == phoneEditMode || phoneEditMode == 1 || m == 1) continue;
                ImGui.SameLine();
                if(ImGui.SmallButton(editNames[m] + "##phcopy")) {
                    var from = EditPose(m).Copy();
                    from.ShiftX = p.ShiftX; from.ShiftY = p.ShiftY; from.ShiftZ = p.ShiftZ;   // (the shift stays - it's only "他人所见"'s)
                    SetEditPose(phoneEditMode, from);
                    p = from;
                    changed = true;
                }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip($"下面所有 {name} 设置都改成和 {editNames[m]} 一样。");
            }
            ImGui.Spacing();

            // ---- the phone camera's zoom (Selfie and Back - shared)
            if(phoneEditMode is 0 or 1 && Section("手机镜头缩放（共享）###phfov", cameraColour)) {
                ImGui.TextWrapped("视野角度，按游戏和 Cammy 的弧度制（游戏本身：0.78；拉近后 0.69）。滚轮每格缩放 0.087（5 度），在最小值与最大值之间：");
                Slider("起始##phfov", ref config.PhoneFovStart, PhoneDefaults.PhoneFovStart, 0.05f, 2.5f, "%.2f", "每次取出手机时的相机视野。数值越小越放大。游戏自带视角约为 0.78。");
                Slider("最近（放到最大）##phfov", ref config.PhoneFovLeast, PhoneDefaults.PhoneFovLeast, 0.05f, 2.5f, "%.2f", "滚轮能放大到什么程度。");
                Slider("最远（缩到最小）##phfov", ref config.PhoneFovMost, PhoneDefaults.PhoneFovMost, 0.05f, 2.5f, "%.2f", "滚轮能缩小到什么程度。请保持在 3.14 以下 —— 超过后在某些天气下游戏会卡顿甚至崩溃。");
            }

            // ---- where it's held: each mode its own way
            if(phoneEditMode == 0) {
                if(Section("自拍镜头 —— 镜头所在位置（共享）###phcam", cameraColour)) {
                    ImGui.TextWrapped("手机能甩多远（拖动鼠标）—— 镜头始终在其中：");
                    Slider("向你的左侧（持手机那侧）##phl", ref config.PhoneSelfieLeft, PhoneDefaults.PhoneSelfieLeft, 0f, 89f, "%.0f 度", "手机（和相机）能向你的左侧（手机所在那侧）转多远。");
                    Slider("向你的右侧##phl", ref config.PhoneSelfieRight, PhoneDefaults.PhoneSelfieRight, 0f, 89f, "%.0f 度", "手机（和相机）能向你的右侧（横过面部）转多远。");
                    Slider("向上（面部以上）##phl", ref config.PhoneSelfieUp, PhoneDefaults.PhoneSelfieUp, 0f, 89f, "%.0f 度", "手机（和相机）能高于你的面部多少。");
                    Slider("向下（面部以下）##phl", ref config.PhoneSelfieDown, PhoneDefaults.PhoneSelfieDown, 0f, 89f, "%.0f 度", "手机（和相机）能低于你的面部多少。数值大（60-80）：放到腹部位置向上仰拍。");
                    ImGui.TextWrapped("仅镜头 —— 手臂和手机不动：");
                    Slider("镜头相对手机：朝你的面部##phc", ref config.PhoneCamToward, PhoneDefaults.PhoneCamToward, -0.8f, 0.8f, "%.3f m", "自拍相机从手机朝你的面部移动（+）或退到手机后方（-）。手臂不动。");
                    Slider("镜头相对手机：向上##phc", ref config.PhoneCamUp, PhoneDefaults.PhoneCamUp, -0.8f, 0.8f, "%.3f m", "自拍相机从手机向上（+）或向下（-）移动。手臂不动。");
                    Slider("镜头相对手机：画面右侧##phc", ref config.PhoneCamSide, PhoneDefaults.PhoneCamSide, -0.8f, 0.8f, "%.3f m", "自拍相机相对手机向你视角的右（+）或左（-）移动。手臂不动。");
                    Slider("镜头垂直向上##phc", ref config.PhoneCamHeight, PhoneDefaults.PhoneCamHeight, -0.5f, 0.5f, "%.3f m", "自拍 / 背面相机垂直向上（+）或向下（-）移动 —— 与地面平行，与手机怎么拿无关。按角色体型缩放。");
                    // your race / body as drawn: its own nudge on top (the others kept - each set while drawn as that race)
                    var raceKey = Objects.LocalPlayer is { } meNow ? DrawnRaceKey(meNow.Address) : null;
                    if(raceKey != null) {
                        ImGui.TextWrapped($"仅这个种族 / 体型（{raceKey}）—— 在上面基础上额外：");
                        var nudge = config.PhoneCamRace.TryGetValue(raceKey, out var had) ? had : Vector2.Zero;
                        float nx = nudge.X, ny = nudge.Y;
                        Slider($"{raceKey}：镜头向上##phrace", ref ny, 0f, -0.5f, 0.5f, "%.3f m", "垂直向上（+）或向下（-），仅在你以该种族 / 体型渲染时生效。按你的体型缩放。");
                        Slider($"{raceKey}：镜头在画面里向右##phrace", ref nx, 0f, -0.5f, 0.5f, "%.3f m", "画面中向右（+）或向左（-）（换手时镜像），仅对该种族 / 体型生效。按你的体型缩放。");
                        if(nx != nudge.X || ny != nudge.Y) {
                            if(MathF.Abs(nx) < 1e-5f && MathF.Abs(ny) < 1e-5f) config.PhoneCamRace.Remove(raceKey);
                            else config.PhoneCamRace[raceKey] = new Vector2(nx, ny);
                            changed = true;
                        }
                    }
                    if(config.PhoneCamRace.Count > 0) {
                        ImGui.TextDisabled("数值：" + string.Join(", ", System.Linq.Enumerable.Select(config.PhoneCamRace,
                            kv => System.FormattableString.Invariant($"{kv.Key} 上 {kv.Value.Y:+0.000;-0.000} 右 {kv.Value.X:+0.000;-0.000}"))));
                        if(ImGui.SmallButton("复制种族镜头数值")) ImGui.SetClipboardText("[种族镜头] " + string.Join("; ", System.Linq.Enumerable.Select(config.PhoneCamRace,
                            kv => System.FormattableString.Invariant($"{kv.Key}：上 {kv.Value.Y:0.###} 右 {kv.Value.X:0.###}"))));
                    }
                    Slider("坐下时：镜头下移##phc", ref config.PhoneSitDown, PhoneDefaults.PhoneSitDown, -0.5f, 0.8f, "%.3f m", "坐下时（/sit 坐椅、/groundsit 席地）：自拍 / 背面相机下移这么多（-：上移）。坐下时平滑过渡。");
                }
                if(Section("自拍 —— 手机握在哪里###phselfie", modeColour)) {
                    ImGui.TextWrapped("手机随手臂绕肩转动，回望你的脸。拖动鼠标可甩动（滚轮缩放镜头）：");
                    Slider("手臂伸直##phs", ref p.ArmStretch, dp.ArmStretch, 0.3f, 1.05f, "x%.2f", "持手机手臂的伸直程度（1：完全伸直）。数值越小手机越贴近身体。");
                    Slider("甩动中心：头部以上##phs", ref p.HoldUp, dp.HoldUp, -0.4f, 0.4f, "%.3f m", "拖动时手机绕其旋转、且相机注视的点 —— 大约在你的眼睛位置。");
                    Slider("甩动中心：向前##phs", ref p.HoldForward, dp.HoldForward, -0.4f, 0.4f, "%.3f m", "拖动时手机绕其旋转、且相机注视的点 —— 大约在你的眼睛位置。");
                }
            } else if(phoneEditMode == 1) {
                if(Section("背面 —— 镜头所在位置###phback", modeColour)) {
                    ImGui.TextWrapped("按「我」的方式被抱住（你看不到自己 —— 配对对象同样看到「我」）。镜头在你脸前方，随你的视线倾斜，朝你身后看：");
                    Slider("面部前方的距离##phb", ref p.BackOut, dp.BackOut, 0.05f, 1.5f, "%.2f m", "背面相机在你的面部前方多远。");
                    Slider("上 / 下##phb", ref p.HoldUp, dp.HoldUp, -0.5f, 0.5f, "%.3f m", "背面相机从你的面部向上（+）或向下（-）移动。");
                }
            } else if(phoneEditMode == 3) {
                if(Section("他人所见 —— 手机握在哪里###phseen", modeColour)) {
                    ImGui.TextWrapped("自拍时手机所在的位置（随鼠标甩动），可拉近 / 拉远和移动 —— 用于配对对象，以及自拍后切到「我」的你自己：");
                    Slider("手臂伸直##phw", ref p.ArmStretch, dp.ArmStretch, 0.3f, 1.05f, "x%.2f", "手臂的伸直程度（1：完全伸直）—— 手机随之朝面部靠拢或远离，与你自拍时的姿态一致。「同自拍」：与自拍时一样远。");
                    Slider("侧向移动（+ 为左侧）##phw", ref p.ShiftX, dp.ShiftX, -0.6f, 0.6f, "%.3f m", "手机向你的侧面移动。+ 为你的左侧（持手机那侧；右手时镜像）。");
                    Slider("向上移动##phw", ref p.ShiftY, dp.ShiftY, -0.6f, 0.6f, "%.3f m", "手机向上（+）或向下（-）移动。");
                    Slider("向前移动##phw", ref p.ShiftZ, dp.ShiftZ, -0.6f, 0.6f, "%.3f m", "手机向前伸出（+）或朝你退回（-）。");
                }
            } else {
                if(Section("我 —— 手机握在哪里（配对对象看到此设置）###phme", modeColour)) {
                    Slider("手机侧向（+ 为左侧）##phm", ref p.MeX, dp.MeX, -0.8f, 0.8f, "%.3f m", "手机相对你的头部向侧面。+ 为你的左侧（持手机那侧）。");
                    Slider("手机上移##phm", ref p.MeY, dp.MeY, -0.8f, 0.8f, "%.3f m", "手机相对你的头部向上。");
                    Slider("手机前伸##phm", ref p.MeZ, dp.MeZ, 0f, 1f, "%.3f m", "手机在你的面部前方。");
                    Slider("伸出的距离##phm", ref p.Distance, dp.Distance, 0.3f, 1.5f, "x%.2f", "把它拉近（手臂弯曲）或推远（手臂伸直）—— 保持角度。");
                    Slider("你的面部：头部以上##phm", ref p.HoldUp, dp.HoldUp, -0.4f, 0.4f, "%.3f m", "你的面部位置（「伸出的距离」使它指向哪里，以及屏幕朝哪边）。");
                    Slider("你的面部：向前##phm", ref p.HoldForward, dp.HoldForward, -0.4f, 0.4f, "%.3f m", "你的面部位置（「伸出的距离」使它指向哪里，以及屏幕朝哪边）。");
                }
            }
            ImGui.Spacing();

            // ---- the rest of this mode's: how it's held (not Back's - you're held as in "Me" there)
            if(phoneEditMode != 1 && Section($"{name}：手中的手机###phhand", otherColour)) {
                Slider("离开掌心##ph", ref p.PalmOut, dp.PalmOut, -0.1f, 0.2f, "%.3f m", "手机背面离开掌心的距离。");
                Slider("沿手指方向##ph", ref p.Along, dp.Along, -0.2f, 0.2f, "%.3f m", "手机沿手指上下滑动。");
                Slider("横向（朝拇指）##ph", ref p.Across, dp.Across, -0.2f, 0.2f, "%.3f m", "手机在掌面上横向滑动。");
                Slider("前后倾##ph", ref p.Pitch, dp.Pitch, -180f, 180f, "%.0f 度", "手机在手中的自身倾斜。");
                Slider("绕长轴转动##ph", ref p.Yaw, dp.Yaw, -180f, 180f, "%.0f 度", "手机在手中的自身转向。");
                Slider("屏幕平面旋转##ph", ref p.Roll, dp.Roll, -180f, 180f, "%.0f 度", "手机在手中平面旋转。");
            }
            if(phoneEditMode != 1 && Section($"{name}：手和手臂###pharm", otherColour)) {
                Slider("手前后倾##ph", ref p.HandTilt, dp.HandTilt, -180f, 180f, "%.0f 度", "整只手（含手机）倾斜。");
                Slider("手转动##ph", ref p.HandRoll, dp.HandRoll, -180f, 180f, "%.0f 度", "整只手（含手机）绕屏幕轴旋转。");
                Slider("腕在掌心后方##ph", ref p.WristBack, dp.WristBack, -0.1f, 0.3f, "%.3f m", "手臂把腕部指向手机后方的位置（随后手会被校正到该点）。");
                Slider("肩部随动##ph", ref p.ShoulderShare, dp.ShoulderShare, 0f, 1f, "%.2f", "肩部（锁骨）朝手的目标方向转动的程度 —— 向上、向前、横过。");
                Slider("肩部最大转动##ph", ref p.ShoulderMost, dp.ShoulderMost, 0f, 60f, "%.0f 度", "肩部最多转动多少。");
                Slider("肘部外展##ph", ref p.ElbowOut, dp.ElbowOut, -5f, 5f, "%.2f", "肘部弯曲方向：向侧面。");
                Slider("肘部向下##ph", ref p.ElbowDown, dp.ElbowDown, -5f, 5f, "%.2f", "肘部弯曲方向：向下。");
                Slider("肘部向后##ph", ref p.ElbowBack, dp.ElbowBack, -5f, 5f, "%.2f", "肘部弯曲方向：向后。");
                Slider("手指弯曲##ph", ref p.FingerBend, dp.FingerBend, 0f, 6f, "x%.2f", "手指包住手机的程度。");
                Slider("拇指弯曲##ph", ref p.ThumbBend, dp.ThumbBend, 0f, 6f, "x%.2f", "拇指弯曲程度。");
                Slider("拇指横移##ph", ref p.ThumbAcross, dp.ThumbAcross, -3f, 3f, "%.2f", "拇指在手机上横向移动。");
            }
            if(phoneEditMode != 1 && Section($"{name}：手腕和扭转（手臂不动）###phwrist", otherColour)) {
                ImGui.TextWrapped("每一根只转动自己那一段 —— 手腕和绕前臂旋转带动整只手（手指和手机跟着动），上臂旋转只动那根骨头；手臂其余部分不动：");
                Slider("腕部前后弯##ph", ref p.WristBend, dp.WristBend, -180f, 180f, "%.0f 度", "手在腕部弯曲，向后（朝手背）或向前（朝掌心）。手臂不动。");
                Slider("腕部侧弯##ph", ref p.WristSide, dp.WristSide, -180f, 180f, "%.0f 度", "手在腕部侧向弯曲（朝拇指或小指）。手臂不动。");
                Slider("前臂扭转##ph", ref p.ForeTwist, dp.ForeTwist, -180f, 180f, "%.0f 度", "前臂绕自身长度扭转，手（含手指、手机）随之转动 —— 肘和上臂不动，腕部位置不变。");
                Slider("上臂扭转（单独）##ph", ref p.UpperTwist, dp.UpperTwist, -180f, 180f, "%.0f 度", "上臂绕自身长度扭转 —— 只转上臂（含皮肤）：肩、肘、前臂、手和手机都不动。");
                Slider("腕部扭转##ph", ref p.WristTwist, dp.WristTwist, -180f, 180f, "%.0f 度", "手绕自身长度扭转（掌心朝上 / 朝下）。手臂不动。");
            }
            if(phoneEditMode != 1 && Section($"{name}：头和眼睛###phlook", otherColour, false)) {
                changed |= ImGui.Checkbox("头转向手机##ph", ref p.Look);
                Slider("上半身分担##ph", ref p.ChestShare, dp.ChestShare, 0f, 1f, "%.2f", "上半身朝手机扭转的程度。");
                Slider("颈部承担##ph", ref p.NeckShare, dp.NeckShare, 0f, 1f, "%.2f", "颈部承担多少转动（其余由头部完成）。");
                Slider("头部最大转动##ph", ref p.LookMost, dp.LookMost, 0f, 180f, "%.0f 度", "头部最多转动多少。");
                Slider("眼睛位置：向上##ph", ref p.EyesUp, dp.EyesUp, -0.3f, 0.3f, "%.3f m", "眼睛在你头部的位置（相对头骨）—— 用来对准手机 / 相机。");
                Slider("眼睛位置：向前##ph", ref p.EyesForward, dp.EyesForward, -0.3f, 0.3f, "%.3f m", "眼睛在你头部的位置（相对头骨）—— 用来对准手机 / 相机。");
                changed |= ImGui.Checkbox("眼睛也看向它##ph", ref p.Eyes);
                Slider("眼睛最大转动##ph", ref p.EyesMost, dp.EyesMost, 0f, 45f, "%.0f 度", "眼睛最多转动多少。");
                ImGui.TextDisabled("自拍时眼睛直视镜头（其余模式看手机）。");
            }
            ImGui.Spacing();
            if(ImGui.Button($"重置 {name}##phone")) {
                SetEditPose(phoneEditMode, dp);
                changed = true;
            }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip($"把 {name} 的所有设置恢复默认（其他模式保持不变）。");
            ImGui.SameLine();
            if(ImGui.Button("复制数值##phone")) {
                var c = config;
                var colour = c.PhoneCaseColor ?? new Vector3(1f, 0.74545455f, 0.9884299f);
                string Pose(string label, PhonePose q) =>
                    System.FormattableString.Invariant($"[{label}] palmOut {q.PalmOut:0.###} along {q.Along:0.###} across {q.Across:0.###} pitch {q.Pitch:0.#} yaw {q.Yaw:0.#} roll {q.Roll:0.#} ") +
                    System.FormattableString.Invariant($"handTilt {q.HandTilt:0.#} handRoll {q.HandRoll:0.#} wrist {q.WristBack:0.###} elbow {q.ElbowOut:0.##}/{q.ElbowDown:0.##}/{q.ElbowBack:0.##} wristTurn {q.WristBend:0.#}/{q.WristSide:0.#}/{q.WristTwist:0.#} armTwist {q.UpperTwist:0.#}/{q.ForeTwist:0.#} fingers {q.FingerBend:0.##} thumb {q.ThumbBend:0.##}/{q.ThumbAcross:0.##} ") +
                    System.FormattableString.Invariant($"shoulder {q.ShoulderShare:0.##}/{q.ShoulderMost:0} me {q.MeX:0.###}/{q.MeY:0.###}/{q.MeZ:0.###} shift {q.ShiftX:0.###}/{q.ShiftY:0.###}/{q.ShiftZ:0.###} far {q.Distance:0.##} held {q.HoldUp:0.###}/{q.HoldForward:0.###} stretch {q.ArmStretch:0.##} reach {q.Reach:0.###} backOut {q.BackOut:0.###} ") +
                    System.FormattableString.Invariant($"look {(q.Look ? 1 : 0)} chest {q.ChestShare:0.##} neck {q.NeckShare:0.##} most {q.LookMost:0} eyesAt {q.EyesUp:0.###}/{q.EyesForward:0.###} eyes {(q.Eyes ? 1 : 0)} eyesMost {q.EyesMost:0}\n");
                ImGui.SetClipboardText(
                    Pose("Selfie", c.PhoneSelfie) + Pose("向后", c.PhoneBack) + Pose("Me", c.PhoneMe) + Pose("Seen", c.PhoneSeen) +
                    System.FormattableString.Invariant($"[shared] size {c.PhoneSize:0.###} cam {c.PhoneCamToward:0.###}/{c.PhoneCamUp:0.###}/{c.PhoneCamSide:0.###} height {c.PhoneCamHeight:0.###} limits L{c.PhoneSelfieLeft:0}/R{c.PhoneSelfieRight:0}/U{c.PhoneSelfieUp:0}/D{c.PhoneSelfieDown:0} lowFar {c.PhoneSelfieLowFar:0.##} hideHand {(c.PhoneHideHand ? 1 : 0)} ") +
                    System.FormattableString.Invariant($"case {colour.X:0.###}/{colour.Y:0.###}/{colour.Z:0.###}"));
            }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("复制全部手机设置 —— 四套全都在内 —— 粘贴给我就能把它们设为默认。");
            return changed;
        }

        private void DrawOnlineCount() {
            plugin.KeepOnlineCount();
            ImGui.TextDisabled("已连接的同步：");
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(0.5f, 1f, 0.5f, 1f), plugin.onlineText);
            ImGui.SameLine();
            if(ImGui.SmallButton("刷新##online")) plugin.AskOnline();
            ImGui.Spacing();
        }

        private static float Width => ImGui.GetContentRegionAvail().X * 0.55f;

        private bool Grab(Settings config) {
            var changed = false;
            changed |= ImGui.Checkbox("在身体上挑选部位", ref config.MeshPick);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("按鼠标在身体真实皮肤上的位置精确抓取 / 拍打（从模型读出）\n" +
                "而不是用圆圈。皮肤未知处仍用圆圈。");
            if(config.MeshPick) {
                ImGui.Indent();
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat("取点距离", ref config.PickDistance, 4f, 60f, "%.0f px");
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("鼠标离皮肤点多近才能抓到（像素，默认 48）。");
                ImGui.Unindent();
            }
            changed |= ImGui.Checkbox("显示圆圈", ref config.ShowCircles);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("关闭：不绘制任何东西，但仍然能抓和拍同样的位置。");
            changed |= ImGui.Checkbox("抓取表面（测试）", ref config.WorldGrabTest);
            changed |= ImGui.Checkbox("用手抓", ref config.UseHands);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("按住某个部位，你的角色就会用手去抓它（配合组键则是双手）。\n" +
                "超出你手臂的范围：改用普通抓取。");
            if(config.UseHands) {
                changed |= ImGui.Checkbox("……太远了：先走过去", ref config.GrabApproach);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("抓住手臂够不到的人时（按住按钮）：你会走过去，手抓住对方。\n按任意移动键即中断。");
                changed |= ImGui.Checkbox("用手拍", ref config.HandSlaps);
            }
            ImGui.Spacing();
            ImGui.TextDisabled("对象");
            changed |= ImGui.Checkbox("自己", ref config.Self);
            ImGui.SameLine();
            changed |= ImGui.Checkbox("其他角色", ref config.Others);
            ImGui.Spacing();
            ImGui.TextDisabled("触感");
            ImGui.SetNextItemWidth(Width);
            changed |= Percent("力度", ref config.Strength, 0.1f, 1.5f, "拍打的力度和抓取的拉力。");
            ImGui.SetNextItemWidth(Width);
            changed |= Percent("拉伸上限", ref config.PullLimit, 0.2f, 2.5f, "抓取能把部位拉伸多远才停止。");
            ImGui.SetNextItemWidth(Width);
            if(config.Bounce > 1f) { config.Bounce = 1f; changed = true; }
            changed |= Percent("回弹速度", ref config.Bounce, 0.25f, 1f, "100%：快速紧绷的抖动；更低：更慢、更沉的晃动。");
            return changed;
        }

        private bool Parts(Settings config) {
            var changed = false;
            changed |= ImGui.Checkbox("臀部", ref config.Butt);
            ImGui.SameLine();
            changed |= ImGui.Checkbox("胸部", ref config.Breasts);
            ImGui.SameLine();
            if(ImGui.Checkbox("原版腹部", ref config.Belly)) { if(config.Belly) config.RueBelly = false; changed = true; }
            ImGui.SameLine();
            if(ImGui.Checkbox("原版大腿", ref config.Thighs)) { if(config.Thighs) config.ThighJiggleBones = false; changed = true; }
            changed |= ImGui.Checkbox("阴茎", ref config.Penis);
            ImGui.SameLine();
            changed |= ImGui.Checkbox("睾丸", ref config.Balls);
            ImGui.SameLine();
            changed |= ImGui.Checkbox("头发", ref config.Hair);
            if(Settings.LooseGrabOn) {
                changed |= ImGui.Checkbox("耳部", ref config.Ears);
                changed |= ImGui.Checkbox("尾巴", ref config.Tail);
            }
            if(ImGui.Checkbox("Rue 腹部", ref config.RueBelly)) { if(config.RueBelly) config.Belly = false; changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("用腹部自身的软骨骼（iv_fukubu_phys）代替下段脊椎。");
            ImGui.SameLine();
            if(ImGui.Checkbox("大腿晃动骨骼", ref config.ThighJiggleBones)) { if(config.ThighJiggleBones) config.Thighs = false; changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("用大腿内部的软骨骼（iv_daitai_phys）代替大腿骨。");
            if(plugin.missingBones.Count > 0)
                ImGui.TextColored(new Vector4(1f, 0.6f, 0.3f, 1f), "不在骨骼里（无法移动）：" + string.Join(", ", plugin.missingBones));
            return changed;
        }

        private bool Walking(Settings config) {
            var changed = false;
            changed |= ImGui.Checkbox("牵手同行", ref config.LeadByHand);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("牵着别人走开时：在你的屏幕上，对方会跟着走在你身旁。");
            if(config.LeadByHand) {
                ImGui.Indent();
                changed |= ImGui.Checkbox("让随行的 NPC 不受距离限制", ref config.KeepNpcsInView);
                if(config.KeepNpcsInView) changed |= ImGui.Checkbox("……传送时也一样", ref config.NpcsThroughTeleports);
                changed |= ImGui.Checkbox("测试：未同步的玩家也按配对处理（仅本机）", ref config.LeadStrangersTest);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("用于未同步时的测试：你可以抓、拍、牵引和给任意玩家上锁链 ——\n他们的真实角色会像配对一样被我们抱住、带着走。只有你看得到 —— 发布前记得关掉。");
                ImGui.Unindent();
            }
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.TextUnformatted("你的测试复制体（仅本机可见）");
            if(plugin.testClone == 0) {
                if(ImGui.Button("做一个我的复制体##testclone")) plugin.SpawnTestClone();
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("一个你的 NPC 复制体 —— 外观和模组都一致 —— 用来抓、牵手、上锁链或拍摄。\n不会发送任何数据：只有你看得到。");
            } else {
                if(ImGui.Button("移除复制体##testclone")) plugin.RemoveTestClone();
                ImGui.SameLine();
                if(ImGui.Button("把它放回这里##testclone")) plugin.PlaceTestClone();
            }
            ImGui.SetNextItemWidth(Width);
            if(ImGui.Combo("位置##testclone", ref plugin.TestCloneSpot, TestCloneSpots, TestCloneSpots.Length)) plugin.PlaceTestClone();
            ImGui.SetNextItemWidth(Width);
            if(ImGui.SliderFloat("距离（米）##testclone", ref plugin.TestCloneDistance, 0.2f, 3f, "%.2f")) plugin.PlaceTestClone();
            if(plugin.testClone != 0) {
                // (moved and turned on top of where it's put - drag, or Ctrl+click to type)
                ImGui.SetNextItemWidth(Width * 0.32f); ImGui.DragFloat("##tcx", ref plugin.TestCloneOffset.X, 0.1f, 0f, 0f, "left %.1f cm"); ImGui.SameLine();
                ImGui.SetNextItemWidth(Width * 0.32f); ImGui.DragFloat("##tcy", ref plugin.TestCloneOffset.Y, 0.1f, 0f, 0f, "up %.1f cm"); ImGui.SameLine();
                ImGui.SetNextItemWidth(Width * 0.32f); ImGui.DragFloat("移动##tcz", ref plugin.TestCloneOffset.Z, 0.1f, 0f, 0f, "fwd %.1f cm");
                ImGui.SetNextItemWidth(Width * 0.32f); ImGui.DragFloat("##tcrx", ref plugin.TestCloneTurn.X, 0.2f, -180f, 180f, "tip %.1f\u00b0"); ImGui.SameLine();
                ImGui.SetNextItemWidth(Width * 0.32f); ImGui.DragFloat("##tcry", ref plugin.TestCloneTurn.Y, 0.2f, -180f, 180f, "turn %.1f\u00b0"); ImGui.SameLine();
                ImGui.SetNextItemWidth(Width * 0.32f); ImGui.DragFloat("旋转##tcrz", ref plugin.TestCloneTurn.Z, 0.2f, -180f, 180f, "roll %.1f\u00b0");
                if(ImGui.Button("重置 移动 / 旋转##testclone")) { plugin.TestCloneOffset = Vector3.Zero; plugin.TestCloneTurn = Vector3.Zero; }
                if(ImGui.Button("锁定到我的动画##testclone")) plugin.LockTestCloneAnim();
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("它做你现在正在做的事，并保持在这个动作里");
                if(plugin.testCloneAnim != 0) { ImGui.SameLine(); if(ImGui.Button("放开它##testcloneanim")) plugin.FreeTestCloneAnim(); }
                ImGui.Checkbox("冻结它的动画##testclonefreeze", ref plugin.testCloneFrozen);
                if(!plugin.fightDummyOn) { if(ImGui.Button("和复制体对打##testclone")) plugin.FightDummyStart(); }
                else if(ImGui.Button("停止对打##testclone")) plugin.FightCommand("leave");
                ImGui.SameLine();
                ImGui.Checkbox("它会还手##testclone", ref plugin.FightDummyHitsBack);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("复制体会时不时挥拳打你（也会格挡）—— 方便测试被击中、踉跄和击倒。\n另：目标选为复制体时 /slappy fight。");
            }
            if(plugin.testCloneNote.Length > 0) ImGui.TextDisabled(plugin.testCloneNote);
            return changed;
        }

        private bool Leash(Settings config) {
            var changed = false;
            ImGui.SetNextItemWidth(Width);
            changed |= LeashSpots(config);
            ImGui.Spacing();
            changed |= ImGui.Checkbox("锁链音效", ref config.SoundLeash);
            ImGui.SameLine();
            ImGui.SetNextItemWidth(Width * 0.7f);
            changed |= Percent("音量##sound", ref config.SoundVolume, 0f, 2f, "叠加在游戏本身音效音量之上。");
            ImGui.Spacing();
            ImGui.SetNextItemWidth(Width);
            changed |= Percent("锁链大小", ref config.LeashSize, 0.5f, 2f, "整条锁链 —— 链条、扣环和握把 —— 放大或缩小（长度也随之变化）。");
            ImGui.SetNextItemWidth(Width);
            changed |= Percent("链条粗细", ref config.LeashThickness, 0.3f, 3f, "链条的链节变粗或变细（长度不变）。");
            ImGui.TextDisabled($"锁链长度现在是：{1.314f * config.LeashSize:0.00} m");
            ImGui.Spacing();
            changed |= ImGui.Checkbox("锁链窗口", ref config.LeashWindow);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("给别人挂上锁链时打开：谁在哪条锁链上（拖动可挪动它们）。\n/slappy leashes 也能打开。");
            changed |= ImGui.Checkbox("拉扯", ref config.LeashYank);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("点击锁链上的人：拉一下 —— 对方身体会被拽向你的手\n（你在走时还会向你迈一步）。");
            if(config.LeashYank) {
                ImGui.Indent();
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat("被拽过来", ref config.LeashYankBend, 0f, 70f, "%.0f 度");
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat("被拉一步", ref config.LeashYankStep, 0f, 1f, "%.2f m");
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat("手臂猛然收回", ref config.LeashYankArm, 0f, 60f, "%.0f 度");
                changed |= ImGui.Checkbox("踉跄动画", ref config.LeashYankAnimOn);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("被拉时播放游戏自带的动画 —— 硬着陆踉跄（普通/受伤），除非下面另选了别的。");
                if(config.LeashYankAnimOn) {
                    ImGui.SameLine();
                    ImGui.TextDisabled(plugin.YankAnimName());
                    ImGui.SetNextItemWidth(Width);
                    ImGui.InputText("查找动画##yankfind", ref yankFind, 64);
                    if(ImGui.IsItemHovered()) ImGui.SetTooltip("动画名字的一部分（例如 landing、damage、stagger、knock）—— 「试试」会在你锁链上的第一个对象上播放\n（没有则用目标，再没有则用你）；「采用」会把它设为拉扯动画。");
                    if(yankFind.Length >= 2) {
                        // (EndChild always - even when the box is scrolled out of sight and BeginChild says no: skipped, it
                        // broke the window - it jumped back to the top, with an error, every frame)
                        if(ImGui.BeginChild("##yankanims", new Vector2(0, 150 * UiScale), true))
                            foreach(var (id, key) in plugin.FindAnimations(yankFind, 60)) {
                                if(ImGui.SmallButton($"试##t{id}")) plugin.TryAnimation(id);
                                ImGui.SameLine();
                                if(ImGui.SmallButton($"使用##u{id}")) { config.LeashYankAnim = key; changed = true; }
                                ImGui.SameLine();
                                ImGui.TextUnformatted($"{key}（{id}）");
                            }
                        ImGui.EndChild();
                    }
                    if(config.LeashYankAnim != "normal/damage" && ImGui.SmallButton("回到普通/受伤")) { config.LeashYankAnim = "normal/damage"; changed = true; }
                }
                ImGui.Unindent();
            }
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("挂上距离", ref config.LeashReach, 0.6f, 4f, "%.2f m");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("给别人挂锁链时（按键，或 Ctrl / Alt + 点击）：只对离你这么近的人生效。");
            changed |= ImGui.Checkbox("个子高的会为锁链弯腰", ref config.LeashBend);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("比挂锁链的人更高时，会朝伸向自己喉咙的手弯下腰\n（个子越高弯得越多）—— 挂好后重新站直。");
            if(config.LeashBend) {
                ImGui.Indent();
                changed |= ImGui.Checkbox("不管身高差多少", ref config.LeashBendAlways);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("仅用于试用：即使不比对方高也整段弯下。");
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat("最大弯曲", ref config.LeashBendMax, 0f, 80f, "%.0f 度");
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat("完全弯下所需高差", ref config.LeashBendRange, 0.05f, 1.2f, "%.2f m");
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("脖子比持链者高出这么多时完全弯下（更少则弯得更少）。");
                ImGui.SetNextItemWidth(Width);
                changed |= Percent("头部回抬", ref config.LeashBendHead, 0f, 1f, "头部回抬多少以抵消弯身 —— 看着对方，而不是地面。");
                ImGui.SetNextItemWidth(Width);
                changed |= Percent("手臂保持下垂", ref config.LeashBendArmsHang, 0f, 1f, "100%：身体弯曲时手臂保持原来的下垂姿态（肩部随之移动）；\n0%：手臂随身体一起摆动。");
                ImGui.Unindent();
            }
            if(ImGui.CollapsingHeader("拿着空锁链的姿势")) {
                if(config.CarryPalmRoll is not { Length: 2 }) config.CarryPalmRoll = new[] { 77f, -16f };
                if(config.CarryWristUp is not { Length: 2 }) config.CarryWristUp = new[] { -53f, 0f };
                if(config.CarryWristIn is not { Length: 2 }) config.CarryWristIn = new[] { -29f, -22f };
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat("上臂外展", ref config.CarryUpperOut, -30f, 60f, "%.1f 度");
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat("上臂前伸", ref config.CarryUpperForward, -30f, 80f, "%.1f 度");
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat("前臂内收", ref config.CarryForeIn, -40f, 60f, "%.1f 度");
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("两只前臂互相内旋（负值为外旋）。");
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat("前臂抬起", ref config.CarryForeUp, -40f, 70f, "%.1f 度");
                for(var hand = 0; hand < 2; hand++) {
                    ImGui.TextDisabled(hand == 0 ? "握把的手（右）" : "夹扣的手（左）");
                    ImGui.SetNextItemWidth(Width);
                    changed |= ImGui.SliderFloat($"掌心朝上##roll{hand}", ref config.CarryPalmRoll[hand], -90f, 180f, "%.0f 度");
                    if(ImGui.IsItemHovered()) ImGui.SetTooltip("0：掌心朝向另一只手；90：朝上；-90：朝下；180：朝外。");
                    ImGui.SetNextItemWidth(Width);
                    changed |= ImGui.SliderFloat($"手腕向上弯##up{hand}", ref config.CarryWristUp[hand], -70f, 70f, "%.0f 度");
                    ImGui.SetNextItemWidth(Width);
                    changed |= ImGui.SliderFloat($"手腕向内弯##in{hand}", ref config.CarryWristIn[hand], -60f, 60f, "%.0f 度");
                }
                if(ImGui.Button("重置##carry")) {
                    config.CarryUpperOut = 21.2f; config.CarryUpperForward = 15.6f; config.CarryForeIn = 8.4f; config.CarryForeUp = 6.2f;
                    config.CarryPalmRoll = new[] { 77f, -16f }; config.CarryWristUp = new[] { -53f, 0f }; config.CarryWristIn = new[] { -29f, -22f };
                    changed = true;
                }
            }
            ImGui.Spacing();
            if(ImGui.CollapsingHeader("锁链外观（金属质感）")) changed |= SkinTuner(config);
            if(ImGui.CollapsingHeader("锁链类型（挂在哪里）")) {
                void Slider(string label, ref float value, float min, float max, string format = "%.3f m") { ImGui.SetNextItemWidth(Width); changed |= ImGui.SliderFloat(label, ref value, min, max, format); }
                ImGui.TextDisabled("肛塞");
                Slider("髋关节后移##plug", ref config.LeashPlugBack, -0.05f, 0.2f);
                Slider("向下##plug", ref config.LeashPlugDown, -0.1f, 0.15f);
                Slider("上翘##plug", ref config.LeashPlugTilt, -1f, 2f, "%.2f");
                ImGui.TextDisabled("乳链");
                Slider("离开尖端##nip", ref config.LeashNippleOut, -0.03f, 0.1f);
                Slider("向下##nip", ref config.LeashNippleDown, -0.05f, 0.05f);
                Slider("离开皮肤（选点处）##nip", ref config.LeashNippleSkinOut, -0.02f, 0.05f, "%.3f");
                ImGui.TextDisabled("手铐（从髋部连出）");
                Slider("身后：后移##cuff", ref config.LeashCuffBackOut, 0f, 0.35f);
                Slider("身后：上移##cuff", ref config.LeashCuffBackUp, -0.2f, 0.3f);
                Slider("身前：前伸##cuff", ref config.LeashCuffFrontOut, 0f, 0.45f);
                Slider("身前：上移##cuff", ref config.LeashCuffFrontUp, -0.2f, 0.4f);
                ImGui.TextDisabled("阴茎环");
                Slider("沿柱方向##ring", ref config.LeashRingAlong, 0f, 1f, "%.2f");
                Slider("环大小##ring", ref config.LeashRingSize, 0.3f, 3f, "%.2fx");
                ImGui.TextDisabled("扣在胯部（贞操）");
                Slider("向前伸出##crotch", ref config.LeashCrotchOut, -0.05f, 0.12f);
                Slider("向下##crotch", ref config.LeashCrotchDown, -0.08f, 0.08f);
                ImGui.TextDisabled("挂在宠物上");
                Slider("离开皮肤##minion", ref config.LeashMinionOut, -0.02f, 0.05f, "%.3f");
                changed |= ImGui.Checkbox("跪下挂上（位置太低时）##minion", ref config.LeashKneel);
                if(config.LeashKneel) Slider("……低于你的手这么多时##minion", ref config.LeashKneelBelow, 0.1f, 1.2f);
                ImGui.TextDisabled("崩溃测试");
                changed |= ImGui.Checkbox("锁链替身：换成一个别的普通宠物（不用我们的文件）##vanilla", ref config.LeashVanillaTest);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("仅供测试：新锁链会变成别的普通宠物（没有绳子，也不是发条利维坦）——\n如果这样在水里依然崩溃，那问题就不在我们的锁链文件。");
                ImGui.TextDisabled("可伸缩");
                Slider("绳可伸出到##ret", ref config.LeashRetractMax, 0.5f, 8f, "%.1f m");
                Slider("卷盘大小##ret", ref config.LeashReelSize, 0.3f, 3f, "%.2fx");
            }
            ImGui.Spacing();
            ImGui.TextUnformatted("手中的把手");
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("手环长度", ref config.LeashHandleLength, 0.3f, 1.5f, "x%.2f");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip($"手柄圈更短 / 更长（现在 {21.5f * config.LeashHandleLength:0} cm）。");
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("手环宽度", ref config.LeashHandleWidth, 0.5f, 3f, "x%.2f");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip($"手柄圈更窄 / 更宽（现在宽 {8.5f * config.LeashHandleWidth:0.0} cm）。");
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("带子宽度", ref config.LeashHandleThick, 0.5f, 6f, "x%.1f");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("把手环的带子加厚加宽（模型本身是一条薄扁带）。");
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("把手旋转", ref config.LeashHandleTwist, -90f, 90f, "%.0f 度");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("把手在拳中绕自身长度方向旋转。");
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("握在拳中：从掌心向外", ref config.LeashGripOut, -0.03f, 0.06f, "%.3f m");
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("握在拳中：朝指尖方向", ref config.LeashGripAlong, -0.05f, 0.06f, "%.3f m");
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("握在拳中：朝拇指方向", ref config.LeashGripSide, -0.05f, 0.05f, "%.3f m");
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("手指卷握程度", ref config.LeashGripCurl, -20f, 70f, "%.0f 度");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("手指比平常握得更紧多少。");
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("拇指压握程度", ref config.LeashThumbCurl, -60f, 80f, "%.0f 度");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("拇指压到手指上方（负值为更靠外）。");
            ImGui.Spacing();
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("不贴身体", ref config.LeashClearance, 0f, 0.5f, "%.3f m");
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("扣件前移", ref config.LeashClipForward, -0.05f, 0.2f, "%.3f m");
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("扣件下移", ref config.LeashClipDown, -0.1f, 0.15f, "%.3f m");
            changed |= ImGui.Checkbox("环沿颈圈滑动", ref config.LeashRingSlides);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("扣件沿脖子滑向拉扯的手 —— 被牵在你前面时它位于脖子后方，\n这样链条不会从对方身体里穿回来。关闭：始终在喉咙处。");
            if(config.LeashRingSlides) {
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat("扣件后移", ref config.LeashClipBack, 0f, 0.2f, "%.3f m");
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("滑到脖子后方时：环位于颈骨之后多远。");
            }
            return changed;
        }

        private bool Advanced(Settings config) {
            var changed = false;
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("可达距离", ref config.MaxDistance, 1.5f, 12f, "%.1f m");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("镜头能离角色多远（按角色体型缩放）。");
            ImGui.SetNextItemWidth(Width);
            var ms = (int)MathF.Round(config.ClickTime * 1000);
            if(ImGui.SliderInt("拍 / 抓判定时间", ref ms, 80, 500, "%d 毫秒")) { config.ClickTime = ms / 1000f; changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("点击短于此值算拍；按得更久则抓。");
            ImGui.SetNextItemWidth(Width);
            var cm = Plugin.HandDistanceLocked ? Plugin.LockedHandDistance * 100 : config.HandDistance * 100;
            ImGui.BeginDisabled(Plugin.HandDistanceLocked);
            if(ImGui.SliderFloat("手部距离", ref cm, Plugin.HandCloser * 100, Plugin.HandFurther * 100, "%+.1f cm")) { config.HandDistance = cm / 100; changed = true; }
            ImGui.EndDisabled();
            ImGui.Spacing();
            if(ImGui.Checkbox("日志", ref config.DebugLog)) { LoggingOn = config.DebugLog; changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("把一切都写进日志（关闭时只记错误）。任何人都能用 /slappy debug 打开。");
            // (always clickable: greyed out with logging off, a ticked box couldn't be unticked)
            changed |= ImGui.Checkbox("性能计时", ref config.PerfLog);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("每帧各步骤的耗时，每隔几秒记录一次（仅在日志开启时）。");
            ImGui.Spacing();
            if(ImGui.Button("调参……")) plugin.tuningWindow.Toggle();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("每个部位的每个数值，可实时试值（/slappy tuning）。");
            ImGui.SameLine();
            if(ImGui.Button("地面监视")) plugin.StartFloorProbe();
            ImGui.SameLine();
            if(ImGui.Button(plugin.frozen != 0 ? "解冻目标" : "冻结目标（测试）")) plugin.ToggleFreezeTest();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("/slappy freeze：阻止游戏在你的屏幕上移动你的目标（其他玩家）—— 聊天栏会告诉你是否生效。");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("/slappy floor：记录你脚下变化的东西（路面 / 水面）—— 开 / 关。");
            return changed;
        }

        /// <summary>The six spots the leashed walk at: drawn round you, each one's angle and distance.</summary>
        private bool LeashSpots(Settings config) {
            var changed = false;
            if(config.LeashSpotAngle is not { Length: 6 }) { config.LeashSpotAngle = new[] { 28f, 76f, 109f, 38f, 75f, 110f }; changed = true; }
            if(config.LeashSpotDistance is not { Length: 6 }) { config.LeashSpotDistance = new[] { 1.15f, 1.36f, 1.72f, 1.44f, 1.65f, 1.74f }; changed = true; }
            if(config.LeashFrontAngle is not { Length: 6 }) { config.LeashFrontAngle = new[] { 20f, 46f, 70f, 20f, 46f, 70f }; changed = true; }
            if(config.LeashFrontDistance is not { Length: 6 }) { config.LeashFrontDistance = new[] { 1.45f, 1.20f, 1.58f, 1.45f, 1.20f, 1.58f }; changed = true; }
            ImGui.TextUnformatted("模式：");
            ImGui.SameLine();
            changed |= ImGui.RadioButton("被拉到身后", ref config.LeashMode, 0);
            ImGui.SameLine();
            changed |= ImGui.RadioButton("被牵在身前", ref config.LeashMode, 1);
            ImGui.SameLine();
            changed |= ImGui.RadioButton("自由模式", ref config.LeashMode, 2);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("/slappy cpose 在几种之间切换。每个模式有自己的位置点 —— 下面这些属于此处选中的模式。");
            var front = config.LeashMode == 1;
            var angles = front ? config.LeashFrontAngle : config.LeashSpotAngle;
            var distances = front ? config.LeashFrontDistance : config.LeashSpotDistance;
            if(front) {
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat("手臂前伸", ref config.LeashFrontArm, 0f, 70f, "%.0f 度");
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("把他们牵在身前时：持链的手臂在肩部向前摆。");
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat("前臂抬起", ref config.LeashFrontForearm, 0f, 70f, "%.0f 度");
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("……前臂在肘部再向上弯这么多。");
            }
            changed |= ImGui.Checkbox("显示位置点", ref config.LeashShowSpots);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("在你周围地面画出六个位置点：蓝色是左手的，橙色是右手的，\n有人在那条锁链上时会变亮（并用白线连到其真实位置）。");
            ImGui.SameLine();
            changed |= ImGui.Checkbox("立刻把他们放上去", ref config.LeashPlaceNow);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("被牵的人会直接走到自己的位置点上并留在那里，站立时也一样，朝向你这边 ——\n方便你在调整时预览效果。关闭：只有你走时才会被拉过去。");
            changed |= ImGui.Checkbox("按被牵者体型缩放", ref config.LeashScaleByBody);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("锁链随被牵者变大 / 变小（种族和身高 —— 站立时脖子的高度），\n他们的位置点也相应更近 / 更远。");
            if(config.LeashScaleByBody) {
                ImGui.SetNextItemWidth(Width);
                changed |= ImGui.SliderFloat("基准脖高", ref config.LeashBodyHeight, 0.8f, 2f, "%.2f m");
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("脖子高度为此值的人拿到的锁链是原始大小（位置点也按设定值）。");
                foreach(var line in plugin.leashLines)
                    ImGui.TextDisabled($"  {plugin.NameOf(line.Actor)}: {plugin.LeashBodyScaleKnown(line.Actor) * 100:0}%");
            }
            ImGui.SetNextItemWidth(Width);
            changed |= ImGui.SliderFloat("保持间距", ref config.LeashKeepApart, 0.2f, 1.2f, "%.2f m");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("两个被牵者（或一个和你）能站多近 —— 即这些环的大小。");
            ImGui.TextDisabled(front ? "角度：从你的正前方绕向那只手的一侧（负值：越过正前方）。\n距离：他们被牵引到你前方多远。"
                : "角度：从你的正后方绕向那只手的一侧（负值：越过正后方）。\n距离：小于该值时他们原地不动，大于则被你拉过来。");
            plugin.leashSpotHovered = -1;
            var hovered = -1;
            if(ImGui.BeginTable("##leashspots", 3, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.RowBg)) {
                ImGui.TableSetupColumn("位置", ImGuiTableColumnFlags.WidthFixed, 40);
                ImGui.TableSetupColumn("角度");
                ImGui.TableSetupColumn("距离");
                ImGui.TableHeadersRow();
                for(var i = 0; i < 6; i++) {
                    var side = i / 3;
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.TextColored(side == 0 ? new Vector4(0.35f, 0.75f, 1f, 1f) : new Vector4(1f, 0.55f, 0.35f, 1f), $"{(side == 0 ? "L" : "R")}{i % 3 + 1}");
                    var rowHovered = ImGui.IsItemHovered();
                    ImGui.TableNextColumn();
                    ImGui.SetNextItemWidth(-1);
                    changed |= ImGui.SliderFloat($"##angle{i}", ref angles[i], -90f, 180f, "%.0f 度");
                    rowHovered |= ImGui.IsItemHovered() || ImGui.IsItemActive();
                    ImGui.TableNextColumn();
                    ImGui.SetNextItemWidth(-1);
                    changed |= ImGui.SliderFloat($"##distance{i}", ref distances[i], 0.3f, 2.5f, "%.2f m");
                    rowHovered |= ImGui.IsItemHovered() || ImGui.IsItemActive();
                    if(rowHovered) hovered = i;
                }
                ImGui.EndTable();
            }
            plugin.leashSpotHovered = hovered;
            var chain = 1.314f * config.LeashSize;
            for(var i = 0; i < 6; i++)
                if(distances[i] > chain + 0.25f) {
                    ImGui.TextColored(new Vector4(1f, 0.6f, 0.3f, 1f), $"有些挂点比链条能够到的还远（{chain:0.00} m）—— 会被拉长。");
                    break;
                }
            if(ImGui.Button("左手的镜像到右手")) {
                for(var i = 0; i < 3; i++) { angles[3 + i] = angles[i]; distances[3 + i] = distances[i]; }
                changed = true;
            }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("右手的位置点设为左手的镜像。");
            ImGui.SameLine();
            if(ImGui.Button("右手镜像到左手")) {
                for(var i = 0; i < 3; i++) { angles[i] = angles[3 + i]; distances[i] = distances[3 + i]; }
                changed = true;
            }
            ImGui.SameLine();
            if(ImGui.Button("重置##spots")) {
                if(front) {
                    config.LeashFrontAngle = new[] { 20f, 46f, 70f, 20f, 46f, 70f };
                    config.LeashFrontDistance = new[] { 1.45f, 1.20f, 1.58f, 1.45f, 1.20f, 1.58f };
                } else {
                    config.LeashSpotAngle = new[] { 28f, 76f, 109f, 38f, 75f, 110f };
                    config.LeashSpotDistance = new[] { 1.15f, 1.36f, 1.72f, 1.44f, 1.65f, 1.74f };
                }
                changed = true;
            }
            if(ImGui.Button("复制数值")) {
                static string List(float[] v, string f) => string.Join(", ", Array.ConvertAll(v, x => x.ToString(f, System.Globalization.CultureInfo.InvariantCulture) + "f"));
                ImGui.SetClipboardText($"LeashSpotAngle = {{ {List(config.LeashSpotAngle, "0")} }};\nLeashSpotDistance = {{ {List(config.LeashSpotDistance, "0.00")} }};\nLeashFrontAngle = {{ {List(config.LeashFrontAngle, "0")} }};\nLeashFrontDistance = {{ {List(config.LeashFrontDistance, "0.00")} }};\nLeashKeepApart = {config.LeashKeepApart.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}f;");
            }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("复制到剪贴板 —— 粘贴给我就能把它们设为默认。");
            return changed;
        }

        private string tuneSkin = "steel";

        /// <summary>A skin's look tuned - put on the leashes with it as soon as a slider's let go.</summary>
        private bool SkinTuner(Settings config) {
            var changed = false;
            ImGui.SetNextItemWidth(Width);
            if(ImGui.BeginCombo("皮肤##tuneskin", LeashSkinName(tuneSkin))) {
                foreach(var (id, name, _) in LeashSkins) if(id != LeashSkinClassic && ImGui.Selectable(name, id == tuneSkin)) tuneSkin = id;
                ImGui.EndCombo();
            }
            var look = plugin.SkinLook(tuneSkin).Copy();
            var edited = false;
            var apply = false;
            void Done() { if(ImGui.IsItemDeactivatedAfterEdit()) apply = true; }
            ImGui.SetNextItemWidth(Width);
            edited |= ImGui.ColorEdit3("金属颜色", ref look.Metal); Done();
            ImGui.SetNextItemWidth(Width);
            edited |= ImGui.SliderFloat("金属粗糙度", ref look.MetalRough, 0.02f, 1f, "%.2f"); Done();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("低：锐利的镜面反光；高：柔和的磨砂感。");
            ImGui.SetNextItemWidth(Width);
            edited |= ImGui.SliderFloat("金属度", ref look.Metalness, 0f, 1f, "%.2f"); Done();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("1：纯金属（颜色来自反射 —— 没什么可反射的地方更暗）；\n更低：自身颜色也会被照亮（更亮，不那么像金属）。");
            ImGui.SetNextItemWidth(Width);
            edited |= ImGui.SliderFloat("高光", ref look.Shine, 0f, 4f, "%.2f"); Done();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("高光有多亮。");
            ImGui.SetNextItemWidth(Width);
            edited |= ImGui.SliderFloat("自发光", ref look.Glow, 0f, 0.5f, "%.3f"); Done();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("带一点自身的光（本体颜色）—— 让它在暗处也能看清。");
            ImGui.SetNextItemWidth(Width);
            edited |= ImGui.ColorEdit3("皮革颜色", ref look.Leather); Done();
            ImGui.SetNextItemWidth(Width);
            edited |= ImGui.SliderFloat("皮革粗糙度", ref look.LeatherRough, 0.02f, 1f, "%.2f"); Done();
            if(edited) {
                config.LeashSkinLooks ??= new();
                config.LeashSkinLooks[tuneSkin] = look;
                changed = true;
            }
            if(apply) plugin.RefreshSkin(tuneSkin);
            if(ImGui.Button("恢复初始##skinreset")) {
                config.LeashSkinLooks?.Remove(tuneSkin);
                plugin.RefreshSkin(tuneSkin);
                changed = true;
            }
            ImGui.SameLine();
            if(ImGui.Button("复制数值##skincopy")) {
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                string F(float v) => v.ToString("0.###", ci) + "f";
                string V(Vector3 v) => $"new({F(v.X)}, {F(v.Y)}, {F(v.Z)})";
                ImGui.SetClipboardText($"\"{tuneSkin}\" => new() {{ Metal = {V(look.Metal)}, MetalRough = {F(look.MetalRough)}, Metalness = {F(look.Metalness)}, Shine = {F(look.Shine)}, Glow = {F(look.Glow)}, Leather = {V(look.Leather)}, LeatherRough = {F(look.LeatherRough)} }},");
            }
            ImGui.TextDisabled("在此外观下拿着一条锁链才能看到变化。");
            return changed;
        }

        private static bool Percent(string label, ref float value, float min, float max, string tip) {
            var percent = (int)MathF.Round(value * 100);
            var changed = ImGui.SliderInt(label, ref percent, (int)(min * 100), (int)(max * 100), "%d%%");
            if(changed) value = percent / 100f;
            if(ImGui.IsItemHovered()) ImGui.SetTooltip(tip);
            return changed;
        }
    }
}
