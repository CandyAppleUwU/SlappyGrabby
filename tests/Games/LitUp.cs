using System;
using System.Collections;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using GameControl = FFXIVClientStructs.FFXIV.Client.Game.Control.Control;

namespace GrabbySlappy.Tests;

internal static partial class Program {
    /// <summary>A prop under the mouse: lit up, or with a line round it, glass like anything else, in the props' colour - red if it can't be used - and not any more once the mouse is off it.
    /// One that's being put down is always all of it.</summary>
    private static unsafe class LitUp {
        internal static void Run() {
            // (a camera that sees as the game's does, as in PeopleComeFirst)
            var from = Stood + new Vector3(0, 2.2f, -3.5f); var size = new Vector2(1600, 900); var io = ImGui.GetIO(); io.DisplaySize = size; var at = There + new Vector3(0, .8f, -.6f);
            var control = (GameControl*)NativeMemory.AllocZeroed((nuint)sizeof(GameControl)); Headless.Asked(typeof(GameControl), "Instance", (nint)control);
            Matrix4x4 seen = Matrix4x4.CreateLookAt(from, at, Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(.78f, size.X / size.Y, .1f, 200); control->ViewProjectionMatrix = seen;
            Headless.Answer("ITargetManager.MouseOverTarget", _ => null);
            // (what draws it, there - and each shape, made already)
            object Empty(string type) => RuntimeHelpers.GetUninitializedObject(Headless.Kind(type)!);
            var overlay = h.Get("overlay")!; var hooks = Headless.Field(overlay.GetType(), "hooks")!; hooks.SetValue(overlay, Empty("Overlay+Hooks")); var ghosts = (IDictionary)h.Get("propGhost.rpGhosts")!; h.Setting("DrawInPicture", true); h.Setting("ShowPosePreview", true);
            var slots = (Array)h.Get("overlay.slots.shown")!; var layer = Convert.ToInt32(Enum.Parse(Headless.Kind("OverlayLayer")!, "Prop")); object? Shown() => slots.GetValue(layer); T Of<T>(string name) => (T)Shown()!.GetType().GetProperty(name, Headless.Any)!.GetValue(Shown())!;
            void Made(string type) {
                var mesh = Empty("GhostSkinMesh"); foreach(var (name, value) in new (string, object)[] { ("Bones", new[] { (0, "prop", Matrix4x4.Identity) }), ("BonesKnown", new[] { 1 }), ("Vertices", Array.CreateInstance(Headless.Kind("GhostSkinVertex")!, 3)), ("Indices", new[] { 0, 1, 2 }) }) Headless.Set(mesh, name, value);
                var shape = Empty("GhostKept+Shape"); Headless.Set(shape, "mesh", mesh); ghosts[Activator.CreateInstance(typeof(ValueTuple<string, bool>), type, false)!] = shape;
            }
            var owner = h.Get("mouseOwner")!; var color = new Vector3(.9f, .2f, .6f); var red = new Vector3(1, .32f, .28f);
            // (its model there while it's looked for: drawn by nobody here)
            var loose = (IDictionary)Headless.Field(h.Get("looseModels")!.GetType(), "loose")!.GetValue(h.Get("looseModels")!)!;
            void Hover(dynamic item, Vector2 mouse) {
                var key = Activator.CreateInstance(typeof(ValueTuple<nint, nint>), (nint)item.P.Owner, (nint)item.Slot)!; var had = loose[key]; loose[key] = Headless.New("LooseModels+Loose", ("Look", (string)item.P.Type), ("Now", Headless.New("LooseModels+LooseModel", ("Model", (nint)0x1000), ("Look", (string)item.P.Type))));
                owner.GetType().GetMethod("ResetHover", Headless.Any)!.Invoke(owner, null); io.MousePos = mouse; ImGui.NewFrame(); try { h.Call("propHandles.RpPlacedHover"); } finally { ImGui.EndFrame(); if(had == null) loose.Remove(key); else loose[key] = had; }
            }
            try {
                foreach(var type in new[] { "rp_mug", "rp_wine" }) {
                    Made(type); var item = Up(type, at); Frames(20); Vector2 on; { var p = Vector4.Transform(new Vector4((Vector3)item.P.Grip.At, 1), seen); on = new Vector2(p.X / p.W * .5f + .5f, .5f - p.Y / p.W * .5f) * size; }
                    h.Setting("PropColor", color); h.Setting("PropLine", false); Hover(item, on); Check(Shown() != null, type + ": the mouse is on it, and it isn't lit up"); if(Shown() == null) { Gone(item); continue; }
                    Check(Of<float>("Line") == 0 && Of<Vector4>("Tint") == new Vector4(color, .62f), type + ": not all of it lit up in its colour", $"{Of<float>("Line")} {Of<Vector4>("Tint")}");
                    h.Setting("PropLine", true); foreach(var wide in new[] { 3f, 7f }) { h.Setting("PropLineWidth", wide); Hover(item, on); var tint = Of<Vector4>("Tint"); Check(Of<float>("Line") == wide && new Vector3(tint.X, tint.Y, tint.Z) == color, $"{type}: no line {wide} wide in its colour", $"{Of<float>("Line")} {tint}"); }
                    Open.Of(h.Get("propGhost")!).LightUp(((Open)item.P).It, false); var not = Of<Vector4>("Tint"); Check(new Vector3(not.X, not.Y, not.Z) == red && Of<float>("Line") == 7, type + ": one that can't be used isn't red", not);
                    Open.Of(h.Get("propGhost")!).Show(((Open)item.P).It, ((Open)item.P.Grip).It, true); Check(Of<float>("Line") == 0, type + ": where one's put, only a line", Of<float>("Line"));
                    Hover(item, on); Check(Of<float>("Line") == 7, type + ": no line again"); Hover(item, new(20, 20)); Check(Shown() == null, type + ": the mouse is off it, and it's still lit up"); Gone(item); Frames(5);
                }
            } finally { hooks.SetValue(overlay, null); h.Setting("PropLine", false); h.Setting("PropLineWidth", 4f); ghosts.Clear(); io.MousePos = new(-9000); Frames(3); }
        }
    }
}
