using System.Collections.Generic;
using System.Linq;

namespace GrabbySlappy;

/// <summary>A saved preset that's tied to whoever had it on.</summary>
internal interface IOwnedPreset {
    string Name { get; }
    string Actor { get; set; }     // (one only, as first saved)
    List<string> Actors { get; }
}

/// <summary>One kind of preset (DPS or holes): whom each is tied to, which each one has on, and which each had last.</summary>
internal sealed class PresetMemory(Settings config, ActorSettings actorSettings, PresetKeys keys, bool holes) {
    private readonly Dictionary<nint, string> active = ByAddress.Map<string>();   // (by actor - 0: yours, edited as yourself)

    private Dictionary<string, string> LastByActor => holes ? config.HolePresetLastByActor : config.DpsPresetLastByActor;
    private string LastLocal {
        get => holes ? config.HolePresetLast : config.DpsPresetLast;
        set { if(holes) config.HolePresetLast = value; else config.DpsPresetLast = value; }
    }
    private nint Now => actorSettings.EditedActor != 0 && actorSettings.SceneMode ? actorSettings.EditedActor : 0;

    internal string Active(nint actor) => active.TryGetValue(actor, out var name) ? name : string.Empty;

    /// <summary>Which of these is on for whoever's edited now (-1: none).</summary>
    internal int Picked<T>(List<T> all) where T : class, IOwnedPreset {
        var name = Active(Now);
        if(name.Length == 0) return -1;
        var key = keys.Edited();
        return all.FindIndex(p => p.Name == name && Has(p, key));
    }

    internal static bool Has(IOwnedPreset preset, string key) =>
        key.Length == 0 ? preset.Actor.Length == 0 : PresetKeys.Same(preset.Actor, key) || preset.Actors.Any(a => PresetKeys.Same(a, key));

    /// <summary>Whom it's tied to, as a list says it - none: empty.</summary>
    internal static string Tied(IOwnedPreset preset) {
        var all = preset.Actors.ToList();
        if(preset.Actor.Length > 0 && !all.Contains(preset.Actor)) all.Insert(0, preset.Actor);
        return string.Join(", ", all.Select(PresetKeys.Label));
    }

    /// <summary>(Loaded or saved by hand) tied to whoever's edited now, and to no other of its kind. Any number may share one.</summary>
    internal void Tie<T>(IEnumerable<T> all, T chosen) where T : class, IOwnedPreset {
        var key = keys.Edited();
        if(key.Length == 0) return;
        foreach(var other in all) {
            if(ReferenceEquals(other, chosen)) continue;
            other.Actors.RemoveAll(a => PresetKeys.Same(a, key));
            if(PresetKeys.Same(other.Actor, key)) other.Actor = string.Empty;
        }
        if(!Has(chosen, key)) chosen.Actors.Add(key);
    }

    /// <summary>It's on for whoever's edited now: shown as theirs, and theirs again next time.</summary>
    internal void Took(string name) {
        active[Now] = name;
        var key = keys.Edited();
        if(key.Length > 0) LastByActor[key] = name;
        else LastLocal = name;
    }

    /// <summary>The one to load by itself for them (0: yourself): the last they had, else the latest tied to them.</summary>
    internal T? Remembered<T>(List<T> all, nint actor) where T : class, IOwnedPreset {
        string Last(string key) => LastByActor.FirstOrDefault(kv => string.Equals(kv.Key, key, System.StringComparison.OrdinalIgnoreCase)).Value ?? string.Empty;
        T? Named(string name, string key) => name.Length > 0 ? all.FirstOrDefault(p => p.Name == name && Has(p, key)) : null;
        T? Latest(string key) => all.LastOrDefault(p => Has(p, key));
        if(actor == 0) {
            var self = keys.Self();
            if(self.Length > 0 && (Named(Last(self), self) ?? Latest(self)) is { } own) return own;
            return actorSettings.SceneMode ? null : all.FirstOrDefault(p => p.Name == LastLocal);
        }
        if(!actorSettings.SceneMode) return null;
        var actorKey = keys.Of(actor);
        if(actorKey.Length == 0) return null;
        var legacy = keys.Legacy(actor);
        var name = Last(actorKey);
        if(name.Length == 0 && legacy.Length > 0) name = Last(legacy);
        return Named(name, actorKey) ?? (legacy.Length > 0 ? Named(name, legacy) ?? Latest(legacy) : null) ?? Latest(actorKey);
    }

    /// <summary>(An actor of yours removed) what it had is let go - one made in its place doesn't come up with it as "last".
    /// True: something saved changed.</summary>
    internal bool Forget(nint actor) {
        active.Remove(actor);
        var own = new[] { keys.Of(actor), keys.Legacy(actor) };
        var gone = LastByActor.Keys.Where(k => own.Any(o => o.Length > 0 && string.Equals(o, k, System.StringComparison.OrdinalIgnoreCase))).ToList();
        foreach(var key in gone) LastByActor.Remove(key);
        return gone.Count > 0;
    }

    /// <summary>That preset deleted: only those who had it lose it.</summary>
    internal void Deleted(string name) {
        foreach(var actor in active.Where(kv => kv.Value == name).Select(kv => kv.Key).ToList()) active.Remove(actor);
        foreach(var key in LastByActor.Where(kv => kv.Value == name).Select(kv => kv.Key).ToList()) LastByActor.Remove(key);
        if(LastLocal == name) LastLocal = string.Empty;
    }
}
