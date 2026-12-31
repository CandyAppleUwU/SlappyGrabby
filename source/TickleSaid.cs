using System;
using System.Text.Json;

namespace GrabbySlappy;

/// <summary>What a pair says of being tickled: whose tickling hand they take, whose they've just refused, how far gone they are.</summary>
internal sealed class TickleSaid {
    private float laughs;

    internal HandYesSaid Hands { get; } = new("tka", "tkn");
    /// <summary>How far gone with laughing they are as it's seen here, 0 to 1: gone over to what they say.</summary>
    internal float Laughs { get; private set; }

    internal void Step(float dt) => Laughs = MathF.Abs(laughs - Laughs) < .004f ? laughs : Laughs + (laughs - Laughs) * (1 - MathF.Exp(-dt * 5));

    internal void Hear(JsonElement d) {
        Hands.Hear(d);
        laughs = Math.Clamp(Num(d, "tkl", 0), 0, 1);
    }
}
