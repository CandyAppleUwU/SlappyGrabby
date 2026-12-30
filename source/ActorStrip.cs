using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace GrabbySlappy;

/// <summary>The table of actors at the top of the DPS window: who's here, their presets, their parts in a scene, and whom to edit or target.</summary>
internal sealed class ActorStrip(Settings config, ActorSettings actorSettings, Actors ownActors, DpsActors dpsActors, PosedDps posedDps,
    GposeLinks links, PresetMemory dpsPresets, PresetMemory holePresets, Func<float, string, bool> speedSlider, ActorSpawnMenu spawnMenu, Action save) {
    private const int RowsShown = 8;   // (more than that: the table scrolls - a crowded GPose has dozens)
    private static readonly Vector4 Pink = new(1f, 0.55f, 0.78f, 1f);
    private nint sceneGiver, sceneReceiver;
    private int sceneAction;

    private static nint Me() => Objects.LocalPlayer?.Address ?? 0;
    private static bool GposeOnly(int type) => type is >= 2 and <= 5;   // (carried, hand in hand, leashed: nothing does them out of GPose)
    private static float RowHeight => 36f * Look.Scale;

    // (the columns, left to right: where each starts, from the table's left)
    private readonly record struct Columns(float Name, float Preset, float Role, float Action, float Dps, float Holes, float RoleAt, float Edit, float Target);

    private static Columns Layout(float width) {
        var scale = Look.Scale;
        float name = 140f * scale, role = 90f * scale, action = 34f * scale, gap = 4f * scale, actionGap = 8f * scale;
        var preset = MathF.Max(54f * scale, (width - 6f * scale * 2 - name - role - action * 2 - gap * 3 - actionGap * 2 - 8f * scale) / 2f);
        var dps = name + gap;
        var holes = dps + preset + gap;
        var roleAt = holes + preset + gap;
        var edit = roleAt + role + actionGap;
        return new(name, preset, role, action, dps, holes, roleAt, edit, edit + action + actionGap);
    }

    /// <summary>(The DPS window, over everything else in it)</summary>
    internal void Draw(float width) {
        if(SelfLalafell) return;   // (a Lalafell: none of it at all - as the panel under it)
        var rows = Rows();
        if(!rows.Exists(row => row.Address == sceneGiver)) sceneGiver = 0;
        if(!rows.Exists(row => row.Address == sceneReceiver)) sceneReceiver = 0;
        if(rows.Count < 2 && sceneReceiver == sceneGiver) sceneReceiver = 0;
        DrawTitle(width);
        DrawTable(width, rows);
        if(rows.Count > 0) DrawScene(width, rows.Count);
        ImGui.Separator();
    }

    // (GPose: everyone there, yourself among them - out of it: you, then the actors DPS can go between)
    private List<(nint Address, string Name)> Rows() {
        var rows = new List<(nint Address, string Name)>();
        if(!Client.IsGPosing && Me() is var me and not 0) rows.Add((me, dpsActors.GposeActorName(me)));
        rows.AddRange(dpsActors.DpsPoseActors());
        return rows;
    }

    private void DrawTitle(float width) {
        const string add = "+ Add actor";
        var size = new Vector2(MathF.Max(88f * Look.Scale, ImGui.CalcTextSize(add).X + 24f * Look.Scale), ImGui.GetFrameHeight());
        ImGui.TextColored(Pink, "ACTORS");
        ImGui.SameLine();
        ImGui.TextDisabled("Select an actor to edit; assign scene roles below.");
        ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), width - size.X));
        ImGui.BeginDisabled(ownActors.Full);
        if(Look.ActionButton("##actorsstripaddbutton", null, add, size, false, Look.Coral, Look.TileBg)) {
            spawnMenu.Opening();
            ImGui.OpenPopup("##actorsstripadd");
        }
        ImGui.EndDisabled();
        if(!PluginTip.BeginPopup("##actorsstripadd")) return;
        spawnMenu.Draw();
        PluginTip.EndPopup();
    }

    private void DrawTable(float width, List<(nint Address, string Name)> rows) {
        var scale = Look.Scale;
        var shown = Math.Min(rows.Count, RowsShown);
        var inside = rows.Count > shown ? width - ImGui.GetStyle().ScrollbarSize : width;
        var at = Layout(inside);
        var pad = 6f * scale;
        if(ImGui.BeginChild("##actorsstrip", new Vector2(width, shown * RowHeight + RowHeight / 2), false)) {
            var top = ImGui.GetCursorScreenPos();
            void Header(string text, float x) { ImGui.SetCursorScreenPos(new Vector2(top.X + pad + x, top.Y)); ImGui.TextDisabled(text); }
            Header("Actor", 0);
            Header("DPS", at.Dps);
            Header("Holes", at.Holes);
            Header("Role", at.RoleAt);
            Header("Edit", at.Edit + 2f * scale);
            Header("Target", at.Target - 2f * scale);
            ImGui.SetCursorScreenPos(new Vector2(top.X, top.Y + RowHeight / 2));
            var hand = rows.Count > 1 && GposeActions.PoseActions[sceneAction].Type == 1;   // (with a hand, one can be both)
            foreach(var (address, name) in rows) {
                var rowAt = ImGui.GetCursorScreenPos();
                ImGui.PushID(address.ToString());
                DrawRow(rowAt, new Vector2(inside - pad, RowHeight - 3f * scale), at, address, name, hand);
                ImGui.PopID();
                ImGui.SetCursorScreenPos(rowAt + new Vector2(0, RowHeight));
            }
        }
        ImGui.EndChild();
    }

    private void DrawRow(Vector2 rowAt, Vector2 size, Columns at, nint address, string name, bool mayBeBoth) {
        var scale = Look.Scale;
        var pad = 6f * scale;
        var posing = Client.IsGPosing;
        var yours = !posing && address == Me();   // (out of GPose, yours are edited as 0 - your row's address isn't)
        var selected = yours ? actorSettings.EditedActor == 0 : address == actorSettings.EditedActor;
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(rowAt, rowAt + size, ImGui.GetColorU32(Look.TileBg / 2), 8f * scale);
        if(selected) draw.AddRect(rowAt, rowAt + size, ImGui.GetColorU32(Pink), 8f * scale, ImDrawFlags.None, 1.2f * scale);

        // (the whole row picks them - what's on it takes its own clicks first)
        ImGui.SetCursorScreenPos(rowAt);
        if(ImGui.InvisibleButton("##actorselect", size)) Edit(address, yours);
        ImGui.SetItemAllowOverlap();
        var colour = ImGui.IsItemHovered() || selected ? Look.White : Look.Soft;
        draw.AddText(rowAt + new Vector2(pad, (size.Y - ImGui.GetTextLineHeight()) / 2), ImGui.GetColorU32(colour), ActorsPanel.Clip(name, at.Name));

        var its = yours ? 0 : address;
        var dps = dpsPresets.Active(its);
        var holes = holePresets.Active(its);
        ImGui.SetCursorScreenPos(rowAt + new Vector2(pad + at.Dps, 5f * scale));
        ImGui.PushID("dps");
        if(Look.Pill(ActorsPanel.Clip(dps.Length > 0 ? dps : "none", at.Preset), dps.Length > 0 ? Look.White : Look.Coral, dps.Length > 0 ? Look.DpsPinkLit : null, 24f * scale)) Edit(address, yours);
        ImGui.PopID();
        ImGui.SetCursorScreenPos(rowAt + new Vector2(pad + at.Holes, 5f * scale));
        ImGui.PushID("holes");
        if(Look.Pill(ActorsPanel.Clip(holes.Length > 0 ? holes : "none", at.Preset), Look.Amber, holes.Length > 0 ? Look.TileBg : null, 24f * scale)) Edit(address, yours);
        ImGui.PopID();

        ImGui.SetCursorScreenPos(rowAt + new Vector2(pad + at.RoleAt, 5f * scale));
        DrawRole(address, at.Role, mayBeBoth);

        ImGui.SetCursorScreenPos(rowAt + new Vector2(pad + at.Edit, 5f * scale));
        if(Look.ActionButton("##actoreditbutton", FontAwesomeIcon.Edit, null, new Vector2(at.Action, 24f * scale), selected, Look.Violet, Look.VioletLit)) Edit(address, yours);
        if(ImGui.IsItemHovered()) PluginTip.Action("Edit this actor's settings", "LMB");
        ImGui.SetCursorScreenPos(rowAt + new Vector2(pad + at.Target, 5f * scale));
        if(Look.ActionButton("##actortargetbutton", FontAwesomeIcon.Crosshairs, null, new Vector2(at.Action, 24f * scale), false, Look.Sky, Look.TileBg)) {
            if(posing) dpsActors.DpsPoseTarget(address); else ownActors.Target(address);
        }
        if(ImGui.IsItemHovered()) PluginTip.Action(posing ? "Make this actor the GPose target" : "Target this actor", "LMB");
    }

    // (their settings shown - your target stays as it is)
    private void Edit(nint address, bool yours) {
        if(Client.IsGPosing) actorSettings.Edit(address);
        else ownActors.Select(yours ? 0 : address);
    }

    private void DrawRole(nint address, float width, bool mayBeBoth) {
        var role = sceneGiver == address ? sceneReceiver == address ? "Both" : "Giver" : sceneReceiver == address ? "Receiver" : "None";
        ImGui.SetNextItemWidth(width);
        if(!ImGui.BeginCombo("##actorrole", role)) return;
        if(ImGui.Selectable("None", role == "None")) { if(sceneGiver == address) sceneGiver = 0; if(sceneReceiver == address) sceneReceiver = 0; }
        if(ImGui.Selectable("Giver", role == "Giver")) { sceneGiver = address; if(sceneReceiver == address) sceneReceiver = 0; }
        if(ImGui.Selectable("Receiver", role == "Receiver")) { sceneReceiver = address; if(sceneGiver == address) sceneGiver = 0; }
        if(mayBeBoth && ImGui.Selectable("Both", role == "Both")) sceneGiver = sceneReceiver = address;
        ImGui.EndCombo();
    }

    // (under the table: what the giver does with the receiver, added - and everything posed, cleared and sped up)
    private void DrawScene(float width, int actors) {
        var scale = Look.Scale;
        var actions = GposeActions.PoseActions;
        sceneAction = Math.Clamp(sceneAction, 0, actions.Length - 1);
        if(!Client.IsGPosing && GposeOnly(actions[sceneAction].Type)) sceneAction = 0;
        ImGui.SetNextItemWidth(MathF.Min(120f * scale, width * 0.3f));
        if(ImGui.BeginCombo("##actorsstripaction", actions[sceneAction].Label)) {
            for(var i = 0; i < actions.Length; i++) {
                if(!Client.IsGPosing && GposeOnly(actions[i].Type)) continue;
                if(i > 0 && GposeOnly(actions[i].Type) && actions[i - 1].Type is < 2 or 6) { ImGui.Separator(); ImGui.TextDisabled("Other"); }
                if(ImGui.Selectable($"{actions[i].Label}##actorsstripaction{i}", i == sceneAction)) sceneAction = i;
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        var valid = sceneGiver != 0 && sceneReceiver != 0 && (sceneGiver != sceneReceiver || actions[sceneAction].Type == 1);
        ImGui.BeginDisabled(!valid);
        if(ImGui.Button("Add to scene##actorsstrip")) {
            if(!config.DpsOn && actions[sceneAction].Type is 0 or 1 or 6) { config.DpsOn = true; save(); }   // (a DPS only)
            links.AddSceneLink(sceneGiver, sceneReceiver, sceneAction);
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if(Look.ActionButton("##actorsstripclear", null, "Clear", new Vector2(52f * scale, ImGui.GetFrameHeight()), false, Look.Coral, Look.TileBg)) posedDps.Clear();
        if(Client.IsGPosing) DrawAlign();
        if(Client.IsGPosing && actors >= 2) speedSlider(width, "How fast every DPS posed here goes");
    }

    // (added with it on: the giver's moved onto the receiver's spot - out of GPose the panel has this switch)
    private void DrawAlign() {
        var scale = Look.Scale;
        ImGui.SameLine();
        var auto = posedDps.AutoAlign;
        var at = ImGui.GetCursorScreenPos();
        var wide = ImGui.CalcTextSize("Align").X + 8 * scale + 36 * scale;
        if(Look.DpsSwitch("actorsstripalign", "Align", ref auto, new Vector2(at.X + 6 * scale + wide, at.Y + (ImGui.GetFrameHeight() - 18 * scale) / 2))) posedDps.SetAutoAlign(auto);
        if(ImGui.IsItemHovered()) PluginTip.Text("When adding a pussy or anus interaction, moves and turns the giver to line up with the receiver.\nYou can fine-tune the position with the align nudge.");
    }
}
