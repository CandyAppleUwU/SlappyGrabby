using System;
using System.Collections.Generic;
using System.Numerics;

namespace SlappyProps;

/// <summary>Colours for the slices of a wheel to spin: a new one is unlike any that's on it already, as far as there are that many, and well apart from the two it comes between.</summary>
internal static class WheelColours {
    // (some that look like something on a wheel, and next to each other. After those: any)
    private static readonly int[] Ready = [0xf44336, 0x2196f3, 0xffeb3b, 0x4caf50, 0x673ab7, 0xff9800, 0x5b0b26, 0xfff9c4, 0x00a99d, 0xe91e8c, 0x6d1b00, 0x8bd3f7, 0xa1887f, 0x9ccc3c, 0x24346b, 0xf8a5c2, 0x1d7a4f, 0xb71c3a, 0xc9a3f0, 0x37474f];

    private const float Unlike = .16f, Apart = .55f;       // (how far one is from another, black to white being 1.7: not the same; told apart from across a room)

    /// <param name="had">Those on it, in their order: the new one goes in after the last, so before the first.</param>
    /// <param name="random">A number below that one.</param>
    internal static int Next(IReadOnlyList<int> had, Func<int, int> random) {
        var beside = had.Count == 0 ? [] : new[] { had[^1], had[0] };
        var free = new List<int>(); foreach(var one in Ready) if(!Near(one, had, Unlike) && !Near(one, beside, Apart)) free.Add(one);
        if(free.Count > 0) return free[random(free.Count)];
        // (a hundred looks for one, asking less of it each time)
        var any = Any(random); for(var i = 1; i < 100 && (Near(any, had, Unlike * (1 - i / 100f)) || Near(any, beside, Apart * (1 - i / 100f))); i++) any = Any(random);
        return any;
    }

    private static int Any(Func<int, int> random) {
        float hue = random(360) / 60f, strong = .45f + random(50) / 100f, bright = .50f + random(48) / 100f; var c = Vector3.Zero;
        for(var i = 0; i < 3; i++) { var at = (5 - 2 * i + hue) % 6; c[i] = bright * (1 - strong * Math.Clamp(MathF.Min(at, 4 - at), 0, 1)); }
        return Of(c);
    }
    private static bool Near(int one, IReadOnlyList<int> had, float far) { var c = To(one); foreach(var other in had) if(Vector3.Distance(c, To(other)) < far) return true; return false; }
    internal static Vector3 To(int colour) => new((colour >> 16 & 255) / 255f, (colour >> 8 & 255) / 255f, (colour & 255) / 255f);
    internal static int Of(Vector3 c) { c = Vector3.Clamp(c, Vector3.Zero, Vector3.One) * 255; return (int)MathF.Round(c.X) << 16 | (int)MathF.Round(c.Y) << 8 | (int)MathF.Round(c.Z); }
}
