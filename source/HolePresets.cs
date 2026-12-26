using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace GrabbySlappy;

/// <summary>A saved set of spots (Configure Holes): pussy, butthole, mouth - as set up.</summary>
public sealed class HolePreset {
    public string Name = string.Empty;
    // Actor is kept for configurations written by the previous version.
    public string Actor = string.Empty;
    public List<string> Actors = new();
    public DpsHole?[] Holes = new DpsHole?[3];
}

// Hole presets (Configure Holes, at its top): the three spots saved under a name, loaded again or deleted (asked first).
// In GPose they load into the actor picked - its spots for GPose only - and can be saved from there too.
public sealed partial class Plugin {
    private string holePresetName = string.Empty;
    private int holePresetPicked = -1;
    private int holePresetDelete = -1;
    private bool holePresetDeleteAsk;

    private readonly Dictionary<nint, string> holeActivePresets = new();

    internal string HoleActivePresetName(nint actor) => holeActivePresets.TryGetValue(actor, out var name) ? name : string.Empty;

    private static DpsHole CopyHole(DpsHole h) => new() {
        Set = h.Set, At = h.At, Way = h.Way, InOut = h.InOut, Tilt = h.Tilt, Turn = h.Turn, StartBy = h.StartBy,
        MidAlong = h.MidAlong, Mid = h.Mid, Inside = h.Inside,
    };

    /// <summary>One of these settings' spots - as it comes until set up.</summary>
    private static DpsHole HoleIn(Settings s, int which) {
        if(DpsHand(which)) return DpsHandSpot;
        if(which == DpsTits) return DpsTitsSpot;
        if(s.DpsHoles == null || s.DpsHoles.Length != 3) s.DpsHoles = new DpsHole[3];
        if(s.DpsHoles[which] is not { Set: true }) s.DpsHoles[which] = DpsDefault(which);
        return s.DpsHoles[which];
    }

    /// <summary>Whose spots Configure Holes shows: in GPose the actor picked (or you there) - else yours.</summary>
    internal nint HoleActor => gposeEditing != 0 && SceneMode ? gposeEditing : Client.IsGPosing ? SelfActor()?.Address ?? 0 : Objects.LocalPlayer?.Address ?? 0;

    private string HolePresetActor() => gposeEditing != 0 && SceneMode ? GposeActorPresetKey(gposeEditing) : SelfPresetKey();

    private bool ClearHolePresetLast(nint actor) {
        var keys = new[] { GposeActorPresetKey(actor), GposeActorPresetLegacyKey(actor) }.Where(k => k.Length > 0).ToList();
        var removed = false;
        foreach(var key in mainConfig.HolePresetLastByActor.Keys.Where(k => keys.Any(a => string.Equals(a, k, StringComparison.OrdinalIgnoreCase))).ToList()) {
            removed |= mainConfig.HolePresetLastByActor.Remove(key);
        }
        return removed;
    }

    private static bool HolePresetHasActor(HolePreset preset, string actor) {
        if(actor.Length == 0) return preset.Actor.Length == 0;
        var old = actor.StartsWith("MCDF:", System.StringComparison.Ordinal) ? actor[5..] : actor.StartsWith("Clone:", System.StringComparison.Ordinal) ? actor[6..] : string.Empty;
        return string.Equals(preset.Actor, actor, StringComparison.OrdinalIgnoreCase) || preset.Actors.Any(a => string.Equals(a, actor, StringComparison.OrdinalIgnoreCase)) || old.Length > 0 && (string.Equals(preset.Actor, old, StringComparison.OrdinalIgnoreCase) || preset.Actors.Any(a => string.Equals(a, old, StringComparison.OrdinalIgnoreCase)));
    }

    private void AssociateHolePreset(HolePreset preset) {
        var actor = HolePresetActor();
        if(actor.Length == 0) return;
        foreach(var other in (mainConfig.HolePresets ?? new List<HolePreset>()).Where(other => !ReferenceEquals(other, preset))) {
            other.Actors.RemoveAll(a => HolePresetHasActor(new HolePreset { Actor = a }, actor));
            if(HolePresetHasActor(new HolePreset { Actor = other.Actor }, actor)) other.Actor = string.Empty;
        }
        if(!HolePresetHasActor(preset, actor)) preset.Actors.Add(actor);
    }

    private static string HolePresetActors(HolePreset preset) {
        var actors = preset.Actors.ToList();
        if(preset.Actor.Length > 0 && !actors.Contains(preset.Actor)) actors.Insert(0, preset.Actor);
        return string.Join(", ", actors.Select(HolePresetActorLabel));
    }

    private static string HolePresetActorLabel(string actor) {
        if(actor.StartsWith("MCDF:", System.StringComparison.Ordinal)) {
            var file = actor[5..];
            var slash = System.Math.Max(file.LastIndexOf('\\'), file.LastIndexOf('/'));
            file = slash >= 0 ? file[(slash + 1)..] : file;
            var dot = file.LastIndexOf('.');
            return dot > 0 ? file[..dot] : file;
        }
        return actor.StartsWith("Clone:", System.StringComparison.Ordinal) ? actor[6..] : actor;
    }

    /// <summary>(Configure Holes, the GPose window) pick a preset to load the spots, save them as one, delete one.</summary>
    internal bool HolePresetsBar(float scale, float width = 200f) {
        mainConfig.HolePresets ??= new List<HolePreset>();
        var presets = mainConfig.HolePresets;
        var target = EditingSettings;   // (GPose: the actor picked's own - else yours)
        var activeActor = gposeEditing != 0 && SceneMode ? gposeEditing : 0;
        var active = holeActivePresets.TryGetValue(activeActor, out var activeName) ? activeName : string.Empty;
        holePresetPicked = active.Length == 0 ? -1 : presets.FindIndex(p => p.Name == active && HolePresetHasActor(p, HolePresetActor()));
        if(holePresetPicked >= presets.Count) holePresetPicked = -1;
        var changed = false;
        ImGui.SetNextItemWidth(width * scale);
        if(ImGui.BeginCombo("##holepresets", holePresetPicked >= 0 ? presets[holePresetPicked].Name : "Hole preset")) {
            if(presets.Count == 0) ImGui.TextDisabled("None saved yet.");
            for(var i = 0; i < presets.Count; i++) {
                ImGui.PushID(i);
                var deleteWidth = ImGui.CalcTextSize("Delete").X + ImGui.GetStyle().FramePadding.X * 2;
                var actors = HolePresetActors(presets[i]);
                if(ImGui.Selectable($"{presets[i].Name}{(actors.Length > 0 ? $" ({actors})" : string.Empty)}", i == holePresetPicked, ImGuiSelectableFlags.None, new Vector2(ImGui.GetContentRegionAvail().X - deleteWidth - ImGui.GetStyle().ItemSpacing.X, 0))) {
                    holePresetPicked = i;
                    holePresetName = presets[i].Name;
                    HolePresetLoad(presets[i]);
                    changed = true;
                }
                ImGui.SameLine();
                if(ImGui.SmallButton("Delete")) { holePresetDelete = i; holePresetDeleteAsk = true; ImGui.CloseCurrentPopup(); }
                ImGui.PopID();
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        if(ImGui.Button("Save##holepresetsave")) {
            holePresetName = holePresetPicked >= 0 ? presets[holePresetPicked].Name : $"Holes {presets.Count + 1}";
            ImGui.OpenPopup("##holepresetname");
        }
        if(PluginTip.BeginPopup("##holepresetname")) {
            ImGui.TextUnformatted("Save these spots as:");
            ImGui.SetNextItemWidth(220 * scale);
            if(ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
            var enter = ImGui.InputText("##holepresetnameinput", ref holePresetName, 64, ImGuiInputTextFlags.EnterReturnsTrue);
            var name = holePresetName.Trim();
            var existing = presets.FindIndex(p => p.Name == name);
            if(existing >= 0) ImGui.TextDisabled("(that name's taken: it's saved over)");
            if(name.Length == 0) ImGui.BeginDisabled();
            if((ImGui.Button(existing >= 0 ? "Save over it" : "Save") || enter) && name.Length > 0) {
                var preset = new HolePreset { Name = name };
                if(existing >= 0) preset.Actors.AddRange(presets[existing].Actors);
                if(existing >= 0) preset.Actor = presets[existing].Actor;
                AssociateHolePreset(preset);
                for(var h = 0; h < 3; h++) preset.Holes[h] = CopyHole(HoleIn(target, h));
                if(existing >= 0) presets[existing] = preset; else presets.Add(preset);
                holePresetPicked = existing >= 0 ? existing : presets.Count - 1;
                holeActivePresets[gposeEditing != 0 && SceneMode ? gposeEditing : 0] = preset.Name;
                var actorKey = HolePresetActor();
                if(actorKey.Length > 0) mainConfig.HolePresetLastByActor[actorKey] = preset.Name;
                else mainConfig.HolePresetLast = preset.Name;
                Save();
                Say($"[Slappy & Grabby] hole preset \"{name}\" saved.");
                ImGui.CloseCurrentPopup();
            }
            if(name.Length == 0) ImGui.EndDisabled();
            ImGui.SameLine();
            if(ImGui.Button("Cancel##holepresetcancel")) ImGui.CloseCurrentPopup();
            PluginTip.EndPopup();
        }
        if(holePresetDeleteAsk) { holePresetDeleteAsk = false; ImGui.OpenPopup("##holepresetdelete"); }
        if(PluginTip.BeginPopup("##holepresetdelete")) {
            if(holePresetDelete < 0 || holePresetDelete >= presets.Count) ImGui.CloseCurrentPopup();
            else {
                ImGui.TextUnformatted($"Delete the hole preset \"{presets[holePresetDelete].Name}\"? This can't be undone.");
                ImGui.Spacing();
                if(ImGui.Button("Delete##holepresetyes", new Vector2(90 * scale, 0))) {
                    var gone = presets[holePresetDelete].Name;
                    presets.RemoveAt(holePresetDelete);
                    if(holePresetPicked == holePresetDelete) holePresetPicked = -1;
                    else if(holePresetPicked > holePresetDelete) holePresetPicked--;
                    holePresetDelete = -1;
                    foreach(var actor in holeActivePresets.Where(kv => kv.Value == gone).Select(kv => kv.Key).ToList()) holeActivePresets.Remove(actor);
                    foreach(var actor in mainConfig.HolePresetLastByActor.Where(kv => kv.Value == gone).Select(kv => kv.Key).ToList()) mainConfig.HolePresetLastByActor.Remove(actor);
                    if(mainConfig.HolePresetLast == gone) mainConfig.HolePresetLast = string.Empty;
                    Save();
                    Say($"[Slappy & Grabby] hole preset \"{gone}\" deleted.");
                    ImGui.CloseCurrentPopup();
                }
                ImGui.SameLine();
                if(ImGui.Button("Cancel##holepresetno", new Vector2(90 * scale, 0))) { holePresetDelete = -1; ImGui.CloseCurrentPopup(); }
            }
            PluginTip.EndPopup();
        } else if(!holePresetDeleteAsk) holePresetDelete = -1;
        return changed;
    }

    private void HolePresetAutoLoad(nint actor) {
        if(actor == 0 || !SceneMode) return;
        mainConfig.HolePresets ??= new List<HolePreset>();
        var actorKey = GposeActorPresetKey(actor);
        if(actorKey.Length == 0) return;
        var last = mainConfig.HolePresetLastByActor.FirstOrDefault(kv => string.Equals(kv.Key, actorKey, StringComparison.OrdinalIgnoreCase)).Value ?? string.Empty;
        var legacyKey = GposeActorPresetLegacyKey(actor);
        if(last.Length == 0 && legacyKey.Length > 0)
            last = mainConfig.HolePresetLastByActor.FirstOrDefault(kv => string.Equals(kv.Key, legacyKey, StringComparison.OrdinalIgnoreCase)).Value ?? string.Empty;
        var preset = last.Length > 0 ? mainConfig.HolePresets.FirstOrDefault(p => p.Name == last && HolePresetHasActor(p, actorKey)) : null;
        if(preset == null && legacyKey.Length > 0)
            preset = last.Length > 0 ? mainConfig.HolePresets.FirstOrDefault(p => p.Name == last && HolePresetHasActor(p, legacyKey)) : null;
        if(preset == null && legacyKey.Length > 0)
            preset = mainConfig.HolePresets.LastOrDefault(p => HolePresetHasActor(p, legacyKey));
        preset ??= mainConfig.HolePresets.LastOrDefault(p => HolePresetHasActor(p, actorKey));
        if(preset != null) HolePresetLoad(preset, false, false);
    }

    private void HolePresetAutoLoadLocal() {
        if(SceneMode) return;
        mainConfig.HolePresets ??= new List<HolePreset>();
        var preset = mainConfig.HolePresetLast.Length > 0 ? mainConfig.HolePresets.FirstOrDefault(p => p.Name == mainConfig.HolePresetLast) : null;
        if(preset != null) HolePresetLoad(preset, false, false);
    }

    /// <summary>Yours - the same preset identity GPose gives "yourself" by default, so a preset saved while posing as
    /// yourself there is the one found again out here (and the other way round).</summary>
    private void HolePresetAutoLoadSelf() {
        mainConfig.HolePresets ??= new List<HolePreset>();
        var actorKey = SelfPresetKey();
        if(actorKey.Length == 0) { HolePresetAutoLoadLocal(); return; }
        var last = mainConfig.HolePresetLastByActor.FirstOrDefault(kv => string.Equals(kv.Key, actorKey, StringComparison.OrdinalIgnoreCase)).Value ?? string.Empty;
        var preset = last.Length > 0 ? mainConfig.HolePresets.FirstOrDefault(p => p.Name == last && HolePresetHasActor(p, actorKey)) : null;
        preset ??= mainConfig.HolePresets.LastOrDefault(p => HolePresetHasActor(p, actorKey));
        if(preset != null) { HolePresetLoad(preset, false, false); return; }
        HolePresetAutoLoadLocal();
    }

    private void HolePresetLoad(HolePreset preset, bool announce = true, bool associate = true) {
        if(associate) AssociateHolePreset(preset);
        var target = EditingSettings;
        target.DpsHoles = new DpsHole[3];
        for(var h = 0; h < 3; h++) target.DpsHoles[h] = preset.Holes is { Length: 3 } saved && saved[h] is { Set: true } one ? CopyHole(one) : DpsDefault(h);
        if(target != mainConfig && gposeEditing != 0) RebuildStyle(gposeEditing);
        holeActivePresets[gposeEditing != 0 && SceneMode ? gposeEditing : 0] = preset.Name;
        var actorKey = HolePresetActor();
        if(actorKey.Length > 0) mainConfig.HolePresetLastByActor[actorKey] = preset.Name;
        else mainConfig.HolePresetLast = preset.Name;
        Save();
        if(announce) Say($"[Slappy & Grabby] hole preset \"{preset.Name}\" loaded{(target != mainConfig ? $" for {GposeActorName(gposeEditing)}" : string.Empty)}.");
    }
}
