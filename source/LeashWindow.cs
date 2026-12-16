using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace GrabbySlappy;

// The leashes window: who's on which of your leashes - your left hand's 1 2 3, your right's 1 2 3 (1 nearest behind /
// in front of you, 3 furthest round) - drag one onto another spot to move them there (onto someone: the two swap).
// Right-click one to unclip them. Opens when you clip a leash on someone, closes when nobody's on one.
public sealed partial class Plugin {
    internal Window leashWindow = null!, balloonWindow = null!;
    internal Window leashPickWindow = null!;

    private static bool SameColour(Vector3? a, Vector3? b) => a is { } x && b is { } y ? Vector3.Distance(x, y) < 0.01f : a == null && b == null;

    // the handle colours to pick from (null: the skin's own leather)
    private static readonly (string Name, Vector3? Colour)[] HandleColors = {
        ("棕色", null),   // (the default: the skin's own leather - brown)
        ("黑色", new Vector3(0.06f, 0.06f, 0.07f)),
        ("棕褐", new Vector3(0.66f, 0.47f, 0.30f)),
        ("红色", new Vector3(0.62f, 0.06f, 0.08f)),
        ("粉色", new Vector3(0.95f, 0.45f, 0.70f)),
        ("紫色", new Vector3(0.42f, 0.16f, 0.62f)),
        ("蓝色", new Vector3(0.12f, 0.24f, 0.62f)),
        ("白色", new Vector3(0.92f, 0.92f, 0.90f)),
    };

    // The leash picker: /slappy leash - which leash to take out (its look); picked: out it comes.
    private sealed class LeashPickWindow : ZoomWindow {
        private Vector3? customDraft;   // (the any-colour picker being dragged about: its colour, not taken yet)

        public LeashPickWindow(Plugin plugin) : base(plugin, "选择锁链###GrabbySlappyLeashPick",
            ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse) {
        }

        protected override void DrawBody() {
            var scale = UiScale;
            // the kind of leash
            ImGui.TextUnformatted("类型");
            var typeColumn = 0;
            foreach(var (typeId, typeName) in LeashTypes) {
                if(typeColumn++ % 3 != 0) ImGui.SameLine();
                var on = typeId == KnownType(plugin.config.LeashType);
                if(on) ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
                if(ImGui.Button($"{typeName}##type{typeId}", new Vector2(98 * scale, 0))) { plugin.config.LeashType = typeId; plugin.Save(); }
                if(on) ImGui.PopStyleColor();
            }
            // the metal: a round swatch each (its name on hover) - picked (out it comes with Equip)
            ImGui.Spacing();
            ImGui.TextUnformatted("金属");
            var metalRound = 22 * scale;
            var metalColumn = 0;
            foreach(var (id, name, swatch) in LeashSkins) {
                if(metalColumn++ > 0) ImGui.SameLine();
                ImGui.PushID(id);
                var at = ImGui.GetCursorScreenPos();
                var picked = ImGui.InvisibleButton(string.Empty, new Vector2(metalRound, metalRound));
                var draw = ImGui.GetWindowDrawList();
                var centre = at + new Vector2(metalRound / 2, metalRound / 2);
                var r = metalRound / 2 - 2 * scale;
                // (a little shine on it: lighter toward the top left)
                draw.AddCircleFilled(centre, r, ImGui.GetColorU32(new Vector4(swatch * 0.75f, 1)));
                draw.AddCircleFilled(centre - new Vector2(r, r) * 0.18f, r * 0.72f, ImGui.GetColorU32(new Vector4(swatch, 1)));
                draw.AddCircleFilled(centre - new Vector2(r, r) * 0.38f, r * 0.28f, ImGui.GetColorU32(new Vector4(Vector3.Min(swatch * 1.45f + new Vector3(0.1f), Vector3.One), 1)));
                var last = id == plugin.config.LeashSkin;
                draw.AddCircle(centre, metalRound / 2 - 1 * scale, last ? ImGui.GetColorU32(new Vector4(1f, 0.85f, 0.3f, 1f)) : 0x60FFFFFF, 0, last ? 2 * scale : 1 * scale);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip(name);
                ImGui.PopID();
                if(picked) { plugin.config.LeashSkin = id; plugin.Save(); }
            }
            // the handle's colour: the skin's own, a few to pick, or any
            ImGui.Spacing();
            ImGui.TextUnformatted("把手/皮革");
            var handle = plugin.config.LeashHandleColor;
            var round = 22 * scale;
            for(var i = 0; i < HandleColors.Length; i++) {
                var (label, colour) = HandleColors[i];
                if(i > 0) ImGui.SameLine();
                ImGui.PushID($"handle{i}");
                var at = ImGui.GetCursorScreenPos();
                if(ImGui.InvisibleButton(string.Empty, new Vector2(round, round))) { plugin.config.LeashHandleColor = colour; plugin.Save(); }
                var draw = ImGui.GetWindowDrawList();
                var centre = at + new Vector2(round / 2, round / 2);
                // (the default: the skin's own leather - brown)
                draw.AddCircleFilled(centre, round / 2 - 2 * scale, ImGui.GetColorU32(new Vector4(colour ?? new Vector3(0.36f, 0.22f, 0.13f), 1)));
                var chosen = handle == colour || (handle is { } h && colour is { } k && Vector3.Distance(h, k) < 0.01f);
                draw.AddCircle(centre, round / 2 - 1 * scale, chosen ? ImGui.GetColorU32(new Vector4(1f, 0.85f, 0.3f, 1f)) : 0x60FFFFFF, 0, chosen ? 2 * scale : 1 * scale);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip(label);
                ImGui.PopID();
            }
            // any colour: a circle of red, green and blue slices - the picker opens on it
            ImGui.SameLine();
            {
                var at = ImGui.GetCursorScreenPos();
                if(ImGui.InvisibleButton("##handlecustom", new Vector2(round, round))) ImGui.OpenPopup("##handlecustompick");
                var draw = ImGui.GetWindowDrawList();
                var centre = at + new Vector2(round / 2, round / 2);
                var r = round / 2 - 2 * scale;
                if(customDraft is { } dragging) handle = dragging;   // (being picked: shown here already)
                var isCustom = handle is { } mine && Array.TrueForAll(HandleColors, p => !SameColour(p.Colour, mine));
                // (a custom one picked: all of it that colour - else the red / green / blue slices)
                if(isCustom && handle is { } shown) draw.AddCircleFilled(centre, r, ImGui.GetColorU32(new Vector4(shown, 1)));
                else {
                    var slices = new[] { new Vector4(0.92f, 0.22f, 0.22f, 1), new Vector4(0.25f, 0.78f, 0.3f, 1), new Vector4(0.25f, 0.45f, 0.95f, 1) };
                    for(var k = 0; k < 3; k++) {
                        var from = -MathF.PI / 2 + k * MathF.Tau / 3;
                        draw.PathLineTo(centre);
                        draw.PathArcTo(centre, r, from, from + MathF.Tau / 3, 12);
                        draw.PathFillConvex(ImGui.GetColorU32(slices[k]));
                    }
                }
                draw.AddCircle(centre, round / 2 - 1 * scale, isCustom ? ImGui.GetColorU32(new Vector4(1f, 0.85f, 0.3f, 1f)) : 0x60FFFFFF, 0, isCustom ? 2 * scale : 1 * scale);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("任意颜色");
                if(ImGui.BeginPopup("##handlecustompick")) {
                    // (dragged about: only a draft - the leash takes the colour once the mouse lets go; every little change
                    // remade its look, and fast ones lost it)
                    var custom = customDraft ?? handle ?? new Vector3(0.36f, 0.22f, 0.13f);
                    if(ImGui.ColorPicker3("##handlecustomcolour", ref custom, ImGuiColorEditFlags.NoSidePreview | ImGuiColorEditFlags.NoSmallPreview))
                        customDraft = custom;
                    ImGui.EndPopup();
                }
                if(customDraft is { } draft && !ImGui.IsMouseDown(ImGuiMouseButton.Left)) {
                    customDraft = null;
                    if(!SameColour(plugin.config.LeashHandleColor, draft)) { plugin.config.LeashHandleColor = draft; plugin.Save(); }
                }
            }
            ImGui.Spacing();
            // (out it comes: as picked here - at the bottom right)
            var equipWidth = 90 * scale;
            ImGui.SetCursorPosX(MathF.Max(ImGui.GetWindowContentRegionMax().X - equipWidth, ImGui.GetCursorPosX()));
            // (out: Unequip puts it away - the window stays till it's clipped on someone)
            if(ImGui.Button(plugin.leashCarry ? "卸下" : "装备", new Vector2(equipWidth, 0))) plugin.ToggleLeash(plugin.leashCarry ? null : plugin.config.LeashSkin);
            // the one in your hands as picked here, as it's changed
            if(plugin.leashCarry && plugin.leashCarrySkin != plugin.PickedLook()) plugin.leashCarrySkin = plugin.PickedLook();
        }
    }

    /// <summary>A leash moved to another spot (a hand, and which of its leashes) - whoever's there takes its old one.</summary>
    private void MoveLeash(LeashLine line, int side, int slot) {
        if(line.Side == side && line.Slot == slot) return;
        var was = new Dictionary<LeashLine, (int, int)>();
        foreach(var l in leashLines) was[l] = (l.Side, l.Slot);
        LeashLine? there = null;
        foreach(var other in leashLines) if(other != line && other.Side == side && other.Slot == slot) there = other;
        if(there != null) {
            (there.Side, there.Slot) = (line.Side, line.Slot);
            (line.Side, line.Slot) = (side, slot);
        } else {
            var inHand = 0;
            foreach(var other in leashLines) if(other != line && other.Side == side) inHand++;
            if(inHand >= LeashesPerHand) return;
            line.Side = side;
            line.Slot = slot;   // (an empty spot: right there - the ones before it can stay empty)
        }
        leashLines.Sort((a, b) => a.Side != b.Side ? a.Side.CompareTo(b.Side) : a.Slot.CompareTo(b.Slot));
        RenumberLeashes();
        // (everyone whose spot changed walks over to the new one - now, not only once you move)
        foreach(var l in leashLines) if(was.TryGetValue(l, out var before) && before != (l.Side, l.Slot)) l.Relocating = true;
        Log.Warning($"[leash] {NameOf(line.Actor)} moved to the {(line.Side == 0 ? "左" : "右")} hand's {line.Slot + 1}");
    }

    /// <summary>One leash taken off (from the leashes window) - not back in your hands: put away.</summary>
    private void TakeLeashOff(LeashLine line, bool quiet = false) {
        if(!leashLines.Remove(line)) return;
        RenumberLeashes();
        if(!quiet) Say($"[Slappy & Grabby] {NameOf(line.Actor)} 已从你的锁链上脱离。");
        // the clip unclipped off them (a plug: popped out) - and a chain's rattle in your hands
        var type = TypePart(line.Skin);
        var at = ObjectAlive(line.Actor) ? ActorAt(line.Actor) + Vector3.UnitY * (type == "plug" ? 0.9f : 1.4f) : (Vector3?)null;
        PlaySound(type == "plug" ? "plug_pop" : "clip_click", at, 1, type == "plug" ? 0 : 0.75f);
        if(SelfActor() is { } me && Chainy(type)) PlaySoundOf("chain_rattle", 2, (Vector3)me.Position + Vector3.UnitY, 0.5f);
        Log.Warning($"[leash] unclipped from the window - {NameOf(line.Actor)}");
    }

    private sealed class LeashWindow : ZoomWindow {
        private LeashLine? dragging;
        private readonly Dictionary<(int Side, int Slot), (Vector2 Min, Vector2 Max)> spots = new();

        // (the same window twice: your leashes - and, apart, your balloons: no modes, no lengths, no types - just colours)
        private readonly bool balloons;

        public LeashWindow(Plugin plugin, bool balloons = false) : base(plugin, balloons ? "气球###GrabbySlappyBalloons" : "锁链###GrabbySlappyLeashes", ImGuiWindowFlags.AlwaysAutoResize) {
            this.balloons = balloons;
        }

        private bool Mine(LeashLine l) => l.Balloon == balloons;

        public override void PreDraw() {
            // (nobody on one any more: closed)
            if(!plugin.leashLines.Exists(Mine) && (balloons || !Client.IsGPosing)) { IsOpen = false; dragging = null; }
            base.PreDraw();
        }

        // (GPose: who's picked to hold one / to be on it, the hand, and its look)
        private nint poseHolder, poseLeashed;
        private int poseSide = 1;
        private string poseSkin = string.Empty;

        /// <summary>GPose: leashes put between any two of the characters there.</summary>
        private void DrawPose() {
            var config = plugin.config;
            var scale = UiScale;
            var actors = plugin.DpsPoseActors();
            string NameOfActor(nint a) { foreach(var (address, name) in actors) if(address == a) return name; return "..."; }
            if(poseSkin.Length == 0) poseSkin = plugin.PickedLook();
            ImGui.TextColored(new Vector4(1f, 0.6f, 0.85f, 1f), "GPose");
            if(actors.Count < 2) ImGui.TextDisabled("GPose 中需要两个角色。");
            else {
                void Pick(string label, ref nint picked) {
                    var known = picked != 0 && NameOfActor(picked) != "...";
                    if(!known) ImGui.BeginDisabled();
                    SharpFonts.PushIcon();
                    var look = ImGui.Button($"{Dalamud.Interface.FontAwesomeExtensions.ToIconString(Dalamud.Interface.FontAwesomeIcon.Eye)}##eye{label}");
                    ImGui.PopFont();
                    if(!known) ImGui.EndDisabled();
                    if(ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip("在 GPose 中选中他们。");
                    if(look && known) plugin.DpsPoseTarget(picked);
                    ImGui.SameLine();
                    ImGui.SetNextItemWidth(190 * scale);
                    if(!ImGui.BeginCombo(label, NameOfActor(picked))) return;
                    foreach(var (address, name) in actors) if(ImGui.Selectable($"{name}##{address}", address == picked)) picked = address;
                    ImGui.EndCombo();
                }
                Pick("牵引者##poseleash", ref poseHolder);
                Pick("被牵引者##poseleash", ref poseLeashed);
                if(ImGui.RadioButton("左手##poseleash", poseSide == 0)) poseSide = 0;
                ImGui.SameLine();
                if(ImGui.RadioButton("右手##poseleash", poseSide == 1)) poseSide = 1;
                ImGui.SetNextItemWidth(190 * scale);
                if(ImGui.BeginCombo("类型##poseleash", LeashTypeName(poseSkin))) {
                    foreach(var (typeId, typeName) in LeashTypes)
                        if(ImGui.Selectable(typeName, typeId == TypePart(poseSkin))) poseSkin = KnownSkin(LookKey(typeId, SkinPart(poseSkin), HandlePart(poseSkin)));
                    ImGui.EndCombo();
                }
                ImGui.SetNextItemWidth(190 * scale);
                if(ImGui.BeginCombo("外观##poseleash", LeashSkinName(poseSkin))) {
                    foreach(var (skinId, skinName, _) in LeashSkins)
                        if(ImGui.Selectable(skinName, skinId == SkinPart(poseSkin))) poseSkin = KnownSkin(LookKey(TypePart(poseSkin), skinId, HandlePart(poseSkin)));
                    ImGui.EndCombo();
                }
                var ok = poseHolder != 0 && poseLeashed != 0 && poseHolder != poseLeashed && NameOfActor(poseHolder) != "..." && NameOfActor(poseLeashed) != "...";
                if(!ok) ImGui.BeginDisabled();
                if(ImGui.Button("+ 添加锁链##poseleash", new Vector2(140 * scale, 0))) plugin.PoseLeashAdd(poseHolder, poseLeashed, poseSide, poseSkin);
                if(!ok) ImGui.EndDisabled();
                if(ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip("从牵者手中连到被牵者的一条锁链。对同两人再加一次：那条会改成这条。");
            }
            ImGui.Spacing();
            // (the same as outside GPose: every leash there)
            if(plugin.poseLeashes.Count > 0) {
                var length = Math.Max((int)MathF.Round(plugin.poseLeashes[0].Line.Length * 100), 10);
                ImGui.SetNextItemWidth(150 * scale);
                if(ImGui.SliderInt("链条长度", ref length, 10, 100, "%d%%"))
                    foreach(var (_, line) in plugin.poseLeashes) line.Length = Math.Clamp(length / 100f, 0.1f, 1f);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("两人之间垂下多长的链条 —— 其余都收进手里。");
            }
            {
                var size = (int)MathF.Round(Math.Clamp(config.LeashChainScale, 0.5f, 2f) * 100);
                ImGui.SetNextItemWidth(150 * scale);
                if(ImGui.SliderInt("链条缩放", ref size, 50, 200, "%d%%")) config.LeashChainScale = Math.Clamp(size / 100f, 0.5f, 2f);
                if(ImGui.IsItemDeactivatedAfterEdit()) plugin.Save();
                var off = (int)MathF.Round(config.LeashClearance * 100);
                ImGui.SetNextItemWidth(150 * scale);
                if(ImGui.SliderInt("不贴身体", ref off, 0, 50, "%d cm")) config.LeashClearance = Math.Clamp(off / 100f, 0f, 0.5f);
                if(ImGui.IsItemDeactivatedAfterEdit()) plugin.Save();
            }
            // the leashes there: the hand each is in (a click swaps it), and an x to take it off
            var remove = -1;
            var changed = false;
            for(var i = 0; i < plugin.poseLeashes.Count; i++) {
                var (holder, line) = plugin.poseLeashes[i];
                if(ImGui.SmallButton($"x##poseleashx{i}")) remove = i;
                ImGui.SameLine();
                if(ImGui.SmallButton($"{(line.Side == 0 ? "左" : "右")}##poseleashside{i}")) { line.Side = 1 - line.Side; changed = true; }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("拿在哪只手里 —— 点击切换另一只。");
                ImGui.SameLine();
                ImGui.TextUnformatted($"{NameOfActor(holder)}  ->  {NameOfActor(line.Actor)}  ({LeashTypeName(line.Skin)}{(line.Length < 0.995f ? $", {line.Length * 100:0}%" : string.Empty)})");
                if(line.SpotRest != null) {
                    ImGui.SameLine();
                    if(ImGui.SmallButton($"挂点收回去##poseleashclip{i}")) { line.SpotRest = null; line.SpotOut = 0; }
                    if(ImGui.IsItemHovered()) ImGui.SetTooltip("扣件在你点选的位置上 —— 这里把它放回原处。");
                }
            }
            if(remove >= 0) { plugin.poseLeashes.RemoveAt(remove); changed = true; }
            if(changed) plugin.PoseLeashesChanged();
            if(plugin.poseLeashes.Count > 0)
                ImGui.TextDisabled("Ctrl + 点击 / 拖动被牵者：设置扣件挂在哪里。\nCtrl + 滚轮：扣件离开皮肤 / 更贴近。");
        }

        protected override void DrawBody() {
            if(Client.IsGPosing) { if(balloons) ImGui.TextDisabled("GPose 中无法放气球。"); else DrawPose(); return; }
            var config = plugin.config;
            var scale = UiScale;
            if(balloons) { DrawBalloonSettings(); return; }
            // the mode: pulled along behind you, walked in front, or free (/slappy cpose)
            if(ImGui.RadioButton("被拉到身后", config.LeashMode == 0) && config.LeashMode != 0) { config.LeashMode = 0; plugin.Save(); }
            ImGui.SameLine();
            if(ImGui.RadioButton("被牵在身前", config.LeashMode == 1) && config.LeashMode != 1) { config.LeashMode = 1; plugin.Save(); }
            ImGui.SameLine();
            if(ImGui.RadioButton("自由模式", config.LeashMode == 2) && config.LeashMode != 2) { config.LeashMode = 2; plugin.Save(); }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("没有人被带着走、被拉或被减速 —— 你俩想怎么动就怎么动。");
            // free mode: the chain's length - the rest of it taken up into your hand (every leash; one alone: the mouse
            // wheel over it)
            // (every mode: walking them, they walk that much closer too - no shorter than 30% there, or they'd be in you)
            if(plugin.leashLines.Find(l => !l.Balloon) is { } firstLeash) {
                var free = config.LeashMode == 2;
                var least = free ? 10 : 30;
                var length = Math.Max((int)MathF.Round(firstLeash.Length * 100), least);
                ImGui.SetNextItemWidth(150 * scale);
                if(ImGui.SliderInt("链条长度", ref length, least, 100, "%d%%"))
                    foreach(var line in plugin.leashLines) {
                        if(line.Balloon) continue;   // (a balloon's string is its own length)
                        line.Length = Math.Clamp(length / 100f, least / 100f, 1f);
                        if(!free) line.Relocating = true;   // (they walk over to where that puts them)
                    }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip(free
                    ? "你们之间垂着多少链子 —— 其余收在你手里。\n只牵一条时：在下方对其使用鼠标滚轮。"
                    : "你们之间垂着多少链子 —— 其余收在你手里 —— 他们也会走近这么多。\n只牵一条时：在下方对其使用鼠标滚轮。");
            }
            // the chain's size: bigger / smaller links - on top of the size it has (yours - the others see your leashes so too)
            {
                var size = (int)MathF.Round(Math.Clamp(config.LeashChainScale, 0.5f, 2f) * 100);
                ImGui.SetNextItemWidth(150 * scale);
                if(ImGui.SliderInt("链条缩放", ref size, 50, 200, "%d%%")) config.LeashChainScale = Math.Clamp(size / 100f, 0.5f, 2f);
                if(ImGui.IsItemDeactivatedAfterEdit()) plugin.Save();
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("链条的链环更大或更小，叠加在原有大小之上（把手不变）。\n链环更大，同一条链就会更长。");
            }
            // how far the chain keeps off the leashed one's body (yours - the others see your leashes so too)
            {
                var off = (int)MathF.Round(config.LeashClearance * 100);
                ImGui.SetNextItemWidth(150 * scale);
                if(ImGui.SliderInt("不贴身体", ref off, 0, 50, "%d cm")) config.LeashClearance = Math.Clamp(off / 100f, 0f, 0.5f);
                if(ImGui.IsItemDeactivatedAfterEdit()) plugin.Save();
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("链条离对方胸腹多远，以免陷进身体里。");
            }
            // how far from you they walk (every spot nearer / further); let go of it: they walk to the new spots
            // (not in free mode: nobody's walked anywhere there)
            if(config.LeashMode != 2) {
                ImGui.SetNextItemWidth(150 * scale);
                var percent = (int)MathF.Round(config.LeashDistanceScale * 100);
                if(ImGui.SliderInt("离你多远", ref percent, 40, 100, "%d%%")) config.LeashDistanceScale = percent / 100f;
                if(ImGui.IsItemDeactivatedAfterEdit()) {
                    plugin.Save();
                    foreach(var line in plugin.leashLines) line.Relocating = true;
                }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("他们的所有位置点都更靠近你（100%：按原设定）。");
            }
            if(ImGui.Checkbox("点击即拉扯", ref config.LeashYankOnClick)) plugin.Save();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("点击你锁链上的人 —— 或这里的名字 —— 就拉一下。\n关闭：点他们照旧是抓或拍（在名字上右键：拉扯）。");
            DrawHands();
        }

        private void DrawHands() {
            var config = plugin.config;
            var scale = UiScale;
            ImGui.Spacing();
            spots.Clear();
            var width = 150 * scale;
            var height = 26 * scale;
            LeashLine? takeOff = null;
            // (as wide as its two columns: the window sizes itself to it - nothing above was wide enough in the balloons')
            var tableWidth = width * 2 + ImGui.GetStyle().CellPadding.X * 4 + ImGui.GetStyle().ItemSpacing.X;
            if(ImGui.BeginTable("##leashhands", 2, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoHostExtendX, new Vector2(tableWidth, 0))) {
                ImGui.TableSetupColumn("左手", ImGuiTableColumnFlags.WidthFixed, width);
                ImGui.TableSetupColumn("右手", ImGuiTableColumnFlags.WidthFixed, width);
                ImGui.TableHeadersRow();
                for(var slot = 0; slot < LeashesPerHand; slot++) {
                    ImGui.TableNextRow();
                    for(var side = 0; side < 2; side++) {
                        ImGui.TableNextColumn();
                        LeashLine? line = null;
                        foreach(var l in plugin.leashLines) if(l.Side == side && l.Slot == slot) line = l;
                        if(line != null && !Mine(line)) { DrawTakenElsewhere(line, width, height); continue; }
                        var name = line != null ? plugin.NameOf(line.Actor) + (line.Length < 0.995f ? $"  {line.Length * 100:0}%" : string.Empty) +
                            (plugin.LeashAcceptedBy(line.Actor) ? string.Empty : "  （询问中）") : "-";
                        var label = $"{slot + 1}.  {(line == dragging && line != null ? "..." : name)}##spot{side}{slot}";
                        if(line == null) ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.2f, 0.2f, 0.2f, 0.35f));
                        // (someone there: their name, and a red x beside it to unleash them)
                        var clicked = ImGui.Button(label, new Vector2(line != null ? width - height - 3 * scale : width, height));
                        if(line == null) ImGui.PopStyleColor();
                        spots[(side, slot)] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                        if(line != null) {
                            // (held and dragged: picked up)
                            if(dragging == null && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 4)) dragging = line;
                            // (the mouse wheel over their name: their leash shorter / longer)
                            if(!balloons && ImGui.IsItemHovered() && !ImGui.GetIO().KeyCtrl && ImGui.GetIO().MouseWheel is var turn and not 0) {
                                line.Length = Math.Clamp(line.Length + MathF.Sign(turn) * 0.05f, config.LeashMode == 2 ? 0.1f : 0.3f, 1f);
                                line.Relocating = true;
                            }
                            // (a click - not a drag: a yank)
                            if(clicked && dragging == null && config.LeashYankOnClick) plugin.TriggerYank(Objects.LocalPlayer?.Address ?? 0, line.Actor);
                            if(ImGui.IsItemHovered() && dragging == null)
                                ImGui.SetTooltip((config.LeashYankOnClick ? "点击：拉一下。" : string.Empty) + (balloons ? string.Empty : "鼠标滚轮：缩短 / 拉长他们的锁链。 ") + "拖动到另一个位置可把他们移到那里（拖到别人身上：你们互换）。\n右键： " + (balloons ? "颜色，松手。" : "解扣。"));
                            if(ImGui.IsItemClicked(ImGuiMouseButton.Right)) ImGui.OpenPopup($"##leashmenu{side}{slot}");
                            if(ImGui.BeginPopup($"##leashmenu{side}{slot}")) {
                                ImGui.TextDisabled(name);
                                if(!balloons) {
                                    var length = (int)MathF.Round(line.Length * 100);
                                    ImGui.SetNextItemWidth(120 * scale);
                                    if(ImGui.SliderInt("锁链##len", ref length, 30, 100, "%d%%")) { line.Length = length / 100f; line.Relocating = true; }
                                    if(ImGui.IsItemHovered()) ImGui.SetTooltip("他们的位置点向外多远（也可：对着他们 Ctrl + 滚轮）。");
                                }
                                if(ImGui.Selectable("拉扯")) plugin.TriggerYank(Objects.LocalPlayer?.Address ?? 0, line.Actor);
                                if(line.SpotRest != null && ImGui.Selectable("扣件放回原处")) { line.SpotRest = null; line.SpotOut = 0; }
                                if(line.SpotRest != null && ImGui.IsItemHovered()) ImGui.SetTooltip("扣件在你点选的位置上（对他们 Ctrl + 点击）。这里把它放回去。");
                                if(ImGui.BeginMenu($"锁链：{LeashSkinName(line.Skin)}")) {
                                    foreach(var (skinId, skinName, _) in LeashSkins)
                                        if(ImGui.MenuItem(skinName, string.Empty, skinId == SkinPart(line.Skin)))
                                            line.Skin = KnownSkin(LookKey(TypePart(line.Skin), skinId, HandlePart(line.Skin)));
                                    ImGui.EndMenu();
                                }
                                if(!balloons && ImGui.BeginMenu($"类型：{LeashTypeName(line.Skin)}")) {
                                    foreach(var (typeId, typeName) in LeashTypes)
                                        if(ImGui.MenuItem(typeName, string.Empty, typeId == TypePart(line.Skin)))
                                            line.Skin = KnownSkin(LookKey(typeId, SkinPart(line.Skin), HandlePart(line.Skin)));
                                    ImGui.EndMenu();
                                }
                                if(ImGui.BeginMenu("把手/皮革")) {
                                    foreach(var (handleName, handleColour) in HandleColors)
                                        if(ImGui.MenuItem(handleName, string.Empty, SameColour(HandlePart(line.Skin), handleColour)))
                                            line.Skin = KnownSkin(LookKey(TypePart(line.Skin), SkinPart(line.Skin), handleColour));
                                    ImGui.EndMenu();
                                }
                                if(ImGui.Selectable(balloons ? "松开" : "解扣")) takeOff = line;
                                ImGui.EndPopup();
                            }
                            ImGui.SameLine(0, 3 * scale);
                            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.62f, 0.12f, 0.12f, 0.9f));
                            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.82f, 0.18f, 0.18f, 1f));
                            ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.95f, 0.25f, 0.25f, 1f));
                            if(ImGui.Button($"x##off{side}{slot}", new Vector2(height, height))) takeOff = line;
                            ImGui.PopStyleColor(3);
                            if(ImGui.IsItemHovered()) ImGui.SetTooltip(balloons ? $"放开 {plugin.NameOf(line.Actor)}——它们就飘走" : $"解除锁链 {plugin.NameOf(line.Actor)}");
                        }
                    }
                }
                ImGui.EndTable();
            }
            if(takeOff != null) plugin.TakeLeashOff(takeOff);
            // another leash out (as /slappy leash): greyed when all six hands' places are taken - or one's already out
            {
                ImGui.Spacing();
                var full = plugin.leashLines.Count >= LeashesPerHand * 2;
                var addWidth = 140 * scale;
                ImGui.SetCursorPosX(MathF.Max((ImGui.GetWindowContentRegionMax().X - addWidth) / 2, ImGui.GetCursorPosX()));
                var noTarget = balloons && plugin.BalloonTarget() == 0;
                ImGui.BeginDisabled(full || plugin.leashCarry || noTarget);
                if(ImGui.Button(balloons ? "+ 添加气球" : "+ 添加锁链", new Vector2(addWidth, 0))) { if(balloons) plugin.BalloonAdd(); else plugin.LeashCommand(null); }
                ImGui.EndDisabled();
                if(ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                    ImGui.SetTooltip(full ? "六根就是你双手能拿的极限了。" : plugin.leashCarry ? "你已经拿出来一条了 —— 扣到某人身上。"
                        : balloons ? (noTarget ? "请先选中一个目标。" : "你的目标变成了气球。") : "再取出一条锁链（扣到某人身上）。");
            }
            // dragging: the name under the mouse, the spot it'd go to lit up; let go - moved
            if(dragging != null) {
                var mouse = ImGui.GetMousePos();
                var draw = ImGui.GetForegroundDrawList();
                (int Side, int Slot)? over = null;
                foreach(var (key, (min, max)) in spots)
                    if(mouse.X >= min.X && mouse.X <= max.X && mouse.Y >= min.Y && mouse.Y <= max.Y) over = key;
                if(over is { } target && spots.TryGetValue(target, out var rect))
                    draw.AddRect(rect.Min, rect.Max, ImGui.GetColorU32(new Vector4(1f, 0.85f, 0.3f, 1f)), 4 * scale, ImDrawFlags.None, 2 * scale);
                draw.AddText(mouse + new Vector2(14, 4) * scale, ImGui.GetColorU32(new Vector4(1, 1, 1, 1)), plugin.NameOf(dragging.Actor));
                if(!ImGui.IsMouseDown(ImGuiMouseButton.Left)) {
                    if(over is { } drop && plugin.leashLines.Contains(dragging)) plugin.MoveLeash(dragging, drop.Side, drop.Slot);
                    dragging = null;
                }
            }
        }

        /// <summary>The balloons' settings: the rope's size, yanking - then who's on which of your hands.</summary>
        private void DrawBalloonSettings() {
            var config = plugin.config;
            var scale = UiScale;
            var size = (int)MathF.Round(Math.Clamp(config.LeashChainScale, 0.5f, 2f) * 100);
            ImGui.SetNextItemWidth(150 * scale);
            if(ImGui.SliderInt("绳子粗细", ref size, 50, 200, "%d%%")) config.LeashChainScale = Math.Clamp(size / 100f, 0.5f, 2f);
            if(ImGui.IsItemDeactivatedAfterEdit()) plugin.Save();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("绳子更粗或更细。");
            if(ImGui.Checkbox("点击即拉扯", ref config.LeashYankOnClick)) plugin.Save();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("点击气球——或这里的名字——会猛拽绳子。");
            DrawHands();
        }

        /// <summary>A hand's spot taken by the other kind (a leash in the balloons, a balloon in the leashes): greyed.</summary>
        private void DrawTakenElsewhere(LeashLine line, float width, float height) {
            ImGui.BeginDisabled();
            ImGui.Button($"{line.Slot + 1}.  ({(line.Balloon ? "balloon" : "leash")})##elsewhere{line.Side}{line.Slot}", new Vector2(width, height));
            ImGui.EndDisabled();
        }
    }

    /// <summary>Every frame (UI): the leashes window opened when someone's first clipped on.</summary>
    private void UpdateLeashWindow() {
        UpdatePoseLeashes();
        var empty = !leashLines.Exists(l => !l.Balloon);
        if(!empty && leashWindowWasEmpty && config.LeashWindow) leashWindow.IsOpen = true;
        leashWindowWasEmpty = empty;
        var noBalloons = !leashLines.Exists(l => l.Balloon);
        if(!noBalloons && balloonWindowWasEmpty) balloonWindow.IsOpen = true;
        balloonWindowWasEmpty = noBalloons;
    }

    private bool leashWindowWasEmpty = true, balloonWindowWasEmpty = true;
}
