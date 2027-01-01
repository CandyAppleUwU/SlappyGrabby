using System;
using System.Linq;
using System.Text.Json;

namespace GrabbySlappy;

/// <summary>The actions involving the invited player, with exact live spots kept separate from the categories shown for consent.</summary>
internal readonly record struct AnimDps(int Spots, int FromHost, int ToHost) {
    internal static AnimDps Read(JsonElement packet, JsonElement roles, string self) {
        var live = packet.TryGetProperty("d", out var links);
        if(!live && !packet.TryGetProperty("dc", out links)) return default;
        var count = roles.GetArrayLength();
        if(count is < 2 or > 6 || links.GetArrayLength() > 6) throw new JsonException();
        var me = -1;
        for(var i = 0; i < count; i++)
            if(roles[i][0].GetString() == self) me = i;
        var spots = 0;
        var from = 0;
        var to = 0;
        foreach(var link in links.EnumerateArray()) {
            if(link.GetArrayLength() != 3) throw new JsonException();
            var giver = link[0].GetInt32();
            var receiver = link[1].GetInt32();
            var spot = link[2].GetInt32();
            if(giver < 0 || giver >= count || receiver < 0 || receiver >= count || giver == receiver || spot is < 0 or > 5) throw new JsonException();
            if(giver != me && receiver != me) continue;
            spots |= 1 << spot;
            // Another guest still needs permission in their own right. Only the host made this request.
            if(live && giver == 0) from |= 1 << spot;
            if(live && receiver == 0) to |= 1 << spot;
        }
        return new(spots, from, to);
    }

    internal bool Allows(int spot, bool bottom) =>
        spot is >= 0 and <= 5 && ((bottom ? ToHost : FromHost) & (1 << spot)) != 0;

    internal string Question(int ask) {
        var text = string.Empty;
        if((ask & FromHost) != 0) text += $"\nYou receive: {Describe(ask & FromHost)}.";
        if((ask & ToHost) != 0) text += $"\nYou give: {Describe(ask & ToHost)}.";
        var other = ask & ~(FromHost | ToHost);
        if(other != 0) text += $"\nAnimation only: {Describe(other)}.";
        return text;
    }

    internal static string Describe(int spots) {
        string[] names = ["vaginal", "anal", "oral", "left hand", "right hand", "boobs"];
        return string.Join(", ", names.Where((_, spot) => (spots & (1 << spot)) != 0));
    }
}
