using System.Numerics;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;

namespace GrabbySlappy;

// use the same camera and viewport as Dalamud, sampled once for a batch of points
internal readonly record struct ScreenProjection(Matrix4x4 Matrix, Vector2 Origin, Vector2 HalfSize) {
    public static unsafe bool TryGet(out ScreenProjection projection) {
        projection = default;
        var control = Control.Instance();
        var device = Device.Instance();
        if(control == null || device == null || device->Width == 0 || device->Height == 0) return false;
        projection = new ScreenProjection(control->ViewProjectionMatrix, ImGuiHelpers.MainViewport.Pos,
            new Vector2(device->Width, device->Height) * 0.5f);
        return true;
    }

    /// <summary>The same without the shake the game gives its camera for smoother edges: a part of a pixel, another way each frame.</summary>
    /// <param name="before">What this gave the last time: that again, to the last digit, while the camera stands. Else what's rounded after it could still jump.</param>
    public ScreenProjection Still(Matrix4x4 before) {
        var m = Matrix;
        // (the shake moves the finished picture: in the matrix that's a bit of "ahead" in "right" and in "up", which have none of it otherwise)
        Vector3 ahead = new(m.M14, m.M24, m.M34), right = new(m.M11, m.M21, m.M31), up = new(m.M12, m.M22, m.M32);
        if(!(ahead.LengthSquared() > 1e-6f)) return this;
        var x = Vector3.Dot(right, ahead) / ahead.LengthSquared();
        var y = Vector3.Dot(up, ahead) / ahead.LengthSquared();
        (m.M11, m.M21, m.M31, m.M41) = (m.M11 - x * m.M14, m.M21 - x * m.M24, m.M31 - x * m.M34, m.M41 - x * m.M44);
        (m.M12, m.M22, m.M32, m.M42) = (m.M12 - y * m.M14, m.M22 - y * m.M24, m.M32 - y * m.M34, m.M42 - y * m.M44);
        // (a float is only that exact, and where it is by the zone's middle less so the further off that is)
        const float exact = 1e-6f;
        Vector3 place = new(m.M41, m.M42, m.M44), was = new(before.M41, before.M42, before.M44);
        var stands = Vector3.Distance(new(m.M11, m.M21, m.M31), new(before.M11, before.M21, before.M31)) <= exact
                     && Vector3.Distance(new(m.M12, m.M22, m.M32), new(before.M12, before.M22, before.M32)) <= exact
                     && Vector3.Distance(ahead, new(before.M14, before.M24, before.M34)) <= exact
                     && Vector3.Distance(place, was) <= exact * (1 + place.Length());
        return this with { Matrix = stands ? before : m };
    }

    public bool TryProject(Vector3 world, out Vector2 screen) {
        if(!TryProject(world, out screen, out _)) return false;
        var offset = screen - Origin;
        return offset.X > 0f && offset.X < HalfSize.X * 2f && offset.Y > 0f && offset.Y < HalfSize.Y * 2f;
    }

    public bool TryProject(Vector3 world, out Vector2 screen, out float inverseDepth) {
        var clip = Vector4.Transform(new Vector4(world, 1f), Matrix);
        screen = default;
        inverseDepth = 0;
        if(!(clip.W > float.Epsilon)) return false;
        inverseDepth = 1f / clip.W;
        screen = Origin + HalfSize * (new Vector2(clip.X, -clip.Y) * inverseDepth + Vector2.One);
        return float.IsFinite(screen.X) && float.IsFinite(screen.Y);
    }
}
