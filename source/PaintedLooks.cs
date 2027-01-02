using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GrabbySlappy;

/// <summary>Whose picture is whose, of props that have one of our own on them (PropRig.Faces): the game has each picture once for everybody, by its name, so each that's out has another one of the names there are for it.</summary>
internal static class PaintedLooks {
    private const string Begins = "face";

    /// <summary>The part of its look that says which name it has: the one it had, else the first nobody has. (More of them out than there are names: the last is shared)</summary>
    internal static string Skin(RpItem item, IEnumerable<RpItem> all) {
        if(Number(item.Look) >= 0) return SkinPart(item.Look);
        var most = item.P.Rig.Faces; ulong taken = 0;
        foreach(var other in all) if(other != item && other.P.Type == item.P.Type && Number(other.Look) is >= 0 and < 64 and var n) taken |= 1ul << n;
        var free = 0; while(free < most - 1 && (taken >> free & 1) != 0) free++;
        return Begins + SlappyProps.PropFiles.Face(free);
    }
    /// <summary>What that look's picture ends with, by its name on this computer and in the game. Empty: it has none.</summary>
    internal static byte[] Ending(string look) => Number(look) is >= 0 and var n ? Encoding.UTF8.GetBytes($"rp_{TypePart(look)}_b_{SlappyProps.PropFiles.Face(n)}.tex") : [];

    private static int Number(string look) {
        if(look.Length == 0) return -1;
        var skin = SkinPart(look);
        return skin.StartsWith(Begins, StringComparison.Ordinal) && int.TryParse(skin.AsSpan(Begins.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1;
    }
}
