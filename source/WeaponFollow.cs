using System;
using System.Collections.Generic;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.Havok.Animation.Rig;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;
using GameCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

namespace GrabbySlappy;

// A weapon goes with the limb it's on: the game puts it on its bone (in the hand, on the back, at the hip) before we
// move that bone - a dangling arm would leave the sword hanging in the air. So after the dangle, each weapon's moved by
// the same turn and shift as the bone it sits nearest to (of the ones that moved).
public sealed partial class Plugin {
    private readonly Dictionary<nint, (Vector3 At, Quaternion Turn, Vector3 BaseAt, Quaternion BaseTurn)> weaponWritten = new();

    private unsafe void WeaponsFollow(nint actor, hkaPose* pose, Dictionary<int, hkQsTransformf> before, Vector3 rootAt, Quaternion rootTurn, Vector3 rootScale) {
        if(before.Count == 0) return;
        var character = (GameCharacter*)actor;
        foreach(var slot in character->DrawData.WeaponData) {
            if(slot.Weapon == null) continue;
            var model = &slot.Weapon->CharacterBase;
            var skeleton = model->Skeleton;
            if(skeleton == null) continue;
            var key = (nint)model;
            Vector3 at = skeleton->Transform.Position;
            Quaternion turn = skeleton->Transform.Rotation;
            // (still as we left it last frame - not put back by the game: from where it was)
            if(weaponWritten.TryGetValue(key, out var w) && Vector3.DistanceSquared(at, w.At) < 1e-10f && MathF.Abs(Quaternion.Dot(turn, w.Turn)) > 0.999999f) { at = w.BaseAt; turn = w.BaseTurn; }
            // (the moved bone it sits nearest to, where that bone was)
            var best = -1;
            var bestFar = 0.2f;
            foreach(var (index, was) in before) {
                var wasWorld = rootAt + Vector3.Transform(new Vector3(was.Translation.X, was.Translation.Y, was.Translation.Z) * rootScale, rootTurn);
                var far = Vector3.Distance(wasWorld, at);
                if(far < bestFar) { bestFar = far; best = index; }
            }
            if(best < 0) continue;
            var then = before[best];
            var now = BoneAt(pose, best, hkaPose.PropagateOrNot.DontPropagate);
            if(now == null) continue;
            var thenAt = rootAt + Vector3.Transform(new Vector3(then.Translation.X, then.Translation.Y, then.Translation.Z) * rootScale, rootTurn);
            var nowAt = rootAt + Vector3.Transform(new Vector3(now->Translation.X, now->Translation.Y, now->Translation.Z) * rootScale, rootTurn);
            var thenTurn = Quaternion.Normalize(rootTurn * new Quaternion(then.Rotation.X, then.Rotation.Y, then.Rotation.Z, then.Rotation.W));
            var nowTurn = Quaternion.Normalize(rootTurn * new Quaternion(now->Rotation.X, now->Rotation.Y, now->Rotation.Z, now->Rotation.W));
            var delta = Quaternion.Normalize(nowTurn * Quaternion.Inverse(thenTurn));
            if(!float.IsFinite(delta.W) || !float.IsFinite(nowAt.X)) continue;
            var newAt = nowAt + Vector3.Transform(at - thenAt, delta);
            var newTurn = Quaternion.Normalize(delta * turn);
            skeleton->Transform.Position = newAt;
            skeleton->Transform.Rotation = newTurn;
            model->DrawObject.Object.Position = newAt;
            model->DrawObject.Object.Rotation = newTurn;
            weaponWritten[key] = (newAt, newTurn, at, turn);
        }
        if(weaponWritten.Count > 256) weaponWritten.Clear();
    }
}
