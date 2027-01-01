using System;

namespace GrabbySlappy;

/// <summary>How far gone with laughing you are while you're tickled.</summary>
internal sealed class Giggles {
    private const float Whole = 20, Back = 5;              // (seconds: from none to helpless, tickled as hard as it goes; and out of breath to calm again)

    /// <summary>0: not at all. 1: helpless.</summary>
    internal float Level { get; private set; }

    /// <param name="hard">0 to 1, the hardest hand that tickles you.</param>
    internal void Step(float dt, float hard) {
        if(!float.IsFinite(dt + hard)) return;
        hard = Math.Clamp(hard, 0, 1);
        // (the first giggle's there at once. A light hand never gets you further than that and a bit)
        var most = hard > 0 ? .25f + .75f * hard : 0;
        if(Level > most) Level = MathF.Max(most, Level - dt / Back);
        else Level = MathF.Min(most, Level + dt * (Level < .25f * hard ? 1 : hard / Whole));
    }

    internal void Clear() => Level = 0;
}
