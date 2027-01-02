using System;
using System.Runtime.InteropServices;

namespace GrabbySlappy;

/// <summary>A word as a picture: how much ink there is on each point of it. Drawn by Windows, which has letters for every script there is. No game in here.</summary>
/// <param name="Ink">Line by line, 0 to 255.</param>
/// <param name="Top">Where its letters begin, end and have their middle, from the top of the line, as shares of how high that is.</param>
internal sealed record WheelText(int Wide, int High, byte[] Ink, float Top, float End, float Middle) {
    private const string Font = "Segoe UI";
    private const int Bold = 700, Smooth = 4, Clear = 1, MostWide = 4096;

    /// <summary>That word, so many points high. Null: there's nothing to be seen of it.</summary>
    internal static unsafe WheelText? Of(string word, int high) {
        if(word.Length == 0) return null;
        nint dc = 0, font = 0, picture = 0, hadFont = 0, hadPicture = 0;
        try {
            dc = CreateCompatibleDC(0);
            font = CreateFontW(-high, 0, 0, 0, Bold, 0, 0, 0, 1, 0, 0, Smooth, 0, Font);
            if(dc == 0 || font == 0) return null;
            hadFont = SelectObject(dc, font);
            var size = stackalloc int[2];
            if(!GetTextExtentPoint32W(dc, word, word.Length, size) || size[0] <= 0 || size[1] <= 0) return null;
            // (a slanting letter may stand out past its own end)
            int edge = high / 4 + 1, wide = Math.Min(size[0] + 2 * edge, MostWide), tall = size[1];
            // (a BITMAPINFOHEADER: how long it is itself, how wide, how high - from the top down -, one layer of 32 bits, and nothing else said)
            var head = stackalloc int[10]; new Span<int>(head, 10).Clear(); (head[0], head[1], head[2], head[3]) = (40, wide, -tall, 1 | 32 << 16);
            picture = CreateDIBSection(dc, head, 0, out var points, 0, 0);
            if(picture == 0 || points == 0) return null;
            hadPicture = SelectObject(dc, picture);
            SetBkMode(dc, Clear); SetTextColor(dc, 0xffffff);
            if(!TextOutW(dc, edge, 0, word, word.Length)) return null;
            GdiFlush();
            return Cut(points, wide, tall);
        } finally {
            if(hadPicture != 0) SelectObject(dc, hadPicture);
            if(hadFont != 0) SelectObject(dc, hadFont);
            if(picture != 0) DeleteObject(picture);
            if(font != 0) DeleteObject(font);
            if(dc != 0) DeleteDC(dc);
        }
    }

    // (only as wide as what's written; as high as its line is, so that all of them stand on one height)
    private static unsafe WheelText? Cut(nint points, int wide, int tall) {
        var from = new ReadOnlySpan<byte>((void*)points, wide * tall * 4);
        int left = wide, right = -1;
        for(var y = 0; y < tall; y++) for(var x = 0; x < wide; x++) if(from[(y * wide + x) * 4 + 1] > 8) { left = Math.Min(left, x); right = Math.Max(right, x); }
        if(right < left) return null;
        var own = right - left + 1; var ink = new byte[own * tall];
        for(var y = 0; y < tall; y++) for(var x = 0; x < own; x++) ink[y * own + x] = from[(y * wide + left + x) * 4 + 1];
        // (a line has room over its letters for what stands on some of them: its own middle is well over theirs. A line of points counts as one, a thin one less: a
        // lone tail or accent doesn't pull the whole word its way)
        var lines = new int[tall]; var most = 0;
        for(var y = 0; y < tall; y++) { foreach(var one in ink.AsSpan(y * own, own)) lines[y] += one; most = Math.Max(most, lines[y]); }
        int top = Array.FindIndex(lines, l => l > 0), end = Array.FindLastIndex(lines, l => l > 0) + 1; float all = 0, sum = 0;
        for(var y = top; y < end; y++) { var counts = MathF.Min(lines[y] / (most * .35f), 1); all += counts; sum += counts * (y + .5f); }
        return new(own, tall, ink, (float)top / tall, (float)end / tall, sum / all / tall);
    }

    /// <summary>How much ink there is at that spot of it, between its points. 0 outside.</summary>
    internal float At(float x, float y) {
        x -= .5f; y -= .5f; int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y); float fx = x - x0, fy = y - y0;
        if(x0 < -1 || y0 < -1 || x0 >= Wide || y0 >= High) return 0;
        float I(int px, int py) => (uint)px < (uint)Wide && (uint)py < (uint)High ? Ink[py * Wide + px] : 0;
        return ((I(x0, y0) * (1 - fx) + I(x0 + 1, y0) * fx) * (1 - fy) + (I(x0, y0 + 1) * (1 - fx) + I(x0 + 1, y0 + 1) * fx) * fy) / 255;
    }

    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint what);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint what);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("gdi32.dll")] private static extern int SetBkMode(nint dc, int mode);
    [DllImport("gdi32.dll")] private static extern uint SetTextColor(nint dc, uint colour);
    [DllImport("gdi32.dll")] private static extern unsafe nint CreateDIBSection(nint dc, int* head, uint use, out nint points, nint section, uint offset);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateFontW(int high, int wide, int slant, int turn, int weight, uint italic, uint under, uint struck, uint letters, uint precision, uint clip, uint quality, uint pitch, string face);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern unsafe bool GetTextExtentPoint32W(nint dc, string word, int length, int* size);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern bool TextOutW(nint dc, int x, int y, string word, int length);
}
