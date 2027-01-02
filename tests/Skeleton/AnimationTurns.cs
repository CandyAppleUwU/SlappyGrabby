using System;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.Havok.Common.Base.Math.QsTransform;
using Joint = (int Partial, int Bone, System.Numerics.Quaternion Turn);

namespace GrabbySlappy.Tests;

internal static unsafe partial class Program {
    private static void AnimationTurns() {
        Case("animation IPC: synchronous local turns, rejected batches, two passes, frozen frames, attachments and withdrawal", () => {
            var rotate = (Func<int, ulong, Joint[], int, bool>)h.Ipc["GrabbySlappy.Anim.Rotate"].Answers!;
            var ipc = h.Its("ipc");
            var pose = ipc.GetType().GetProperty("Adjustments", Headless.Any)!.GetValue(ipc)!;
            void Run(string method) => pose.GetType().GetMethod(method, Headless.Any)!.Invoke(pose, null);
            var body = new Place(8).Make(Chain(1, 0, "root", "head", "child"));
            var hair = new Place(8).Make(Chain(2, 0, "head", "hair"));
            hkQsTransformf* locals = stackalloc hkQsTransformf[5];
            uint* flags = stackalloc uint[5];
            body.Pose->LocalPose.Data = locals;
            body.Pose->BoneFlags.Data = flags;
            body.Pose->BoneFlags.Length = 3;
            hair.Pose->LocalPose.Data = locals + 3;
            hair.Pose->BoneFlags.Data = flags + 3;
            hair.Pose->BoneFlags.Length = 2;
            var was = Bones(body);
            var hung = Bones(hair);
            var other = Headless.Someone("Testb Probe", 1, default);
            Headless.Around(Me, other);
            var oldDraw = ((GameObject*)Me.Address)->DrawObject;
            Dressed(Me.Address, body, hair, 1);
            var offset = new Joint[] { (0, 1, Round(30)) };
            var bend = Quaternion.CreateFromAxisAngle(Vector3.UnitX, .4f);
            var ok = true;
            var calls = 0;
            Headless.Answer("IGameObject.GameObjectId", _ => 41UL);
            Headless.Answer("IFramework.IsInFrameworkUpdateThread", _ => true);
            Headless.Answer("ICallGateProvider.SubscriptionCount", _ => 1);
            Headless.Answer("ICallGateProvider`1.SendMessage", _ => {
                calls++;
                ok &= AsWas(body, was) && AsWas(hair, hung);
                ok &= !rotate(0, 42, offset, 1) && !rotate(1, 41, offset, 1) && !rotate(0, 41, offset, 2);
                ok &= !rotate(0, 41, [(0, 1, Round(30)), (0, 2, default)], 2);
                ok &= !rotate(0, 41, [(1, 1, Round(30)), (0, 1, Round(30))], 2);
                ok &= !rotate(0, 41, [(0, 7, Round(30))], 1) && !rotate(0, 41, [(1, 0, Round(30))], 1);
                ok &= AsWas(body, was) && AsWas(hair, hung);
                hair.Pose->BoneFlags.Length = 0;
                ok &= !rotate(0, 41, offset, 1) && AsWas(body, was) && AsWas(hair, hung);
                hair.Pose->BoneFlags.Length = hung.Length;
                ok &= rotate(0, 41, offset, 1) && rotate(0, 41, [(0, 1, bend), (1, 1, Round(10))], 2);
                return null;
            });
            try {
                h["inBoneUpdate"] = true;
                for(var i = 0; i < 3; i++) {
                    Phase();
                    Call("BoneUpdate");
                    Run("Frame");
                    if(!ok || calls != i + 1 || rotate(0, 41, offset, 1)) return (false, $"callback {calls}, guarded {ok}");
                    if(!SameTurn(Bones(body)[2], At(default, Round(30) * bend)) || !SameTurn(Bones(hair)[1], At(default, Round(30) * bend * Round(10))))
                        return (false, $"frame {i}: body {Bones(body)[2].Rotation.W}, hair {Bones(hair)[1].Rotation.W}");
                    Run("Drawn");
                }
                body.Pose->ModelPose.Data[2] = was[2] = At(Vector3.UnitX, Round(90));
                // A skipped Bones pass still runs Drawn. It mustn't adopt this newer animation as its own.
                Run("Drawn");
                Headless.Answer("IClientState.IsGPosing", _ => true);
                Run("Frame");
                return (AsWas(body, was) && AsWas(hair, hung) && calls == 3, "withdrawn");
            } finally {
                foreach(var name in new[] { "ICallGateProvider.SubscriptionCount", "ICallGateProvider`1.SendMessage", "IGameObject.GameObjectId", "IFramework.IsInFrameworkUpdateThread", "IClientState.IsGPosing" })
                    StandIn.Answers.TryRemove(name, out _);
                h["inBoneUpdate"] = false;
                ((GameObject*)Me.Address)->DrawObject = oldDraw;
                body.Pose->LocalPose.Data = hair.Pose->LocalPose.Data = null;
                body.Pose->BoneFlags.Data = hair.Pose->BoneFlags.Data = null;
                Headless.Around(Me);
            }
        });
    }
}
