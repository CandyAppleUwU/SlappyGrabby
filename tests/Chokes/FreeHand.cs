using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;

namespace GrabbySlappy.Tests;

internal static partial class Program {
    /// <summary>One hand round somebody's throat, and what the other one does meanwhile (source/Hands.cs BesideThroat): it lies on their hip or slaps it, and nothing else
    /// of either of them is moved by that.</summary>
    private static unsafe class FreeHand {
        private static readonly string[] Body = ["j_kosi", "j_sebo_a", "j_sebo_b", "j_sebo_c", "j_kubi", "j_kao", "j_asi_b_l", "j_asi_b_r"];

        private static readonly Vector3 Here = new(10, 2, 5);
        private static readonly nint noCamera = (nint)NativeMemory.AllocZeroed(0x100);

        private sealed record Seen(Vector3[][] Theirs, Vector3[][] Mine, float[] Off, Vector3[] Hand);

        /// <param name="left">The hand at the throat.</param>
        /// <param name="free">The other one: null it does nothing, else a hold as it's made (on their hip).</param>
        /// <param name="anew">When the game poses them afresh.</param>
        /// <param name="after">Called before each frame.</param>
        private static Seen Play(bool left, (string, object?)[]? free, Func<int, bool> anew, bool nudged = false, bool pair = false, int frames = 300, int takes = 0, Action<int>? after = null) {
            Start(0);
            Hears("");
            Headless.Dll.GetType("GrabbySlappy.Presence")!.GetMethod("Begin", Headless.Any)!.Invoke(null, ["test"]);
            Headless.Asked(typeof(CameraManager), "Instance", noCamera);
            h.Setting("Enabled", true);
            foreach(var on in new[] { "KissCrouch", "GrabCrouchOn", "GrabTwist", "SnapToSkin" }) h.Setting(on, true);
            h["ShowNsfwOptions"] = true;
            h.Errors.Clear();
            // (who holds: you, or a pair who holds you)
            var (holder, held) = pair ? (Pal, Me) : (Me, Pal);
            var rig = Path.Combine(Headless.Meta("Here"), "..", "ArmReach", "rig.txt");
            Figure mine = new(holder, Here, yaw: 0, rig: rig), its = new(held, Here + new Vector3(0, 0, .6f), yaw: 180, rig: rig);
            mine.Stand(); its.Stand();
            h.Errors.Clear();
            if(pair) {
                Hears($",\"thr\":{{\"to\":\"{Headless.MyIdent()}\",\"b\":{(left ? 0 : 1)},\"sq\":0.3}}");
                Rule("Once");
            } else {   // (no pair: an actor of your own)
                Headless.Set(Remote, "Owner", (nint)0);
                Headless.Set(Chokes, "localOne", (Func<nint, bool>)(who => who == Pal.Address));
            }

            var side = left ? 1 : 0;
            object? hold = null;
            var (joint, local) = (Array.IndexOf(Names(its), "j_kosi"), Vector3.Zero);
            if(free != null) {
                // (a patch of skin on the hip, on the side that hand comes to)
                var (at, faces) = (new Vector3(side == 0 ? -.13f : .13f, .97f, .07f), Vector3.Normalize(new Vector3(side == 0 ? -.6f : .6f, 0, .8f)));
                var cloud = Headless.New("SkinCloud", ("Done", true));
                ((IDictionary)h.Get("skins.there")!)[held.Address] = cloud;
                object Of(string what) => Headless.Field(cloud.GetType(), what)!.GetValue(cloud)!;
                ((List<string>)Of("BoneNames")).Add("j_kosi");
                var t = its.Pose->ModelPose.Data[joint];
                var (bone, turn) = (new Vector3(t.Translation.X, t.Translation.Y, t.Translation.Z), new Quaternion(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W));
                ((IDictionary)Of("Rest"))["j_kosi"] = (bone, turn, Vector3.One);
                var u = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, faces));
                var v = Vector3.Cross(faces, u);
                for(var i = 0; i < 81; i++)
                    ((IList)Of("Vertices")).Add(Headless.New("SkinVertex", ("Rest", at + u * (((i + 40) % 81 % 9 - 4) * .012f) + v * (((i + 40) % 81 / 9 - 4) * .012f)), ("RestNormal", faces), ("Bones", new[] { 0 }), ("Weights", new[] { 1f }),
                        ("Kind", "Skin"), ("PartBone", "j_kosi"), ("Index", i), ("OwnSkin", true)));
                local = Vector3.Transform(at - bone, Quaternion.Inverse(turn));
                var skin = Zone("Skin");
                hold = Headless.New("HandHold", [("Side", side), ("Actor", held.Address), ("Zone", skin), ("HasTarget", true), ("Size", 1f), ("ClickedCloud", cloud), ("ClickedVertex", 0), ("NewArm", false),
                    ("SurfaceWorld", its.World(at)), ("OutwardWorld", Vector3.Normalize(its.World(faces) - its.World(Vector3.Zero))), ("UpWorld", Vector3.UnitY), .. free]);
                if(pair) {
                    var slots = Headless.Field(Remote.GetType(), "Hands")!.GetValue(Remote)!;
                    slots.GetType().GetMethod("Take", Headless.Any)!.Invoke(slots, [side, hold]);
                } else ((Array)h.Get(Headless.OwnHands)!).SetValue(hold, side);
            }

            h.Call("armsAhead.PreparePlacedArms|PreparePlacedArms");
            var poser = h.Call("chokes.get_Poser")!;
            var (pose, drawn) = (poser.GetType().GetMethod("Pose", Headless.Any, [])!.CreateDelegate<Action>(poser), poser.GetType().GetMethod("Drawn", Headless.Any)!.CreateDelegate<Action>(poser));
            string[] arm = left ? ["j_ude_a_l", "j_ude_b_l", "j_te_l"] : ["j_ude_a_r", "j_ude_b_r", "j_te_r"];
            var (theirs, ours, off, hand) = (new List<Vector3[]>(), new List<Vector3[]>(), new List<float>(), new List<Vector3>());
            for(var i = 0; i < frames; i++) {
                Headless.Dll.GetType("GrabbySlappy.Presence")!.GetMethod("Begin", Headless.Any)!.Invoke(null, ["test"]);
                h.Call("BoneUpdate");
                h["lastDt"] = h["lastDtReal"] = 1 / 60f;
                if(anew(i)) { mine.Stand(); its.Stand(); }
                if(i == takes && !pair) h.Call("chokes.Take", Pal.Address, false, left);
                after?.Invoke(i);
                h.Call("chokes.Update");
                h["inBoneUpdate"] = true;
                pose();
                h.Call("stances.BeginStances");
                h.Call("liveHands.ForgetWaiting");
                h.Call("handFrame.ClearPosed");
                h.Call("liveHands.ApplyHands");
                h.Call("kissing.PoseKisses", h.Get("soundPlayer"));
                h.Call("stances.MouthsDone");
                var readied = new List<nint>();
                h.Call("liveHands.mouthHands.ReadyLeft", readied);
                foreach(var who in readied) h.Call("kissBones.MarkDone", who);
                h.Call("stances.HandsBowsLeft");
                h.Call("stances.KissStancesHold");
                h.Call("liveHands.mouthHands.Apply");
                h.Call("kissBones.KissRecord");
                h["inBoneUpdate"] = false;
                theirs.Add([.. Body.Concat(["j_te_l", "j_te_r"]).Select(its.At)]);
                ours.Add([.. Body.Concat(arm).Select(mine.At)]);
                var palm = Vector3.Lerp(mine.At(side == 0 ? "j_te_l" : "j_te_r"), mine.At(side == 0 ? "j_naka_a_l" : "j_naka_a_r"), .6f);
                hand.Add(mine.At(side == 0 ? "j_te_l" : "j_te_r"));
                var now = its.Pose->ModelPose.Data[joint];
                off.Add(Vector3.Distance(palm, its.World(new Vector3(now.Translation.X, now.Translation.Y, now.Translation.Z) + Vector3.Transform(local, new Quaternion(now.Rotation.X, now.Rotation.Y, now.Rotation.Z, now.Rotation.W)))));
                if(nudged) foreach(var who in new[] { mine, its }) for(var b = 0; b < who.Pose->ModelPose.Length; b++) who.Pose->ModelPose.Data[b].Translation.Y -= .004f + .003f * MathF.Sin(i * 1.7f + b);
                drawn();
            }
            if(!h.Errors.IsEmpty) Check("no errors", false, h.Errors.First().ToString()!);
            return new([.. theirs], [.. ours], [.. off], [.. hand]);
        }

        private static string[] Names(Figure of) { var names = new string[of.Pose->Skeleton->Bones.Length]; for(var i = 0; i < names.Length; i++) names[i] = of.Pose->Skeleton->Bones[i].Name.String ?? ""; return names; }

        private static float Apart(Vector3[][] a, Vector3[][] b) => a.Zip(b, (x, y) => x.Zip(y, Vector3.Distance).Max()).Max();
        private static float Jump(Vector3[] of, int from) { var most = 0f; for(var i = from; i < of.Length; i++) most = MathF.Max(most, Vector3.Distance(of[i], of[i - 1])); return most; }
        private static float Jumps(Vector3[][] of, int from) { var most = 0f; for(var b = 0; b < of[0].Length; b++) most = MathF.Max(most, Jump([.. of.Select(f => f[b])], from)); return most; }

        internal static void Run() {
            foreach(var pair in new[] { false, true }) foreach(var left in new[] { true, false }) {
                var who = $"{(pair ? "a pair's" : "your")} {(left ? "left" : "right")} hand at a throat, the other";
                var alone = Play(left, null, _ => true, pair: pair);
                var rests = Play(left, [], _ => true, pair: pair);
                Check($"{who} on their hip: it lies there", rests.Off[^1] < .03f && rests.Off[^60] < .03f, $"{rests.Off[^1] * 1000:0} mm");
                Check("...the one at the throat stays, and so do both of them", Apart(alone.Mine, rests.Mine) < .001f && Apart(alone.Theirs, rests.Theirs) < .001f, $"{Apart(alone.Mine, rests.Mine) * 1000:0.0} and {Apart(alone.Theirs, rests.Theirs) * 1000:0.0} mm");
                Check("...without a jump", Jump(rests.Hand, 120) < .004f && Jump(rests.Hand, 1) < .1f, $"{Jump(rests.Hand, 1) * 1000:0.0}, later {Jump(rests.Hand, 120) * 1000:0.0} mm");
                var again = Play(left, [], i => i % 3 == 0, nudged: true, pair: pair);
                Check("...the same when the game poses them in some frames only, and others change them after us", Apart(rests.Mine, again.Mine) < .001f && rests.Hand.Zip(again.Hand, Vector3.Distance).Max() < .002f,
                    $"{Apart(rests.Mine, again.Mine) * 1000:0.0}, the hand {rests.Hand.Zip(again.Hand, Vector3.Distance).Max() * 1000:0.0} mm");
                if(pair) continue;
                var slaps = Play(left, [("Slap", true)], _ => true);
                var usual = Play(left, [("Slap", true)], _ => true, takes: int.MaxValue).Off.Min();
                Check($"{who} slaps their hip: it gets as near as any slap", slaps.Off.Min() < .1f && slaps.Off.Min() < usual + .01f, $"{slaps.Off.Min() * 1000:0} mm, usually {usual * 1000:0}");
                Check("...and is back where it was, the other one still at the throat", Vector3.Distance(slaps.Hand[^1], alone.Hand[^1]) < .005f && Apart(alone.Mine, slaps.Mine) < .001f,
                    $"{Vector3.Distance(slaps.Hand[^1], alone.Hand[^1]) * 1000:0.0} and {Apart(alone.Mine, slaps.Mine) * 1000:0.0} mm");
            }
            bool Busy(int side) => (bool)h.Call("holds.HandBusy", side)!;
            bool Lets(int side) => ((Array)h.Get(Headless.OwnHands)!).GetValue(side) is not { } had || Headless.HandValue(had, "Releasing") is true;
            // (on their hip first, then the other hand to the throat; let go of again)
            var before = Play(true, [], _ => true, takes: 90, frames: 330, after: i => { if(i == 210) h.Call("chokes.LetGo"); });
            Check("a hand that's there already stays as the other takes the throat, and when that lets go", !Lets(1) && before.Off[^1] < .03f && before.Off[200] < .03f, $"{before.Off[200] * 1000:0} and {before.Off[^1] * 1000:0} mm");
            Check("...nobody jumping", Jump(before.Hand, 2) < .1f && Jumps(before.Mine, 2) < .07f && Jumps(before.Theirs, 2) < .09f, $"{Jump(before.Hand, 2) * 1000:0}, you {Jumps(before.Mine, 2) * 1000:0}, they {Jumps(before.Theirs, 2) * 1000:0} mm");
            Play(true, [], _ => true, frames: 60);
            Check("the one at the throat takes nothing else, the other may", Busy(0) && h.Call("phone.get_TakenHand") is 0 && !Lets(1));
            h.Call("chokes.Change", true, true);
            Check("...both at the throat: the other lets go too", Busy(1) && Lets(1));
            h.Call("chokes.LetGo");
            Check("...let go of: both are free", !Busy(0) && !Busy(1) && h.Call("phone.get_TakenHand") is null);
        }
    }
}
