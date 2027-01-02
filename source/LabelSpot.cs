using System;
using System.Numerics;

namespace GrabbySlappy;

// For smoother edges (DLSS) the game's camera is a bit off another way each frame. The game puts its picture right again, but not what's drawn over it:
// a panel shivered, and the letters on it, which go on whole pixels, jumped by one, each for itself.
/// <summary>Where a place in the world is on the screen, for what's written there: it stays still while the camera does.</summary>
internal static class LabelSpot {
    private const float Most = 3;                // (pixels: what the shake can come to, in a picture that's made a third as big)
    private static Matrix4x4 before;

    /// <summary>As GameGui.WorldToScreen, on whole pixels: what's drawn from there moves as one, its letters too.</summary>
    internal static bool Of(Vector3 world, out Vector2 at) {
        if(!GameGui.WorldToScreen(world, out at)) return false;
        if(ScreenProjection.TryGet(out var view)) {
            view = view.Still(before);
            before = view.Matrix;
            // (further off it isn't the shake, but a camera that looks past its own middle: the game's word goes)
            if(view.TryProject(world, out var still, out _) && Vector2.DistanceSquared(still, at) < Most * Most) at = still;
        }
        at = new(MathF.Floor(at.X + .5f), MathF.Floor(at.Y + .5f));
        return true;
    }
}
