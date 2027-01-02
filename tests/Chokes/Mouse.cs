using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;

namespace GrabbySlappy.Tests;

internal static partial class Program {
    /// <summary>Somebody taken by the throat with the mouse (source/ThroatReach.cs), from the key going down to the button coming up: with ImGui as it is, and a press told to it
    /// only while it has the mouse, as Dalamud does.</summary>
    private static class Mouse {
        private static object reach = null!, poser = null!, ghost = null!;
        private static Action draw = null!, pose = null!, drawn = null!;
        private static bool shift;
        private static int frame;
        private static readonly bool[] button = new bool[2];

        private static Vector2 Flat(Vector3 at) => new(960 + (at.Z - .4f) * 500, 900 - at.Y * 500);   // (seen from the side)
        /// <summary>The hands are to be shown there.</summary>
        private static bool Hands => Headless.Field(ghost.GetType(), "asked")!.GetValue(ghost) != null;

        /// <summary>How far a hand's knuckles are from the middle of the neck, as they'd be shown: the nearest, the furthest.</summary>
        private static (float Least, float Most) Fingers(Figure on, bool two, bool left, string side) {
            Headless.Set(ghost, "known", null);   // (from one hand to the other it glides: begun anew)
            var (rig, onto) = ((Ape.Holding.Rig, Matrix4x4))ghost.GetType().GetMethod("Posed", Headless.Any)!.Invoke(ghost, [Me.Address, Pal.Address, two, left])!;
            var (neck, head) = (on.At("j_kubi"), on.At("j_kao"));
            var far = new[] { "hito", "naka", "ko" }.Select(f => {   // (the knuckles: what rig.txt has of a hand)
                if(rig.Skeleton[$"j_{f}_a_{side}"] < 0) return float.NaN;
                var at = Vector3.Transform(rig[$"j_{f}_a_{side}"].At, onto);
                var up = Math.Clamp(Vector3.Dot(at - neck, head - neck) / (head - neck).LengthSquared(), 0, 1);
                return Vector3.Distance(at, neck + (head - neck) * up);
            }).ToArray();
            return (far.Min(), far.Max());
        }
        private static object? Part(string name) => h.Call("chokes.get_Yours") is { } y ? y.GetType().GetProperty(name)!.GetValue(y) : null;
        private static object? Word(string name) => Part("Told") is { } told ? told.GetType().GetProperty(name)!.GetValue(told) : null;

        private static void Frame(int count = 1) {
            for(; count > 0; count--) {
                var io = ImGui.GetIO();
                if(!io.WantCaptureMouse) for(var i = 0; i < 2; i++) io.MouseDown[i] = false;
                h["renderFrame"] = ++frame;
                h["lastDt"] = 1 / 60f;
                pose();
                drawn();
                ImGui.NewFrame();
                h.Call("chokes.Update");
                draw();
                ImGui.EndFrame();
            }
        }

        private static void Press(int which, bool down) {
            button[which] = down;
            if(ImGui.GetIO().WantCaptureMouse || !down) ImGui.GetIO().AddMouseButtonEvent(which, down);
        }

        private static unsafe void Gui() {
            ImGui.SetCurrentContext(ImGui.CreateContext());
            var io = ImGui.GetIO();
            (io.DisplaySize, io.DeltaTime) = (new(1920, 1080), 1 / 60f);
            io.Handle->IniFilename = null;
            byte* pixels = null;
            int width = 0, height = 0;
            io.Fonts.AddFontDefault();
            io.Fonts.GetTexDataAsRGBA32(0, &pixels, &width, &height);
        }

        internal static void Run() {
            Gui();
            Start(0);
            Hears("");
            h["ShowNsfwOptions"] = true;
            h.Call("passedOut.Update"); h.Call("passedOut.Clear");   // (out in the part before this)
            Headless.Set(Remote, "Owner", (nint)0);   // (no pair: an actor of your own)
            Func<nint, bool> local = who => who == Pal.Address;
            Headless.Set(Chokes, "localOne", local);
            var rig = Path.Combine(Headless.Meta("Here"), "..", "ArmReach", "rig.txt");
            Figure mine = new(Me, new(0, 0, 0), yaw: 0, rig: rig), its = new(Pal, new(0, 0, .8f), yaw: 180, rig: rig);
            Headless.Answer("ITargetManager.Target", _ => Pal);
            Headless.Answer("IKeyState.IsVirtualKeyValid", _ => true);
            Headless.Answer("IKeyState.Item", args => shift && Convert.ToInt32(args[0]) == (int)VirtualKey.SHIFT);
            Headless.Answer("IGameGui.WorldToScreen", args => { args[1] = Flat((Vector3)args[0]!); return true; });
            poser = h.Call("chokes.get_Poser")!;
            var kind = Headless.Kind("ThroatReach")!;
            ghost = Activator.CreateInstance(Headless.Kind("ThroatGhost")!, Headless.Any, null, [h.Get("mainConfig"), h.Get("overlay"), h.Get("Ghosts")], null)!;
            reach = kind.GetConstructors(Headless.Any)[0].Invoke([Chokes, h.Get("pairs"), poser, ghost, h.Get("mainConfig"), h.Get("keys"), h.Get("mouseOwner"), (Func<bool>)(() => false), (Func<bool>)(() => true), local]);
            T Step<T>(object of, string what) where T : Delegate => of.GetType().GetMethod(what, Headless.Any, [])!.CreateDelegate<T>(of);
            (draw, pose, drawn) = (Step<Action>(reach, "Draw"), Step<Action>(poser, "Pose"), Step<Action>(poser, "Drawn"));

            var throat = Flat((its.At("j_kubi") + its.At("j_kao")) / 2);
            ImGui.GetIO().AddMousePosEvent(throat.X, throat.Y);
            Frame(5);
            Check("the key's up: no hands are shown, the mouse is the game's", !Hands && !ImGui.GetIO().WantCaptureMouse);
            shift = true;
            Frame(5);
            var (shown, ours) = (0, 0);
            for(var i = 0; i < 60; i++) { Frame(); if(Hands) shown++; if(ImGui.GetIO().WantCaptureMouse) ours++; }
            Check("the key's down and the pointer's on a throat: the hands are there in every frame, and the mouse is ours", shown == 60 && ours == 60, $"{shown} and {ours} of 60, at {throat}");

            var (stood, was) = (mine.At("j_te_l"), its.At("j_kubi"));
            foreach(var (two, left, side) in new[] { (false, true, "l"), (false, false, "r"), (true, true, "l"), (true, true, "r") }) {
                var (least, most) = Fingers(its, two, left, side);
                Check($"the {(side == "l" ? "left" : "right")} hand{(two ? " of both" : "")} is shown round their neck", least > .02f && most < .12f, $"{least * 100:0.0} to {most * 100:0.0} cm off its middle");
            }
            Check("...and nobody's moved for it", mine.At("j_te_l") == stood && its.At("j_kubi") == was);

            // (pressed in any frame: odd ones, even ones)
            var took = 0;
            for(var i = 0; i < 10; i++) {
                Frame(1 + i % 2);
                Press(0, true);
                Frame(3);
                if(Whose != "") took++;
                Press(0, false);
                Frame(4);
                if(Whose != "") took -= 100;
            }
            Check("each click takes hold, and the button up lets go", took == 10, $"{took} of 10");

            var rest = mine.At("j_te_l");
            Press(0, true);
            Frame(90);
            Check("held on to: still there a second and a half later, with the left hand", Whose != "" && Word("Left") is true && Word("Two") is false && Part("Waits") is false, Whose);
            Check("...and the hand's at their throat", Vector3.Distance(mine.At("j_te_l"), rest) > .1f, $"{Vector3.Distance(mine.At("j_te_l"), rest):0.00} m");
            for(var i = 0; i < 4; i++) { ImGui.GetIO().AddMouseWheelEvent(0, 1); Frame(2); }
            Check("the wheel squeezes", Word("Squeeze") is float hard && MathF.Abs(hard - .4f) < .01f, Whose);
            for(var i = 1; i <= 20; i++) { ImGui.GetIO().AddMousePosEvent(throat.X, throat.Y - i * 12); Frame(); }
            Check("the mouse up lifts", Word("Lift") is > .5f, Whose);
            Press(1, true);
            Frame(3);
            Check("the other button too: both hands", Word("Two") is true, Whose);
            Press(0, false); Press(1, false);
            Frame(3);
            Check("the buttons up: let go of", Whose == "", Whose);
            shift = false;
            Frame(90);
            Check("the key up again: nothing's left of it", !Hands && !ImGui.GetIO().WantCaptureMouse && ((IDictionary)h.Get("chokes.shows")!).Count <= 1);
            h.Call("chokes.Clear");
        }
    }
}
