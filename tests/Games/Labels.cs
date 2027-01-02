using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Device = FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Device;
using GameControl = FFXIVClientStructs.FFXIV.Client.Game.Control.Control;

namespace GrabbySlappy.Tests;

internal static partial class Program {
    /// <summary>What's written over a game, with the camera shaken as the game does it for smoother edges: nothing of it moves while the camera stands, and it goes along once that turns.</summary>
    private static unsafe class Labels {
        private static readonly Vector2 size = new(1600, 900);
        private static GameControl* control;
        private static Matrix4x4 clean, shaken;
        private static Vector3 table;

        private static Vector2 On(Vector3 at, in Matrix4x4 by) { var p = Vector4.Transform(new Vector4(at, 1), by); return new Vector2(p.X / p.W * .5f + .5f, .5f - p.Y / p.W * .5f) * size; }
        private static float Halton(int i, int by) { var (f, r) = (1f, 0f); for(; i > 0; i /= by) { f /= by; r += f * (i % by); } return r; }
        /// <summary>The camera in that frame, that many pixels off its place (measured in the game with DLSS: a third of one to each side).</summary>
        private static void Camera(float turned, int frame, float pixels) {
            clean = Matrix4x4.CreateLookAt(table + new Vector3(0, 1.7f, -3.5f), table + new Vector3(turned, .5f, 0), Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(.78f, size.X / size.Y, .1f, 200);
            var off = new Vector2(Halton(frame % 64 + 1, 2) - .5f, Halton(frame % 64 + 1, 3) - .5f) * 4 * pixels / size;
            shaken = clean * new Matrix4x4(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
            (shaken.M11, shaken.M21, shaken.M31, shaken.M41) = (clean.M11 + off.X * clean.M14, clean.M21 + off.X * clean.M24, clean.M31 + off.X * clean.M34, clean.M41 + off.X * clean.M44);
            (shaken.M12, shaken.M22, shaken.M32, shaken.M42) = (clean.M12 + off.Y * clean.M14, clean.M22 + off.Y * clean.M24, clean.M32 + off.Y * clean.M34, clean.M42 + off.Y * clean.M44);
            control->ViewProjectionMatrix = shaken;
        }
        /// <summary>Every point that was drawn.</summary>
        private static List<Vector2> Drawn() { var all = new List<Vector2>(); var data = ImGui.GetDrawData(); for(var i = 0; i < data.CmdListsCount; i++) { var list = (ImDrawList*)data.CmdLists[i]; for(var v = 0; v < list->VtxBuffer.Size; v++) all.Add(list->VtxBuffer[v].Pos); } return all; }
        private static bool Of(Vector3 at, out Vector2 on) { object?[] with = [at, null]; var seen = (bool)Headless.Dll.GetType("GrabbySlappy.LabelSpot")!.GetMethod("Of", Headless.Any)!.Invoke(null, with)!; on = (Vector2)with[1]!; return seen; }

        internal static void Run() {
            ImGui.GetIO().DisplaySize = size;
            control = (GameControl*)NativeMemory.AllocZeroed((nuint)sizeof(GameControl)); Headless.Asked(typeof(GameControl), "Instance", (nint)control);
            var device = (Device*)NativeMemory.AllocZeroed((nuint)sizeof(Device)); (device->Width, device->Height) = ((uint)size.X, (uint)size.Y); var place = (nint*)NativeMemory.AllocZeroed(16); *place = (nint)device; Headless.Asked(typeof(Device), "Instance", (nint)place);
            typeof(Dalamud.Interface.Utility.ImGuiHelpers).GetProperty("MainViewport", Headless.Any)!.SetValue(null, ImGui.GetMainViewport());   // (Dalamud's own frame does)
            // (as Dalamud does it: by the game's matrix, the shake in it)
            Headless.Answer("IGameGui.WorldToScreen", with => { for(var i = 1; i < with.Length; i++) with[i] = i == 1 ? On((Vector3)with[0]!, shaken) : true; return true; });
            foreach(var (name, type, pose) in new[] { ("roulette", "rp_roulette", 0), ("poker", "rp_cardtable", 0), ("blackjack", "rp_cardtable", 1), ("chess", "rp_chess", 0), ("pool", "rp_pooltable", 0), ("race", "rp_race_mountain", 0) }) {
                table = Stood + new Vector3(0, 0, name == "race" ? 2 : 3); var item = Up(type, table, pose: pose); var shake = 0; void See(float turned = 0) { Camera(turned, ++shake, .3f); if(name == "pool") games.Pool.Hud.PoolAsk(((Open)item).It!); Frame(); }
                stands = table - new Vector3(0, 0, 1.3f); for(var i = 0; i < 40; i++) See();
                var was = Drawn(); var moved = 0; var most = 0f; Check(was.Count > 60, name + ": nothing's written over it", was.Count);
                for(var i = 0; i < 70; i++) { See(); var now = Drawn(); var off = now.Count != was.Count ? 999 : now.Zip(was, Vector2.Distance).DefaultIfEmpty().Max(); if(off > 0) moved++; most = MathF.Max(most, off); was = now; }
                Check(moved == 0, name + ": what's written over it shivers", $"in {moved} of 70 frames, {most:0.00} px");
                // (the camera turned: it goes along, and all of it by as much)
                See(.2f); var turned = Drawn(); var ways = turned.Zip(was, (a, b) => a - b).ToArray(); Check(turned.Count == was.Count && ways.Length > 0 && ways[0].Length() > 1, name + ": the camera turns, and it stays"); Check(ways.All(w => Vector2.Distance(w, ways[0]) < .01f), name + ": its parts go each their own way", string.Join(" ", ways.GroupBy(w => w).Select(g => $"{g.Count()}x{g.Key}")));
                Gone(item); Frames(5); games.Pool.Hud.PoolSetsNoMore();
            }
            stands = Stood;
            // where it is: where the picture has it, to half a pixel - with a picture made a third as big too. A camera that looks past its middle by itself keeps the game's word
            var dice = new Random(5); var wrong = 0; var shivers = 0;
            foreach(var pixels in new[] { 0, .3f, .9f }) for(var n = 0; n < 200; n++) {
                var at = table + new Vector3(dice.NextSingle() * 3 - 1.5f, dice.NextSingle() * 1.4f, dice.NextSingle() * 3 - 1.5f); Vector2? first = null;
                for(var i = 0; i < 16; i++) { Camera(n * .002f, i, pixels); if(!Of(at, out var on)) { wrong++; break; } var far = on - On(at, clean); if(MathF.Abs(far.X) > .52f || MathF.Abs(far.Y) > .52f) wrong++; first ??= on; if(on != first) shivers++; }
            }
            Check(wrong == 0, "a label isn't where its place is", wrong); Check(shivers == 0, "a label shivers", shivers);
            Camera(0, 3, 40); var aside = table + new Vector3(.3f, .6f, 0); Of(aside, out var said); Check(Vector2.Distance(said, On(aside, shaken)) < .75f, "a camera that looks aside: the label's elsewhere", said - On(aside, shaken));
        }
    }
}
