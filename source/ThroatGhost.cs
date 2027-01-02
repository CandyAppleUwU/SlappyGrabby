using System;
using System.Collections.Generic;
using System.Numerics;
using Ape.Holding;
using HoldRig = Ape.Holding.Rig;

namespace GrabbySlappy;

/// <summary>Your hands' ghost on a throat before you take it: the hand previews' own, as they'd lie there.</summary>
/// <remarks>Where they'd lie is APE's (HoldGhost), on copies of the two: nobody's touched for it.</remarks>
internal sealed unsafe class ThroatGhost(Settings config, Overlay overlay, GhostPicture pictures) {
    private static readonly Vector4 Tint = new(0xF4 / 255f, 0x68 / 255f, 0xA0 / 255f, .66f);   // (as the ring is, and the dial)

    private readonly GhostKept ghost = new("ghost of hands on a throat");
    private readonly List<GhostSkin> skins = new();
    private readonly Dictionary<string, Matrix4x4>[] bones = [new(), new()];   // (the left hand's, the right one's)
    private (HeldBody Holder, HeldBody Held, ushort Race, HoldGhost Pose)? known;
    private (nint Who, bool Two, bool Left)? asked;

    /// <summary>(The UI) Whose throat your hands are to be shown on, and which. Null: nobody's.</summary>
    internal void Ask((nint Who, bool Two, bool Left)? on) {
        asked = on;
        if(on == null || !config.ShowHandPreview || Objects.LocalPlayer is not { } me) return;
        RequestSkin(me.Address, ghostHand: true);
        var now = Environment.TickCount64;
        pictures.GhostHostReady(now, PictureFor.Preview);
    }

    /// <summary>(Render, every plugin done with the bones) The hands put there.</summary>
    internal void Drawn() {
        if(asked is not var (who, two, left) || !config.ShowHandPreview || !pictures.PictureOn || !overlay.Up || !ObjectAlive(who) || Objects.LocalPlayer is not { } me ||
           Skin(me.Address) is not { } cloud || Posed(me.Address, who, two, left) is not var (rig, onto) || !Gather(rig, onto, cloud, two, left)) {
            overlay.Hide(OverlayLayer.Throat);
            return;
        }
        var anchor = onto.Translation;
        if(ghost.Beside(skins) is not { } mesh || !GhostSkinBonesOf(mesh, skins, anchor, out var placed)) { overlay.Hide(OverlayLayer.Throat); return; }
        pictures.ShowGhost(OverlayLayer.Throat, new NativeGhostGeometry(-4, new GhostSkinPose(mesh, placed)), anchor, Tint, Environment.TickCount64, atOnce: true);
    }

    /// <summary>A copy of the holder as they'd hold, and from their own space to where the hands are shown.</summary>
    private (HoldRig Rig, Matrix4x4 Onto)? Posed(nint holder, nint held, bool two, bool left) {
        var one = HeldBody.Pose(holder, 0, out _);
        var other = HeldBody.Pose(held, 0, out _);
        if(one == null || other == null) return null;
        var (a, b, race) = (HeldBody.For(known?.Holder, one, -1), HeldBody.For(known?.Held, other, -1), DrawnRace(held, out _));
        if(known is not { } was || was.Holder != a || was.Held != b || was.Race != race) known = was = (a, b, race, new(a.Rig.Skeleton, b.Rig.Skeleton, race));
        if(!was.Pose.Whole || !a.Stand(holder) || !b.Stand(held) || !a.Read(one) || !b.Read(other)) return null;
        return (a.Rig, was.Pose.Hands(a.Rig, b.Rig, two, left, clock.Elapsed.TotalSeconds, Chokes.Behind(held)));
    }

    private bool Gather(HoldRig rig, in Matrix4x4 onto, SkinCloud cloud, bool two, bool left) {
        skins.Clear();
        for(var side = 0; side < 2; side++) {
            if(!two && left != (side == 0)) continue;
            var meshes = cloud.GhostHand[side];
            if(meshes.Length == 0) return false;
            bones[side].Clear();
            foreach(var mesh in meshes) foreach(var name in mesh.Bones)
                if(!bones[side].ContainsKey(name) && cloud.Rest.TryGetValue(name, out var rest) && rig.Skeleton[name] is >= 0 and var at) bones[side][name] = Placed(rig.Now[at], rest.Scale, onto);
            if(bones[side].Count == 0) return false;
            skins.Add(new GhostSkin(meshes, bones[side], Vector3.Zero, Quaternion.Identity, Vector3.One, Matrix4x4.Identity, true));
        }
        return skins.Count > 0;
    }

    /// <summary>From a bone's own space to the world.</summary>
    private static Matrix4x4 Placed(in Bone bone, Vector3 rest, in Matrix4x4 onto) =>
        Matrix4x4.CreateScale(bone.Size / Vector3.Max(rest, new Vector3(1e-4f))) * Matrix4x4.CreateFromQuaternion(bone.Turn) * Matrix4x4.CreateTranslation(bone.At) * onto;

    internal void Clear() {
        (asked, known) = (null, null);
        overlay.Hide(OverlayLayer.Throat);
    }
}
