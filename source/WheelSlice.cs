using System;
using System.Globalization;
using System.Text;

namespace SlappyProps;

/// <summary>One slice of a wheel to spin: what's written on it, in which colour (0xrrggbb).</summary>
internal readonly record struct WheelSlice(string Name, int Colour) {
    /// <summary>How long a name may be, in letters and as it's sent: thirty of them go out with everything else that's said of you.</summary>
    internal const int Letters = 40, Bytes = 72;

    /// <summary>What anybody typed, fit to be told and shown: one line, not too long, no letter cut in two.</summary>
    internal static string Fit(string? typed) {
        var text = new StringBuilder(); int letters = 0, bytes = 0;
        foreach(var rune in (typed ?? string.Empty).Trim().EnumerateRunes()) {
            // (nothing that can't be seen: one of those turns the rest of a line round. But what joins the parts of one picture)
            if(Rune.IsControl(rune) || Rune.GetUnicodeCategory(rune) is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse or UnicodeCategory.Format && rune.Value != 0x200d) continue;
            if(++letters > Letters || (bytes += Told(rune)) > Bytes) break;
            text.Append(rune);
        }
        return text.ToString().TrimEnd();
    }

    // (as it's sent: a picture is written out in twelve letters there)
    private static int Told(Rune rune) => rune.IsBmp ? rune.Utf8SequenceLength : 12;

    /// <summary>As it's sent: its colour, then its name.</summary>
    internal string Say() => (Colour & 0xffffff).ToString("x6", CultureInfo.InvariantCulture) + Name;
    /// <summary>Null: that's none.</summary>
    internal static WheelSlice? Hear(string? said) =>
        said is { Length: >= 6 and < 200 } && int.TryParse(said.AsSpan(0, 6), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var colour) ? new(Fit(said[6..]), colour) : null;

    /// <summary>How many bytes a box has to have for that name to be typed on in, and for no more of it than there may be.</summary>
    internal static int Room(string name) {
        int letters = 0, bytes = 0, told = 0, widest = 1;
        foreach(var rune in name.EnumerateRunes()) { letters++; bytes += rune.Utf8SequenceLength; told += Told(rune); widest = Math.Max(widest, rune.Utf8SequenceLength); }
        return bytes + Math.Min(Math.Max(0, Letters - letters) * widest, Math.Max(0, Bytes - told) / (widest == 4 ? 3 : 1));
    }
}
