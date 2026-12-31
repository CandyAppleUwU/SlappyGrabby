using System;
using System.Text.Json;

namespace GrabbySlappy;

/// <summary>What a pair says of being choked: whose squeezing hand they take, whose they've just refused, how much breath they've left.</summary>
internal sealed class ChokeSaid {
    private float breath = 1;

    internal HandYesSaid Hands { get; } = new("chk", "chn");
    /// <summary>How much breath they've left as it's seen here, 1 all of it: gone over to what they say.</summary>
    internal float Breath { get; private set; } = 1;

    internal void Step(float dt) => Breath += (breath - Breath) * (1 - MathF.Exp(-dt * 5));

    internal void Hear(JsonElement d) {
        Hands.Hear(d);
        breath = Math.Clamp(Num(d, "brt", 1), 0, 1);
    }
}
