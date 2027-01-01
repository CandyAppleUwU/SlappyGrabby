using System;
using PolicyValue = GrabbySlappy.Settings.EmotePolicy;

namespace GrabbySlappy;

/// <summary>Independent DPS choices by spot, with an unset choice following the default for its type.</summary>
[Serializable]
public record struct DpsPermissions {
    public PolicyValue? Vaginal { get; set; }
    public PolicyValue? Anal { get; set; }
    public PolicyValue? Oral { get; set; }
    public PolicyValue? Hands { get; set; }
    public PolicyValue? Boobs { get; set; }

    internal static readonly (int Spot, string Label)[] Types = [(0, "Vaginal"), (1, "Anal"), (2, "Oral"), (3, "Hands"), (5, "Boobs")];

    internal static string Scope(int spot) => spot switch {
        3 or 4 => "\nAlways allows both hands with this partner, including fingering.",
        2 => "\nAlways allows oral DPS with this partner, including rimming.",
        _ => "\nAlways allows this DPS type with this partner.",
    };

    internal readonly PolicyValue? At(int spot) => spot switch {
        0 => Vaginal, 1 => Anal, 2 => Oral, 3 or 4 => Hands, 5 => Boobs, _ => PolicyValue.Deny,
    };

    internal void Set(int spot, PolicyValue? value) {
        switch(spot) {
            case 0: Vaginal = value; break;
            case 1: Anal = value; break;
            case 2: Oral = value; break;
            case 3 or 4: Hands = value; break;
            case 5: Boobs = value; break;
        }
    }

    private static DpsPermissions All(PolicyValue policy) =>
        new() { Vaginal = policy, Anal = policy, Oral = policy, Hands = policy, Boobs = policy };

    // Old saves had a single tick, also used for toys and other 18+ actions. Split it before changes to either side.
    internal static DpsPermissions Defaults(Settings c) => c.DpsTypes ?? All(c.DefDpsOk ? PolicyValue.Allow : c.AutoDenyDps ? PolicyValue.Deny : PolicyValue.Ask);

    internal static void Split(Settings c) {
        c.DpsTypes ??= Defaults(c);
        foreach(var pair in c.SyncPairs) pair.DpsTypes ??= Choices(c, pair, null);
        foreach(var character in c.CharacterSyncs.Values)
            if(character?.Pairs != null)
                foreach(var pair in character.Pairs) pair.DpsTypes ??= Choices(c, pair, null);
    }

    internal static DpsPermissions Choices(Settings c, SyncPair? direct, AutoPairPref? auto) {
        if(direct == null && auto == null) return default;
        if((direct != null ? direct.DpsTypes : auto!.DpsTypes) is { } saved) return saved;
        var allowed = direct?.DpsOk ?? auto!.DpsOk;
        var owned = direct == null && auto is { Own: > 0 } && (auto.Own & AutoPairPref.OwnDps) != 0;
        if(direct == null && !owned && allowed == c.DefDpsOk) return default;
        if(allowed) return All(PolicyValue.Allow);
        return c.DefDpsOk || owned ? All(c.AutoDenyDps && !c.DefDpsOk ? PolicyValue.Deny : PolicyValue.Ask) : default;
    }

    internal static PolicyValue Policy(Settings config, string uid, AutoPairPref? auto, int spot, bool prompt = true) {
        SyncPair? direct = null;
        foreach(var pair in config.SyncPairs) if(pair.Uid == uid) { direct = pair; break; }
        return Choices(config, direct, auto).Effective(config, spot, prompt);
    }

    // Hidden questions get a no. Hiding them doesn't change an answer already given or what goes out on the wire.
    internal readonly PolicyValue Effective(Settings config, int spot, bool prompt = true) {
        var policy = At(spot) ?? Defaults(config).At(spot) ?? PolicyValue.Ask;
        return policy switch {
            PolicyValue.Allow => PolicyValue.Allow,
            PolicyValue.Ask when !prompt || AdultOptions.AdultShown(config) => PolicyValue.Ask,
            _ => PolicyValue.Deny,
        };
    }

    internal static bool Allow(Settings config, string uid, AutoPairPref? auto, int spot) {
        foreach(var pair in config.SyncPairs) if(pair.Uid == uid) {
            var choices = Choices(config, pair, null);
            choices.Set(spot, PolicyValue.Allow);
            pair.DpsTypes = choices;
            return true;
        }
        if(auto == null) return false;
        var own = Choices(config, null, auto);
        own.Set(spot, PolicyValue.Allow);
        auto.DpsTypes = own;
        return true;
    }

    internal readonly bool Refuses {
        get {
            foreach(var (spot, _) in Types) if(At(spot) is PolicyValue.Ask or PolicyValue.Deny) return true;
            return false;
        }
    }

    // A replacement code inherits refusals. Removing a direct pair can also take back an earlier auto-pair grant.
    internal readonly DpsPermissions RestrictedBy(DpsPermissions limits) {
        var result = this;
        foreach(var (spot, _) in Types) {
            var limit = limits.At(spot);
            if(limit == PolicyValue.Deny || At(spot) != PolicyValue.Deny && (limit == PolicyValue.Ask || At(spot) == PolicyValue.Allow && limit == null))
                result.Set(spot, limit);
        }
        return result;
    }
}
