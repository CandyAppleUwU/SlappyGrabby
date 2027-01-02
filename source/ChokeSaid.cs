using System;
using System.Collections.Generic;
using System.Text.Json;

namespace GrabbySlappy;

/// <summary>What a pair says of being choked: whose hands they take, whose they've just refused, how much breath they've left - and whose throat they hold.</summary>
internal sealed class ChokeSaid {
    internal const int Most = 16;   // (codes in a list)

    private readonly HashSet<string> takes = new(), refuses = new();
    private float breath = 1, fight, free;

    internal bool Takes(string uid) => takes.Contains(uid);
    internal bool Refuses(string uid) => refuses.Contains(uid);
    /// <summary>How much breath they've left as it's seen here, 1 all of it: gone over to what they say.</summary>
    internal float Breath { get; private set; } = 1;

    /// <summary>How much they struggle, and how far they've got themselves free: 0 to 1.</summary>
    internal float Fight => fight;
    internal float Free => free;
    /// <summary>Whose throat they hold, or reach for. Null: nobody's.</summary>
    internal ThroatTold? Holds { get; private set; }

    internal void Step(float dt) => Breath += (breath - Breath) * (1 - MathF.Exp(-dt * 5));

    internal void Hear(JsonElement d) {
        Codes(d, "chk", takes);
        Codes(d, "chn", refuses);
        breath = Math.Clamp(Num(d, "brt", 1), 0, 1);
        fight = Math.Clamp(Num(d, "chf", 0), 0, 1);
        free = Math.Clamp(Num(d, "che", 0), 0, 1);
        Holds = d.TryGetProperty("thr", out var thr) && thr.ValueKind == JsonValueKind.Object && thr.TryGetProperty("to", out var to) && to.ValueKind == JsonValueKind.String && to.GetString() is { Length: > 0 and <= 64 } who
            ? new(who, Int(thr, "b", 0) == 2, Int(thr, "b", 0) == 0, Int(thr, "bh", 0) == 1, Math.Clamp(Num(thr, "sq", 0), 0, 1), Math.Clamp(Num(thr, "lf", 0), 0, 1)) : null;
    }

    private static void Codes(JsonElement d, string word, HashSet<string> into) {
        into.Clear();
        if(!d.Says(word, out var list) || list.ValueKind != JsonValueKind.Array) return;
        foreach(var one in list.EnumerateArray()) if(into.Count < Most && one.ValueKind == JsonValueKind.String && one.GetString() is { Length: > 0 and <= 32 } uid) into.Add(uid);
    }
}
