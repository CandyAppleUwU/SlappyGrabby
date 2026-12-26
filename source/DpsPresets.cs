using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using Dalamud.Bindings.ImGui;

namespace GrabbySlappy;

/// <summary>A saved DPS setup: its settings (as text) and, made in GPose, who gives into whose spot there (by name).</summary>
public sealed class DpsPreset {
    public string Name = string.Empty;
    // Actor is kept for configurations written by the previous version.
    public string Actor = string.Empty;
    public List<string> Actors = new();
    public string Settings = "{}";
    public List<DpsPresetPair> Pairs = new();
}

public sealed class DpsPresetPair {
    public string Giver = string.Empty, Receiver = string.Empty;
    public int Spot;
    public int Kind;   // (a hand: 1 fingering her pussy, 2 the butthole; a mouth: 2 a rimjob - 0, or saved before it was kept: neither)
}

// DPS presets (the DPS window, above its dropdowns): every DPS setting saved under a name - and in GPose who's posed into
// whom - loaded again (in GPose: the pairs found again by name among the actors there), or deleted (asked first).
public sealed partial class Plugin {
    // (what a preset holds: every persistent setting exposed in the DPS window, including picked spots and local sound settings)
    private static readonly string[] DpsPresetFields = {
        "AutoAlign", "PlapOn", "PlapBoost", "PlapSound", "PlapFar", "RoomEcho", "JiggleOn", "JiggleStrength", "JigglePartStyle", "ReactOn", "ReactStrength", "IHavePenis", "IHavePussy", "HolesFit",
        "BellyDepthFrom", "BellyDepthTo", "MouthOpens", "MouthJaw", "ThroatOn", "ThroatStrength", "ThroatDepthFrom", "ThroatDepthTo",
        "BjSucks", "BjGags", "BjVolume", "BjGagVolume", "BjSuckSound", "BjGagSound", "ButtholeOpens", "ButtholeStrength", "PussyOpens", "PussyStrength", "PussyGapes", "ButtholeGapes", "BellyFills", "PenisSoftens", "PenisRests", "PenisPhysicsOn", "BallPhysics", "BallDroop", "BallDroopMost", "BallLower", "PenisStaysHard", "PenisSoftAfterCums", "BallsShrink", "PenisSwingUp", "PenisSwingDown", "PenisSwingSides", "PenisSoftOut", "PenisSoftUp",
        "TitsMove", "TitsBob", "TitsDepth", "TitsMirror", "TitsCrouch", "OralBob", "OralBobSpeed", "OralBobFrom", "OralBobTo", "OralLick", "OralLickSpeed", "OralLickLength", "OralLickGap", "OralRimGap", "OralTongue", "OralLickVolume",
        "FacesOn", "FaceStrength", "FaceStyle", "FaceTongue", "FaceTongueLift", "FaceTongueSide", "FaceGiverStyle", "FaceGiverTongue", "FaceDrool", "FaceLipRest", "FaceTongueRest",
        "MoanOn", "MoanVoice", "MoanVoiceMale", "MoanGender", "MoanVolume", "MoanRate", "MoanFar", "MouthFar",
        "KnotOn", "KnotAtCm", "KnotGiveCm", "DangleParts", "DangleNoLeft", "DangleNoRight", "DangleStrength", "DangleStyle", "HandStrokes", "DpsHoles",
        "CumOn", "CumColor", "CumGlow", "CumThickness", "CumRopeThickMin", "CumRopeThickMax", "CumDistanceMin", "CumDistanceMax", "CumEyeClose", "CumDroplets", "CumSplats", "CumAmount", "CumSpread", "CumShowTip", "DpsSpeed",
        // (sounds: on, how loud, and how far they're heard)
        "SndStrokeOn", "SndStrokeVolume", "SndStrokeFar", "SndFingerOn", "SndFingerVolume", "SndFingerFar", "SndTitsOn", "SndTitsVolume", "SndTitsFar", "SndSquelchOn", "SndSquelchVolume", "SndSquelchFar",
        "SndThrobOn", "SndThrobVolume", "SndThrobFar", "SndHeartOn", "SndHeartVolume",
        // (climax, liquids, and their picked body locations)
        "ClimaxUi", "HeartScale", "HeartOpacity",
        "HeartHideWithUi", "SquirtOnClimax", "LactateOnClimax", "MilkDrips", "PussyDrips", "MilkDripsDps", "MilkThickness", "SquirtThickness", "MilkSpot", "MilkSpotSet", "SquirtSpot", "SquirtSpotSet",
        "SquirtAim", "MilkAim", "SquirtAimSide", "MilkAimSide", "SquirtPower", "MilkPower",
        // (picked penis tip, dangling, Grab Tits, the test toy and its offsets)
        "PenisTip", "PenisTipSet", "PenisTipF", "PenisTipSetF", "DripTipAlong", "DripTipUp", "DripTipSide", "CumTipAlong", "CumTipUp", "CumTipSide", "CumTipPitch", "CumTipYaw",
        "CumTipAlongF", "CumTipUpF", "CumTipSideF", "CumTipPitchF", "CumTipYawF", "PenisPermaSoft", "PermaDangle", "GrabTitsMode", "GrabTitsSpeed", "DpsToyHole", "DpsToySpeed", "DpsToySize", "DpsPropOffsets",
        // (cages: squirting in them - which cages are on is kept apart, "CagesOn")
        "CageSquirt", "CageSquirtStyle",
    };
    private static readonly HashSet<string> DpsPresetGlobalFields = new(StringComparer.Ordinal) {
        "CumOn", "HeartHideWithUi", "HolesFit", "DpsSpeed", "PlapFar", "MoanFar", "MouthFar",
        "SndStrokeFar", "SndFingerFar", "SndTitsFar", "SndSquelchFar", "SndThrobFar",
    };
    private static readonly JsonSerializerOptions DpsPresetJson = new() { IncludeFields = true };

    private string dpsPresetName = string.Empty;
    private int dpsPresetPicked = -1;
    private int dpsPresetDelete = -1;
    private bool dpsPresetDeleteAsk;

    private readonly Dictionary<nint, string> dpsActivePresets = new();

    private string DpsPresetActor() => gposeEditing != 0 && SceneMode ? GposeActorPresetKey(gposeEditing) : SelfPresetKey();

    private bool ClearDpsPresetLast(nint actor) {
        var keys = new[] { GposeActorPresetKey(actor), GposeActorPresetLegacyKey(actor) }.Where(k => k.Length > 0).ToList();
        var removed = false;
        foreach(var key in mainConfig.DpsPresetLastByActor.Keys.Where(k => keys.Any(a => string.Equals(a, k, StringComparison.OrdinalIgnoreCase))).ToList()) {
            removed |= mainConfig.DpsPresetLastByActor.Remove(key);
        }
        return removed;
    }

    private static bool DpsPresetHasActor(DpsPreset preset, string actor) {
        if(actor.Length == 0) return preset.Actor.Length == 0;
        var old = actor.StartsWith("MCDF:", StringComparison.Ordinal) ? actor[5..] : actor.StartsWith("Clone:", StringComparison.Ordinal) ? actor[6..] : string.Empty;
        return string.Equals(preset.Actor, actor, StringComparison.OrdinalIgnoreCase) || preset.Actors.Any(a => string.Equals(a, actor, StringComparison.OrdinalIgnoreCase)) || old.Length > 0 && (string.Equals(preset.Actor, old, StringComparison.OrdinalIgnoreCase) || preset.Actors.Any(a => string.Equals(a, old, StringComparison.OrdinalIgnoreCase)));
    }

    private void AssociateDpsPreset(DpsPreset preset) {
        var actor = DpsPresetActor();
        if(actor.Length == 0) return;
        foreach(var other in (mainConfig.DpsPresets ?? new List<DpsPreset>()).Where(other => !ReferenceEquals(other, preset))) {
            other.Actors.RemoveAll(a => DpsPresetHasActor(new DpsPreset { Actor = a }, actor));
            if(DpsPresetHasActor(new DpsPreset { Actor = other.Actor }, actor)) other.Actor = string.Empty;
        }
        if(!DpsPresetHasActor(preset, actor)) preset.Actors.Add(actor);
    }

    private static string DpsPresetActors(DpsPreset preset) {
        var actors = preset.Actors.ToList();
        if(preset.Actor.Length > 0 && !actors.Contains(preset.Actor)) actors.Insert(0, preset.Actor);
        return string.Join(", ", actors.Select(DpsPresetActorLabel));
    }

    private static string DpsPresetActorLabel(string actor) {
        if(actor.StartsWith("MCDF:", StringComparison.Ordinal)) {
            var file = actor[5..];
            var slash = Math.Max(file.LastIndexOf('\\'), file.LastIndexOf('/'));
            file = slash >= 0 ? file[(slash + 1)..] : file;
            var dot = file.LastIndexOf('.');
            return dot > 0 ? file[..dot] : file;
        }
        return actor.StartsWith("Clone:", StringComparison.Ordinal) ? actor[6..] : actor;
    }

    internal string DpsActivePresetName(nint actor) => dpsActivePresets.TryGetValue(actor, out var name) ? name : string.Empty;

    private void DpsPresetPickedSync(List<DpsPreset> presets) {
        var actor = gposeEditing != 0 && SceneMode ? gposeEditing : 0;
        var active = DpsActivePresetName(actor);
        dpsPresetPicked = active.Length == 0 ? -1 : presets.FindIndex(p => p.Name == active && DpsPresetHasActor(p, DpsPresetActor()));
    }

    private void DpsPresetAutoLoad(nint actor) {
        if(actor == 0 || !SceneMode) return;
        mainConfig.DpsPresets ??= new List<DpsPreset>();
        var actorKey = GposeActorPresetKey(actor);
        if(actorKey.Length == 0) return;
        var last = mainConfig.DpsPresetLastByActor.FirstOrDefault(kv => string.Equals(kv.Key, actorKey, StringComparison.OrdinalIgnoreCase)).Value ?? string.Empty;
        var legacyKey = GposeActorPresetLegacyKey(actor);
        if(last.Length == 0 && legacyKey.Length > 0)
            last = mainConfig.DpsPresetLastByActor.FirstOrDefault(kv => string.Equals(kv.Key, legacyKey, StringComparison.OrdinalIgnoreCase)).Value ?? string.Empty;
        var preset = last.Length > 0 ? mainConfig.DpsPresets.FirstOrDefault(p => p.Name == last && DpsPresetHasActor(p, actorKey)) : null;
        if(preset == null && legacyKey.Length > 0)
            preset = last.Length > 0 ? mainConfig.DpsPresets.FirstOrDefault(p => p.Name == last && DpsPresetHasActor(p, legacyKey)) : null;
        if(preset == null && legacyKey.Length > 0)
            preset = mainConfig.DpsPresets.LastOrDefault(p => DpsPresetHasActor(p, legacyKey));
        preset ??= mainConfig.DpsPresets.LastOrDefault(p => DpsPresetHasActor(p, actorKey));
        if(preset != null) DpsPresetLoad(preset, false, false, false);
    }

    private void DpsPresetAutoLoadLocal() {
        if(SceneMode) return;
        mainConfig.DpsPresets ??= new List<DpsPreset>();
        var preset = mainConfig.DpsPresetLast.Length > 0 ? mainConfig.DpsPresets.FirstOrDefault(p => p.Name == mainConfig.DpsPresetLast) : null;
        if(preset != null) DpsPresetLoad(preset, false, false, false);
    }

    /// <summary>Yours - the same preset identity GPose gives "yourself" by default, so a preset saved while posing as
    /// yourself there is the one found again out here (and the other way round).</summary>
    private void DpsPresetAutoLoadSelf() {
        mainConfig.DpsPresets ??= new List<DpsPreset>();
        var actorKey = SelfPresetKey();
        if(actorKey.Length == 0) { DpsPresetAutoLoadLocal(); return; }
        var last = mainConfig.DpsPresetLastByActor.FirstOrDefault(kv => string.Equals(kv.Key, actorKey, StringComparison.OrdinalIgnoreCase)).Value ?? string.Empty;
        var preset = last.Length > 0 ? mainConfig.DpsPresets.FirstOrDefault(p => p.Name == last && DpsPresetHasActor(p, actorKey)) : null;
        preset ??= mainConfig.DpsPresets.LastOrDefault(p => DpsPresetHasActor(p, actorKey));
        if(preset != null) { DpsPresetLoad(preset, false, false, false); return; }
        DpsPresetAutoLoadLocal();
    }

    private string DpsPresetSave() {
        var values = new Dictionary<string, object?>();
        foreach(var name in DpsPresetFields)
            if(typeof(Settings).GetField(name, BindingFlags.Public | BindingFlags.Instance) is { } field)
                values[name] = field.GetValue(DpsPresetGlobalFields.Contains(name) ? mainConfig : EditingSettings);
        // (the cages switched on: by their ids - the cages themselves stay in your settings)
        values["CagesOn"] = (EditingSettings.Cages ?? new List<CageSetup>()).Where(c => c.On).Select(c => c.Id).ToList();
        return JsonSerializer.Serialize(values, DpsPresetJson);
    }

    private void DpsPresetLoad(DpsPreset preset, bool announce = true, bool loadPairs = true, bool associate = true) {
        if(associate) AssociateDpsPreset(preset);
        var target = EditingSettings;   // (GPose: the actor picked's own - else yours)
        try {
            using var doc = JsonDocument.Parse(preset.Settings);
            // (every DPS setting: as the preset has it - one it doesn't have (saved before it was a setting, or unreadable):
            // as it comes, not left as it was)
            foreach(var name in DpsPresetFields) {
                if(typeof(Settings).GetField(name, BindingFlags.Public | BindingFlags.Instance) is not { } field) continue;
                var fieldTarget = DpsPresetGlobalFields.Contains(name) ? mainConfig : target;
                var read = false;
                if(doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(name, out var value))
                    try { if(value.Deserialize(field.FieldType, DpsPresetJson) is { } got) { field.SetValue(fieldTarget, got); read = true; } } catch(Exception) { }
                if(!read) ResetPut(fieldTarget, SettingsDefaults, name);
            }
            // (the cages: on as the preset saved them - one saved before cages, or not in it: off)
            var cagesOn = new HashSet<string>();
            if(doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("CagesOn", out var on) && on.ValueKind == JsonValueKind.Array)
                foreach(var id in on.EnumerateArray()) if(id.ValueKind == JsonValueKind.String && id.GetString() is { } s) cagesOn.Add(s);
            foreach(var cage in target.Cages ?? new List<CageSetup>()) cage.On = cagesOn.Contains(cage.Id);
        } catch(Exception ex) { Log.Warning($"[dps presets] {preset.Name} couldn't be read: {ex.Message}"); }
        if(target != mainConfig && gposeEditing != 0) RebuildStyle(gposeEditing);
        // (in GPose: its pairs, found again by name among the actors here)
        if(loadPairs && Client.IsGPosing && preset.Pairs.Count > 0) {
            var actors = DpsPoseActors();
            nint Find(string name) {
                if(name.Length == 0) return 0;
                foreach(var (address, _) in actors)
                    if(string.Equals(GposeActorPresetKey(address), name, StringComparison.OrdinalIgnoreCase)) return address;
                foreach(var (address, _) in actors) {
                    if(string.Equals(GposeActorName(address), name, StringComparison.OrdinalIgnoreCase)) return address;
                    var legacy = GposeActorPresetLegacyKey(address);
                    if(legacy.Length > 0 && string.Equals(legacy, name, StringComparison.OrdinalIgnoreCase)) return address;
                }
                return 0;
            }
            dpsPose.Clear();
            dpsPoseKinds.Clear();
            var missing = 0;
            foreach(var pair in preset.Pairs) {
                var giver = Find(pair.Giver);
                var receiver = Find(pair.Receiver);
                if(giver == 0 || receiver == 0) { missing++; continue; }
                DpsPoseAdd(giver, receiver, pair.Spot);
                if(pair.Kind is 1 or 2 && dpsPose.Contains((giver, receiver, pair.Spot))) dpsPoseKinds[(giver, receiver, pair.Spot)] = pair.Kind;
            }
            if(missing > 0) Say($"[Slappy & Grabby] preset \"{preset.Name}\": {missing} of its pairs aren't here (by name).");
        }
        var actorKey = DpsPresetActor();
        if(actorKey.Length > 0) mainConfig.DpsPresetLastByActor[actorKey] = preset.Name;
        else mainConfig.DpsPresetLast = preset.Name;
        Save();
        dpsActivePresets[gposeEditing != 0 && SceneMode ? gposeEditing : 0] = preset.Name;
        if(announce) Say($"[Slappy & Grabby] DPS preset \"{preset.Name}\" loaded.");
    }

    /// <summary>The settings shown now - and in GPose who's posed into whom - saved under that name (over the one that has it).</summary>
    private void DpsPresetSaveAs(string name) {
        var presets = mainConfig.DpsPresets ??= new List<DpsPreset>();
        var existing = presets.FindIndex(p => p.Name == name);
        var preset = new DpsPreset { Name = name, Settings = DpsPresetSave() };
        if(existing >= 0) {
            preset.Actor = presets[existing].Actor;
            preset.Actors.AddRange(presets[existing].Actors);
        }
        AssociateDpsPreset(preset);
        if(Client.IsGPosing) {
            var actors = DpsPoseActors();
            foreach(var (giver, receiver, spot) in dpsPose)
                preset.Pairs.Add(new DpsPresetPair { Giver = GposeActorPresetKey(giver), Receiver = GposeActorPresetKey(receiver), Spot = spot, Kind = dpsPoseKinds.GetValueOrDefault((giver, receiver, spot)) });
        }
        if(existing >= 0) presets[existing] = preset; else presets.Add(preset);
        dpsPresetPicked = existing >= 0 ? existing : presets.Count - 1;
        var actorKey = DpsPresetActor();
        if(actorKey.Length > 0) mainConfig.DpsPresetLastByActor[actorKey] = preset.Name;
        else mainConfig.DpsPresetLast = preset.Name;
        dpsActivePresets[gposeEditing != 0 && SceneMode ? gposeEditing : 0] = preset.Name;
        Save();
        Say($"[Slappy & Grabby] DPS preset \"{name}\" saved.");
    }

    private void DpsPresetRemove(int at) {
        if(mainConfig.DpsPresets is not { } presets) return;
        var gone = presets[at].Name;
        presets.RemoveAt(at);
        if(dpsPresetPicked == at) dpsPresetPicked = -1;
        else if(dpsPresetPicked > at) dpsPresetPicked--;
        dpsPresetDelete = -1;   // (one being asked about: its place may be another's now)
        foreach(var actor in dpsActivePresets.Where(kv => kv.Value == gone).Select(kv => kv.Key).ToList()) dpsActivePresets.Remove(actor);
        foreach(var actor in mainConfig.DpsPresetLastByActor.Where(kv => kv.Value == gone).Select(kv => kv.Key).ToList()) mainConfig.DpsPresetLastByActor.Remove(actor);
        if(mainConfig.DpsPresetLast == gone) mainConfig.DpsPresetLast = string.Empty;
        Save();
        Say($"[Slappy & Grabby] DPS preset \"{gone}\" deleted.");
    }

    /// <summary>(The DPS window, above its dropdowns) pick a preset to load it, save the settings as one, delete one.</summary>
    internal bool DpsPresetsBar(float scale, float width = 220f, bool big = false) {
        // (yours - kept in your settings even while a GPose actor's are being edited)
        mainConfig.DpsPresets ??= new List<DpsPreset>();
        var presets = mainConfig.DpsPresets;
        DpsPresetPickedSync(presets);
        if(dpsPresetPicked >= presets.Count) dpsPresetPicked = -1;
        var changed = false;
        ImGui.SetNextItemWidth(width * scale);
        if(ImGui.BeginCombo("##dpspresets", dpsPresetPicked >= 0 ? presets[dpsPresetPicked].Name : "Preset")) {
            if(presets.Count == 0) ImGui.TextDisabled("None saved yet.");
            for(var i = 0; i < presets.Count; i++) {
                ImGui.PushID(i);
                var deleteWidth = ImGui.CalcTextSize("Delete").X + ImGui.GetStyle().FramePadding.X * 2;
                 var actors = DpsPresetActors(presets[i]);
                 if(ImGui.Selectable($"{presets[i].Name}{(actors.Length > 0 ? $" ({actors})" : string.Empty)}", i == dpsPresetPicked, ImGuiSelectableFlags.None, new Vector2(ImGui.GetContentRegionAvail().X - deleteWidth - ImGui.GetStyle().ItemSpacing.X, 0))) {
                    dpsPresetPicked = i;
                    dpsPresetName = presets[i].Name;
                    DpsPresetLoad(presets[i]);
                    changed = true;
                }
                ImGui.SameLine();
                if(ImGui.SmallButton("Delete")) { dpsPresetDelete = i; dpsPresetDeleteAsk = true; ImGui.CloseCurrentPopup(); }
                ImGui.PopID();
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        if(ImGui.Button((big ? "SAVE" : "Save") + "##dpspresetsave")) {
            dpsPresetName = dpsPresetPicked >= 0 ? presets[dpsPresetPicked].Name : $"Preset {presets.Count + 1}";
            ImGui.OpenPopup("##dpspresetname");
        }
        if(PluginTip.BeginPopup("##dpspresetname")) {
            ImGui.TextUnformatted(Client.IsGPosing && dpsPose.Count > 0 ? "Save the DPS settings - and who's posed into whom here - as:" : "Save the DPS settings as:");
            ImGui.SetNextItemWidth(220 * scale);
            if(ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
            var enter = ImGui.InputText("##dpspresetnameinput", ref dpsPresetName, 64, ImGuiInputTextFlags.EnterReturnsTrue);
            var name = dpsPresetName.Trim();
            var existing = presets.FindIndex(p => p.Name == name);
            if(existing >= 0) ImGui.TextDisabled("(that name's taken: it's saved over)");
            if(name.Length == 0) ImGui.BeginDisabled();
            if((ImGui.Button(existing >= 0 ? "Save over it" : "Save") || enter) && name.Length > 0) {
                DpsPresetSaveAs(name);
                ImGui.CloseCurrentPopup();
            }
            if(name.Length == 0) ImGui.EndDisabled();
            ImGui.SameLine();
            if(ImGui.Button("Cancel##dpspresetcancel")) ImGui.CloseCurrentPopup();
            PluginTip.EndPopup();
        }
        // deleting one: asked first
        if(dpsPresetDeleteAsk) { dpsPresetDeleteAsk = false; ImGui.OpenPopup("##dpspresetdelete"); }
        if(PluginTip.BeginPopup("##dpspresetdelete")) {
            if(dpsPresetDelete < 0 || dpsPresetDelete >= presets.Count) ImGui.CloseCurrentPopup();
            else {
                ImGui.TextUnformatted($"Delete the preset \"{presets[dpsPresetDelete].Name}\"? This can't be undone.");
                ImGui.Spacing();
                if(ImGui.Button("Delete##dpspresetyes", new Vector2(90 * scale, 0))) {
                    DpsPresetRemove(dpsPresetDelete);
                    ImGui.CloseCurrentPopup();
                }
                ImGui.SameLine();
                if(ImGui.Button("Cancel##dpspresetno", new Vector2(90 * scale, 0))) { dpsPresetDelete = -1; ImGui.CloseCurrentPopup(); }
            }
            PluginTip.EndPopup();
        } else if(!dpsPresetDeleteAsk) dpsPresetDelete = -1;   // (clicked away: not deleted)
        return changed;
    }
}
