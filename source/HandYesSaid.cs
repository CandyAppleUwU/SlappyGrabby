using System.Collections.Generic;
using System.Text.Json;

namespace GrabbySlappy;

/// <summary>What a pair says of one thing that hands do to them: whose hands they take, whose they've just refused.</summary>
internal sealed class HandYesSaid(string yes, string no) {
    internal const int Most = 16;   // (codes in a list)

    private readonly HashSet<string> takes = new(), refuses = new();

    /// <summary>The words those two are said with.</summary>
    internal string Yes => yes;
    internal string No => no;

    internal bool Takes(string uid) => takes.Contains(uid);
    internal bool Refuses(string uid) => refuses.Contains(uid);

    internal void Hear(JsonElement d) {
        Codes(d, yes, takes);
        Codes(d, no, refuses);
    }

    private static void Codes(JsonElement d, string word, HashSet<string> into) {
        into.Clear();
        if(!d.TryGetProperty(word, out var list) || list.ValueKind != JsonValueKind.Array) return;
        foreach(var one in list.EnumerateArray()) if(into.Count < Most && one.ValueKind == JsonValueKind.String && one.GetString() is { Length: > 0 and <= 32 } uid) into.Add(uid);
    }
}
