using System;
using System.Numerics;

namespace GrabbySlappy;

/// <summary>A picture made an eighth as big for the graphics card, which reads it like that (BC1): for each four points by four, two colours and which of them, or of two between, each point has.</summary>
// (A wheel's picture is flat colours and letters: nearly every one of those squares has two colours in it and what's between them, so there's hardly anything lost)
internal static class Bc1 {
    /// <summary>How many bytes one so many points wide and high has.</summary>
    internal static int Bytes(int side) { var blocks = Math.Max(1, (side + 3) / 4); return blocks * blocks * 8; }

    /// <param name="from">Blue, green, red, how solid; line by line.</param>
    internal static void Pack(ReadOnlySpan<byte> from, int side, Span<byte> to) {
        Span<Vector3> points = stackalloc Vector3[16], colours = stackalloc Vector3[4]; var blocks = Math.Max(1, (side + 3) / 4);
        for(var by = 0; by < blocks; by++) for(var bx = 0; bx < blocks; bx++) {
            var middle = Vector3.Zero;
            for(var i = 0; i < 16; i++) { var at = (Math.Min(by * 4 + i / 4, side - 1) * side + Math.Min(bx * 4 + i % 4, side - 1)) * 4; points[i] = new(from[at + 2], from[at + 1], from[at]); middle += points[i] / 16; }
            // (the two that are furthest apart)
            var one = Furthest(points, middle); var two = Furthest(points, one); int a = Short(one), b = Short(two); if(a < b) (a, b) = (b, a);
            var out_ = to.Slice((by * blocks + bx) * 8, 8); var which = 0u;
            if(a != b) {
                (colours[0], colours[1]) = (Long(a), Long(b)); (colours[2], colours[3]) = ((2 * colours[0] + colours[1]) / 3, (colours[0] + 2 * colours[1]) / 3);
                for(var i = 0; i < 16; i++) { var best = 0; for(var c = 1; c < 4; c++) if(Vector3.DistanceSquared(points[i], colours[c]) < Vector3.DistanceSquared(points[i], colours[best])) best = c; which |= (uint)best << 2 * i; }
            }
            BitConverter.TryWriteBytes(out_, (ushort)a); BitConverter.TryWriteBytes(out_[2..], (ushort)b); BitConverter.TryWriteBytes(out_[4..], which);
        }
    }
    private static Vector3 Furthest(ReadOnlySpan<Vector3> all, Vector3 from) { var best = all[0]; foreach(var one in all) if(Vector3.DistanceSquared(one, from) > Vector3.DistanceSquared(best, from)) best = one; return best; }
    // (red and blue in five bits, green in six)
    private static int Short(Vector3 c) => (int)(c.X * 31 / 255 + .5f) << 11 | (int)(c.Y * 63 / 255 + .5f) << 5 | (int)(c.Z * 31 / 255 + .5f);
    private static Vector3 Long(int c) { int r = c >> 11, g = c >> 5 & 63, b = c & 31; return new(r << 3 | r >> 2, g << 2 | g >> 4, b << 3 | b >> 2); }
}
