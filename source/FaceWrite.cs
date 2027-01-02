using System;
using System.Numerics;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;

namespace GrabbySlappy;

// (Drawn: the bones as drawn after our write - Customize+ & co on top - taken once the frame's rendered)
/// <summary>Snapshot of last-written and post-Customize+ facial bones, head shift, and lip landmarks for one actor.</summary>
internal sealed class FaceWrite {
    public Rig? Rig;              // (the face it was written on, and where its tongue starts)
    public Vector3 TongueRoot;
    public hkQsTransformf[] Base = Array.Empty<hkQsTransformf>(), Result = Array.Empty<hkQsTransformf>(); public hkQsTransformf[]? Drawn, DrawnIn;   // (DrawnIn: the array Drawn's written into, again and again)
    // (where the head is drawn against where we posed it - Customize+ moving the head (a lower head, say): the drool,
    // and the picking of its spot, go by the head as drawn. Measured on the head bone, after each frame's drawn)
    public Matrix4x4 DrawnShift = Matrix4x4.Identity;
    public int ShiftBone = -2;
    // (how far they're talking, and each bone against the one it hangs on as it was before they began)
    public float Talk;
    public (Vector3 At, Quaternion Turn, Vector3 Size)[]? Quiet;
    public Vector3 LowerLip;
    public int LowerLipFrame = -2;
    public readonly Vector3?[] Corners = new Vector3?[2];
    public int CornerFrame = -2;
}
