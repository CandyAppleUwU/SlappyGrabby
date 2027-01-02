using System.Numerics;

namespace GrabbySlappy;

/// <summary>A spot on the screen held still for something that's written there: with the smoother edges the game can have, its picture is a bit off another way each frame, and what goes along with that shivers.</summary>
internal sealed class SteadySpot {
    private Vector2 at; private int frame = -9;

    /// <summary>Where it's to be drawn: where it was, unless it's further off than that. Then it's pulled along.</summary>
    /// <param name="now">Where it is by the camera.</param>
    /// <param name="slack">Pixels.</param>
    internal Vector2 Of(Vector2 now, float slack, int renderFrame) {
        var off = now - at; var far = off.Length();
        if(renderFrame - frame > 2 || !float.IsFinite(far)) at = now; else if(far > slack) at += off * ((far - slack) / far);
        frame = renderFrame;
        // (whole pixels: letters are put on those, a panel isn't, and one would move without the other)
        return new(System.MathF.Round(at.X), System.MathF.Round(at.Y));
    }
}
