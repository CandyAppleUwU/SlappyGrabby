using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using Framework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework;

namespace GrabbySlappy.Tests;

// A wheel to spin: bare till there's something on it, stops at what it was told on every screen, spun by whoever may.
internal static unsafe partial class Program {
    private const string Four = "\"ff0000Red\",\"00ff00Green\",\"0000ffBlue\",\"ffff00Yellow\"";
    /// <summary>What's under its pointer, by where its bones are: the pins stand on the lines, so between the two next to the top.</summary>
    private static int UnderPointer(dynamic item, int cut) {
        var parts = (Array)((Open)item.DrinkParts).It!; var pins = 0; for(var i = 3; i < 33; i++) if(((Vector3)Open.Of(parts.GetValue(i)!).Scale).X > .5f) pins++;
        Check(pins == cut, "a pin on each line", $"{pins} of {cut}");
        // (how far round the wheel is: its own top, seen from the front)
        var top = Vector3.Transform(Vector3.UnitZ, (Quaternion)Open.Of(parts.GetValue(1)!).Turn); var turn = MathF.Atan2(top.X, top.Z); var back = (-turn % MathF.Tau + MathF.Tau) % MathF.Tau; return (int)(back / MathF.Tau * cut);
    }
    /// <summary>What's on yours, as it'd be typed into its menu: each its colour, then its name.</summary>
    private static void Writes(dynamic item, params string[] rows) {
        var menu = games.Spins.MenuOf(item); while((int)menu.Rows.Count < rows.Length) menu.Add(); for(var i = 0; i < (int)menu.Rows.Count; i++) menu.Is(i, Open.Kind("WheelSlice").Hear(i < rows.Length ? rows[i] : "808080"));
    }
    /// <summary>Its menu folded up to its title, and asked for again: all of it's there.</summary>
    private static void Unfolds(dynamic item) {
        var w = games.spinMenu; w.IsOpen = true; bool Drawn(bool folds) { ImGui.NewFrame(); w.PreDraw(); if(folds) ImGui.SetNextWindowCollapsed(true, ImGuiCond.Always); else ImGui.SetNextWindowCollapsed((bool)w.Collapsed, (ImGuiCond)w.CollapsedCondition); var drawn = ImGui.Begin((string)w.WindowName, (ImGuiWindowFlags)w.Flags); if(drawn) w.Draw(); ImGui.End(); w.PostDraw(); ImGui.Render(); return drawn; }
        Drawn(false); Drawn(true); Check(!Drawn(false), "folded up by hand, it doesn't stay so"); games.Spins.Hud.Asks(item); Check(Drawn(false) && Drawn(false), "asked for again, and only its title's there"); Drawn(true); Check(!Drawn(false), "then it can't be folded up any more"); w.IsOpen = false;
    }
    private const float Leans = 37 * MathF.PI / 180;   // (which way the wall looks that it's turned by)
    /// <summary>That wall, one and a half metres behind where you stand.</summary>
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static byte Slanting(nint its, RaycastHit* hit, Vector3* from, Vector3* way, float far, int layers, int* which) {
        var looks = new Vector3(MathF.Sin(Leans), 0, MathF.Cos(Leans)); var on = Stood - looks * 1.5f; var along = Vector3.Dot(*way, looks); if(along > -.01f) return 0;
        var t = Vector3.Dot(on - *from, looks) / along; if(t < 0 || t > far) return 0;
        var at = *from + *way * t; var side = Vector3.Cross(Vector3.UnitY, looks); *hit = default; (hit->Point, hit->V1, hit->V2, hit->V3) = (at, at, at + side, at + Vector3.UnitY); return 1;
    }
    /// <summary>Turned by a wall that stands askew: some notch has it square to that, the next one has it off again. With Ctrl held it's turned by a degree, wall or not.</summary>
    private static void SpinByWall() {
        var item = Up("rp_spinwheel", Stood); Frames(3); var ball = Open.Of(h.Get("ballGame")!); var io = ImGui.GetIO();
        void Notch(float by, bool fine) { (io.MouseWheel, io.KeyCtrl) = (by, fine); ball.RpSlideStand(props.Scene, item, Vector2.Zero, Stood, (Vector3?)Stood, true); (io.MouseWheel, io.KeyCtrl) = (0, false); }
        float Askew() { var looks = Vector3.Normalize((Vector3)item.P.World(new Vector3(0, -1, 0)) - (Vector3)item.P.World(Vector3.Zero)); return MathF.Abs(MathF.IEEERemainder(MathF.Atan2(looks.X, looks.Z) - Leans, MathF.PI / 2)) * 180 / MathF.PI; }
        // (the game's own look along a line: nobody else asks for it here, there's no game to be found that has one)
        var where = (nint*)((InteropGenerator.Runtime.Address)typeof(Framework).GetNestedType("Addresses", Headless.Any)!.GetField("Instance", Headless.Any)!.GetValue(null)!).Value; var had = *where; *where = (nint)where;
        Headless.Asked(typeof(BGCollisionModule), "RaycastMaterialFilter", (nint)(delegate* unmanaged<nint, RaycastHit*, Vector3*, Vector3*, float, int, int*, byte>)&Slanting);
        try {
            foreach(var begins in new[] { 0f, .1f, -.2f }) foreach(var way in new[] { 1f, -1f }) {
                props.Scene.Put(item.P.Id, Stood, begins); var square = 0; for(var i = 0; i < 24; i++) { float before = item.P.PutYaw; Notch(way, false); if(Askew() < .01f) square++; var by = MathF.Abs((float)item.P.PutYaw - before) * 180 / MathF.PI; Check(by is > 7 and < 23, "a notch turns it by that much", by); }
                Check(square is 4 or 5, "square to the wall four times on its way round", $"{square} from {begins} by {way}");
            }
            while(Askew() > .01f) Notch(1, false); for(var i = 1; i <= 5; i++) { Notch(1, true); Check(MathF.Abs(Askew() - i) < .01f, "with Ctrl held it's turned by a degree", Askew()); }
        } finally { *where = had; Headless.Asked(typeof(BGCollisionModule), "RaycastMaterialFilter", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint>)&Nothing); }
        Gone(item);
    }
    /// <summary>What pairs are told of a wheel while somebody fills it in: a name once it's done, not each letter of it; no more than once a second, but a spin at once. What's told is what a pair has.</summary>
    private static void SpinTold() {
        var spins = games.Spins; var item = Up("rp_spinwheel", Stood + new Vector3(0, 0, 2.4f)); Frames(4); var menu = spins.MenuOf(item); var live = spins.Of(item); var slice = Open.Kind("WheelSlice"); string key = item.Key;
        var told = new List<string>(); int looks = live.Look; void Runs(int frames) { for(var i = 0; i < frames; i++) { Frames(1); string says = games.Say(); if(told.Count == 0 || told[^1] != says) told.Add(says); } }
        int Frame() => (int)h.Get("renderFrame")!;
        // (as the window does it: each frame somebody's at that row, with what it was before that frame)
        void Types(int row, string name, bool at = true) { for(var n = 1; n <= name.Length; n++) { menu.Is(row, slice.Hear("ff0000" + name[..n])); for(var i = 0; i < 6; i++) { if(at) menu.At(row, slice.Hear("ff0000" + name[..(i == 0 ? n - 1 : n)]), Frame()); Runs(1); } } }
        Runs(5); told.Clear(); Runs(1); looks = live.Look; told.Clear(); Types(0, "Buy everybody a drink"); Check(told.Count == 1 && (int)live.Look == looks && (int)live.Wheel.Slices.Length == 0, "told, or painted, with every letter", $"{told.Count} {(int)live.Look - looks}");
        Runs(90); Check(told.Count == 2 && (int)live.Look == looks + 1 && told[^1].Contains("Buy everybody a drink"), "a name that's done is told once, and painted once", $"{told.Count} {(int)live.Look - looks}");
        // straight on to the next row: the last one's on it while that one's being typed
        Types(0, "Dance"); Types(1, "Sing"); Check((string)live.Wheel.Slices[0].Name == "Dance" && (int)live.Wheel.Slices.Length == 1, "on to the next one: the last one isn't on it", live.Wheel.Slices.Length); Check((bool)menu.Enough, "there's enough on it with what's being typed");
        // spun with a word still being typed: it's on it, and what it picks stays
        spins.Spin(item); Check((int)live.Wheel.Slices.Length == 2 && (int)live.Wheel.Spun == 1, "spun without what's just been typed"); told.Clear(); Runs(2); Check(told[^1].Contains("Sing") && told[^1].Contains($"\"{key}\",0,1,1,"), "a spin waits to be told", told[^1]);
        // what's told, as a pair reads it
        { var hears = Open.Kind("SpinWheel").Hear(Said()); Check((string)hears.Item1 == key && (int)hears.Item2.Lands == (int)live.Wheel.Lands && (int)hears.Item2.Within == (int)live.Wheel.Within && (bool)hears.Item2.Same(live.Wheel.Slices), "a pair has another wheel than you"); }
        Check(Till(10, () => !(bool)live.Turns), "it never stops"); Runs(3); Check((int)live.Wheel.Lands >= 0 && (int)live.StandsOut == (int)live.Wheel.PartAt((int)live.Wheel.Lands), "what it picked is taken back");
        // other colours, over and over
        Runs(70); told.Clear(); var frames = 0; var since = (double)Open.Kind("PropHands").RpClock; for(; frames < 120; frames++) { if(frames % 4 == 0) menu.Shuffle(); Runs(1); } var took = (double)Open.Kind("PropHands").RpClock - since;
        Check(told.Count <= took + 2, "told of thirty clicks one by one", $"{told.Count} in {took:0.0} s"); Runs(90); { var hears = Open.Kind("SpinWheel").Hear(Said()); Check((bool)hears.Item2.Same(live.Wheel.Slices), "the last of them's never told"); }
        // too much to say: a pair's wish to spin stays in it, or it'd be done twice
        { var gone = new List<string>(); string fits = Open.Kind("StateTrim").Fit("{\"v\":1,\"spinit\":[\"k\",3],\"spin\":[\"" + new string('x', 9000) + "\"]}", 7900, gone); Check(fits.Contains("spinit") && gone.Count == 1 && gone[0] == "spin", "left out when it's too much", fits.Length); }
        // the first heard of a pair may be old: whatever they'd like in it isn't done. Asked again, it is; not asked any more, the next one's new whatever its number
        { var pair = Open.Of(Headless.New("RemotePlayer", ("Uid", "SOMEBODY"))); void Hears(string says) => Open.Kind("SpinWheels").Hear(((Open)pair).It!, JsonDocument.Parse("{" + says + "}").RootElement.Clone()); bool Wants() => pair.Games.SpinAsks is not null && (int)pair.Games.SpinAsks.Item2 != (int)pair.Games.SpinSeen;
          Hears("\"spinit\":[\"k\",5]"); Check(!Wants(), "done, though it may be long ago"); Hears("\"spinit\":[\"k\",6]"); Check(Wants(), "asked again, and nothing's done"); Hears(""); Hears("\"spinit\":[\"k\",5]"); Check(Wants(), "they began anew, and nothing's done"); }
        Gone(item); Till(5, () => !(bool)spins.Any);
    }
    private static void Spin() {
        var spins = games.Spins;
        foreach(var size in new[] { 1f, 2f }) {
            // yours: bare first, then with something on it
            var item = Up("rp_spinwheel", Stood + new Vector3(0, 0, 2.4f)); item.P.Size = size; Frames(4); string key = item.Key; var live = spins.Of(item); var menu = spins.MenuOf(item);
            Check((int)menu.Rows.Count == 2 && !(bool)menu.Others, "a new one begins with what the last had on it"); Check(Told("spin", d => d.GetArrayLength() == 7 && d[0].GetString() == key && d[1].GetInt32() == 0), "a bare one's told of", Said()); spins.Spin(item); Frames(3); Check(!(bool)live.Turns, "a bare one turns"); UnderPointer(item, 0);
            Writes(item, "ff0000Red", "808080", "00ff00Green", "0000ffBlue", "ffff00Yellow"); Frames(3); Check((int)live.Wheel.Cut == 12 && (int)live.Wheel.Parts == 4, "four big parts, twelve pins", $"{(int)live.Wheel.Parts}, {(int)live.Wheel.Cut}"); Check(Till(1.5, () => Told("spin", d => d.GetArrayLength() == 11)), "an empty row isn't on it", Said());
            {
                spins.Spin(item); Frames(2); Check((bool)live.Turns && (bool)props.Games.HeldFast(item), "spun: it turns, and isn't moved meanwhile"); int spun = live.Wheel.Spun; spins.Spin(item); Frames(2); Check((int)live.Wheel.Spun == spun, "spun again while it turns");
                Writes(item, "ff0000Red", "00ff00Other"); Frames(10); Check((int)live.Wheel.Cut == 12, "what's on it changed while it turns"); Writes(item, "ff0000Red", "00ff00Green", "0000ffBlue", "ffff00Yellow");
                Check(Till(10, () => !(bool)live.Turns), "it never stops"); Frames(2); int lands = live.Wheel.Lands; Check(lands >= 0 && UnderPointer(item, 12) == lands, "stopped somewhere else than it was told", $"{UnderPointer(item, 12)} for {lands}"); Check((int)live.StandsOut == lands / 3 && (int)live.Last.Count == 1 && ((Open)live.Last[0]).It!.Equals(((Open)live.Wheel.Slices[lands / 3]).It), "what it picked"); Check(!(bool)spins.Stirs(item), "still moving, once it stands");
            }
            Writes(item, "ff0000Red", "00ff00Other"); Frames(3); Check((int)live.StandsOut == -1 && (int)live.Last.Count == 0, "changed since: what it picked isn't on it like that"); Writes(item, "ff0000Red", "00ff00Green"); Frames(3);
            // a pair would like to spin it: once for each time they say so - not if it's yours alone
            { int had = live.Wheel.Spun; Frames(2); Tells($",\"spinit\":[\"{key}\",5]"); Frames(5); Check((int)live.Wheel.Spun == had, "spun by a pair, and it's yours alone"); Quiet(); Frames(2); menu.Lets(true); Frames(2); Tells($",\"spinit\":[\"another\",6]"); Frames(5); Check((int)live.Wheel.Spun == had, "somebody else's asked for, yours spun"); Tells($",\"spinit\":[\"{key}\",7]"); Frames(5); Check((int)live.Wheel.Spun == had + 1, "a pair can't spin it"); Frames(60); Check((int)live.Wheel.Spun == had + 1, "asked once, spun twice"); }
            // gone in the middle of it
            Quiet(); Gone(item); Check(Till(5, () => !(bool)spins.Any), "gone, and still kept"); Check(!Said().TryGetProperty("spin", out _), "gone, and still told of", Said());
        }
        // a pair's: as they say it is, seen to turn from its beginning whenever that was by their clock
        { var item = Up("rp_spinwheel", There + new Vector3(0, 0, 1), ours: false); string key = item.Key; Frames(3); var live = spins.Of(item); UnderPointer(item, 0); void Says(int spun, int lands, int began, int open = 1) => Tells($",\"spin\":[\"{key}\",{open},3,{spun},{lands},50,{began},{Four}]");
          Says(0, -1, 1); Frames(3); Check((int)live.Wheel.Cut == 12 && !(bool)live.Turns, "a pair's, not spun yet"); Says(1, 7, 1); Frames(3); Check((bool)live.Turns, "a pair's doesn't turn"); Check(Till(10, () => !(bool)live.Turns), "a pair's never stops"); Frames(2); Check(UnderPointer(item, 12) == 7 && (int)live.StandsOut == 7, "a pair's stops somewhere else"); Check((double)live.PickedAt > 0, "a pair's: nothing said of what it picked");
          Check(!Said().TryGetProperty("spin", out _), "theirs told of as yours"); spins.Spin(item); Frames(2); Check(Told("spinit", d => d[0].GetString() == key && d[1].GetInt32() > 0), "they aren't asked", Said()); Check(!(bool)live.Turns, "theirs turned by you"); Check(Till(8, () => !Said().TryGetProperty("spinit", out _)), "asked for ever");
          Says(2, 3, 1); Frames(3); Check((bool)live.Turns, "spun again, and it doesn't turn"); Check(Till(10, () => !(bool)live.Turns), "...or never stops");
          Says(2, 3, 1, 0); Frames(3); spins.Spin(item); Frames(2); Check(!Said().TryGetProperty("spinit", out _), "asked, though only they may spin it");
          foreach(var bad in new[] { "[]", "7", "null", "\"x\"", "{}", $"[\"{key}\",1,2,3,4,5]", $"[\"{key}\",1,1,1e30,1,1,1]", $"[\"{key}\",1,1,3,-9,900,0]", $"[\"{key}\",1,1,4,99,-3,1,\"zz\"]", $"[\"{key}\",1,-7,5,99,0,1,{Four}]", $"[\"{key}\",1,99,5,99,0,1,{Four}]", $"[\"{key}\",1,3,6,0,50,1,{string.Join(',', Enumerable.Repeat("\"ffffffa\"", 40))}]" }) { Tells(",\"spin\":" + bad); Frames(4); Check(float.IsFinite((float)live.Turn), "told " + bad); }
          Quiet(); Gone(item); Till(5, () => !(bool)spins.Any); }
        // come upon one that was spun long ago: it stands as it stands, and that's no news
        { var item = Up("rp_spinwheel", There + new Vector3(0, 0, 1), ours: false); string key = item.Key; Tells($",\"spin\":[\"{key}\",1,3,3,5,50,{(int)Open.Kind("RoastSaid").Told((double)Open.Kind("PropHands").RpClock - 600.0)},{Four}]"); Frames(3); var live = spins.Of(item); Check(!(bool)live.Turns && UnderPointer(item, 12) == 5 && (int)live.StandsOut == 5, "spun long ago, and it turns"); Check((double)live.PickedAt < 0, "spun long ago, and it's shouted out"); Quiet(); Gone(item); Till(5, () => !(bool)spins.Any); }
        // each slice once, twice, three times round: as often as there's room for, each as likely as any other, and a pair has the same
        { var wheel = Open.Kind("SpinWheel"); var one = Open.Kind("WheelSlice"); dynamic Of(int many, int times) { var all = Array.CreateInstance(Headless.Dll.GetType("SlappyProps.WheelSlice") ?? Headless.Dll.GetType("GrabbySlappy.WheelSlice")!, many); for(var i = 0; i < many; i++) all.SetValue(((Open)one.Hear($"{i * 4000 + 99:x6}{i}")).It, i); return Open.Of(Activator.CreateInstance(Headless.Dll.GetType("SlappyProps.SpinWheel")!, all, true, 0, -1, 50, 1, times)!); }
          foreach(var (many, times, parts) in new[] { (2, 1, 2), (2, 3, 6), (8, 1, 8), (8, 2, 16), (8, 3, 24), (10, 3, 30), (11, 3, 22), (15, 2, 30), (16, 2, 16), (16, 3, 16), (30, 3, 30), (1, 1, 1) }) { var w = Of(many, times); int cut = w.Cut; Check((int)w.Parts == parts && cut is >= 12 and <= 30 && cut % parts == 0, $"{many} slices, {times} times", $"{(int)w.Parts} parts, {cut} pins"); var often = new int[many]; for(var i = 0; i < cut; i++) { string name = w.On(i).Name; often[int.Parse(name)]++; } Check(often.All(o => o == often[0]), $"{many} slices, {times} times: some are likelier", string.Join(' ', often)); }
          var item = Up("rp_spinwheel", Stood + new Vector3(0, 0, 2.4f)); Frames(3); var live = spins.Of(item); var menu = spins.MenuOf(item); Check((int)menu.Times == 1, "a new one's slices are on it more than once"); Writes(item, "ff0000Red", "00ff00Green", "0000ffBlue"); Frames(3); int look = live.Look; menu.Repeats(3); Frames(3); Check((int)live.Wheel.Parts == 9 && (int)live.Look == look + 1, "three times, and it isn't painted so", (int)live.Wheel.Parts); Check(Till(1.5, () => Told("spin", d => d[2].GetInt32() == 3)), "...or told", Said()); var hears = Open.Kind("SpinWheel").Hear(Said()); Check((int)hears.Item2.Parts == 9 && (int)hears.Item2.Cut == (int)live.Wheel.Cut, "a pair has other parts than you");
          spins.Spin(item); Frames(2); Check(Till(10, () => !(bool)live.Turns), "it never stops"); Frames(2); int lands = live.Wheel.Lands; Check(UnderPointer(item, (int)live.Wheel.Cut) == lands && (int)live.StandsOut == lands / ((int)live.Wheel.Cut / 9), "three times: another part stands out than it stopped at"); menu.Repeats(1); Frames(3); Check((int)live.StandsOut == -1, "cut anew, and what it picked still stands out");
          // (nobody's to take what you put down: a wheel's key is told all the same, or nobody could spin it)
          h.Setting("RpShare", false); Frames(2); { var words_ = h.Call("propWords.RpState", 0)!.ToString()!; Check(words_.Contains($"\"{(string)item.Key}\""), "nobody's let take your things, and nobody can spin your wheel", words_); } h.Setting("RpShare", true);
          // typed on while it turns: that's not on it, and what it picks stays
          { var w = games.spinMenu; spins.Hud.Asks(item); w.IsOpen = true; void Draws(int n) { for(var i = 0; i < n; i++) { h["renderFrame"] = ++frame; spins.Step(); ImGui.GetIO().DeltaTime = 1 / 60f; ImGui.NewFrame(); w.PreDraw(); ImGui.Begin((string)w.WindowName, (ImGuiWindowFlags)w.Flags); w.Draw(); ImGui.End(); w.PostDraw(); ImGui.Render(); } } void Types(string what) { foreach(var c in what) { ImGui.GetIO().AddInputCharacter(c); Draws(3); } }
            Draws(4); Headless.Set(((Open)w).It!, "types", 0); Draws(4); Types("ab"); string half = menu.Rows[0].Name; Check(half.Contains("ab"), "nothing can be typed into it", half); spins.Spin(item); Draws(3); Types("cd"); Check((bool)live.Turns && (string)menu.Rows[0].Name == half, "typed on while it turns", (string)menu.Rows[0].Name);
            Check(Till(10, () => !(bool)live.Turns), "it never stops"); Draws(3); Check((int)live.StandsOut >= 0 && (int)live.Last.Count >= 1, "what it picked is taken back by what's typed"); w.IsOpen = false; spins.Hud.AsksNoMore(); for(var i = 0; i < 2; i++) { ImGui.NewFrame(); ImGui.Render(); } }
          // as big as five of it, on a pair's screen too
          var words = Headless.Dll.GetType("GrabbySlappy.PropWords")!; object Reads(string says) => words.GetMethod("RpReadMore", Headless.Any)!.Invoke(null, [says])!; var board = Up("rp_chess", Stood + new Vector3(0, 0, 5)); Frames(2);
          foreach(var (prop, told, is_) in new[] { (item, "S1.5", 1.5f), (item, "S5", 5f), (item, "S9", 5f), (board, "S2", 2f), (board, "S5", 2f) }) Check((float)words.GetMethod("SizeTold", Headless.Any)!.Invoke(null, [((Open)prop.P).It, Reads(told)])! == is_, $"a pair's {(string)prop.P.Type} told of as {told}"); Gone(board); Gone(item); Till(5, () => !(bool)spins.Any); }
        // its ghost turns as it does: each point on the bone it's on, and a bone's matrix is what that does to a point
        { var item = Up("rp_spinwheel", Stood + new Vector3(0, 0, 2.4f)); Frames(3); var rigs = (IDictionary)h.Get("propPack.rigs")!; var folder = Directory.CreateTempSubdirectory("slappy-spin-").FullName; using(var packed = File.OpenRead(Directory.GetFiles(Path.Combine(Path.GetDirectoryName(Headless.Dll.Location)!, "Props"), "rp_spinwheel_*.prop").Single())) Open.Kind("PackedProps").Unpack(packed, folder); var data = File.ReadAllBytes(Directory.GetFiles(folder, "*.mdl", SearchOption.AllDirectories).Single()); Directory.Delete(folder, true); var made = Headless.Dll.GetType("GrabbySlappy.PropGhost")!.GetMethod("RpGhostFrom", Headless.Any)!.Invoke(null, [data, rigs["rp_spinwheel"], .0008f, false])!;
          var points = (Array)Headless.Field(made.GetType(), "Vertices")!.GetValue(made)!; var kind = points.GetType().GetElementType()!; var seen = new HashSet<int>(); foreach(var point in points) { var at = (Vector3)Headless.Field(kind, "RestA")!.GetValue(point)!; var box = System.Runtime.InteropServices.GCHandle.Alloc(Headless.Field(kind, "BonesA")!.GetValue(point), System.Runtime.InteropServices.GCHandleType.Pinned); int bone = *(byte*)box.AddrOfPinnedObject(); box.Free(); seen.Add(bone); var off = MathF.Sqrt(at.X * at.X + (at.Z - 1.22f) * (at.Z - 1.22f)); if(off is > .71f and < .74f && at.Y is > -.15f and < -.08f) Check(bone == 1, "the rim's ghost doesn't turn with the wheel", $"{bone} at {at}"); }
          Check(((Array)Headless.Field(made.GetType(), "Bones")!.GetValue(made)!).Length == 33 && seen.Count == 33, "its ghost has other bones than it has", seen.Count);
          Writes(item, "ff0000Red", "00ff00Green", "0000ffBlue"); Frames(2); spins.Spin(item); Frames(40); var parts = (Array)((Open)spins.Parts(item)).It!; var some = new Vector3(.3f, -.1f, 1.7f); foreach(var part in parts) { dynamic p = Open.Of(part!); Check(Vector3.Distance(Vector3.Transform(some, (Matrix4x4)p.Matrix), (Vector3)p.Apply(some)) < 1e-4f, "a bone's matrix puts a point somewhere else"); }
          Till(10, () => !(bool)spins.Of(item).Turns); Gone(item); Till(5, () => !(bool)spins.Any); }
        // its picture: a name's in the middle of its part, as far from both of its lines; a line between two parts isn't steps
        { var face = Headless.Dll.GetType("GrabbySlappy.WheelFace")!; var kind = Headless.Dll.GetType("SlappyProps.SpinWheel")!; var one = Headless.Dll.GetType("SlappyProps.WheelSlice") ?? Headless.Dll.GetType("GrabbySlappy.WheelSlice")!; const int side = 1024;
          Vector3[] Paints(params string[] names) { var all = Array.CreateInstance(one, names.Length); for(var i = 0; i < names.Length; i++) all.SetValue(Activator.CreateInstance(one, names[i], i % 2 == 0 ? 0xffffff : 0xd0d0d0), i); var packed = (byte[])face.GetMethods(Headless.Any).Single(m => m.Name == "Paint" && m.GetParameters().Length == 3).Invoke(null, [Activator.CreateInstance(kind, all, true, 0, -1, 50, 1, 1), -1, default(System.Threading.CancellationToken)])!; var to = new Vector3[side * side]; Vector3 C(int c) => new((c >> 11) / 31f, (c >> 5 & 63) / 63f, (c & 31) / 31f);
            for(var b = 0; b < side * side / 16; b++) { Vector3 p = C(BitConverter.ToUInt16(packed, b * 8)), q = C(BitConverter.ToUInt16(packed, b * 8 + 2)); var w = BitConverter.ToUInt32(packed, b * 8 + 4); for(var i = 0; i < 16; i++) to[(b / (side / 4) * 4 + i / 4) * side + b % (side / 4) * 4 + i % 4] = (w >> 2 * i & 3) switch { 0 => p, 1 => q, 2 => (2 * p + q) / 3, _ => (p + 2 * q) / 3 }; } return to; }
          string[] names = ["Paper", "4", "Rock", "gypsy", "ABC", "mmm", "Dance", "漢字"]; var with = Paints(names); var bare = Paints(names.Select(_ => "").ToArray()); var high = new float[names.Length]; var low = new float[names.Length];
          for(var y = 0; y < side; y++) for(var x = 0; x < side; x++) if((with[y * side + x] - bare[y * side + x]).Length() > .5f) { float dx = x + .5f - side / 2, dy = y + .5f - side / 2; var round = MathF.Atan2(dx, -dy) / MathF.Tau; if(round < 0) round += 1; var part = Math.Min((int)(round * names.Length), names.Length - 1); var (sin, cos) = MathF.SinCos((part + .5f) / names.Length * MathF.Tau); var off = dx * cos + dy * sin; high[part] = MathF.Max(high[part], off); low[part] = MathF.Max(low[part], -off); }
          for(var i = 0; i < names.Length; i++) Check(high[i] > 8 && MathF.Abs(high[i] - low[i]) < .15f * (high[i] + low[i]), $"'{names[i]}' isn't in the middle of its part", $"{high[i]:0} over, {low[i]:0} under");
          var between = 0; for(var x = side / 2 + 130; x < side - 90; x++) for(var y = 0; y < side / 2; y++) if(bare[y * side + x].X is > .84f and < .98f) between++; Check(between > 300, "the lines between its parts are steps", between); }
        // its menu
        { var item = Up("rp_spinwheel", Stood + new Vector3(0, 0, 2.4f)); Frames(3); games.Menus(); Check(!(bool)games.spinMenu.IsOpen, "its menu's up for nothing"); spins.Hud.Asks(item); games.Menus(); Check((bool)games.spinMenu.IsOpen, "its menu isn't up"); games.spinMenu.IsOpen = false; games.Menus(); Check((long)spins.Hud.AsksFor == 0, "its menu can't be closed"); spins.Hud.Asks(item); Gone(item); Frames(2); games.Menus(); Check(!(bool)games.spinMenu.IsOpen, "its menu's up, and it's gone"); Till(5, () => !(bool)spins.Any); }
        // a label over it: it doesn't go along with a picture that shivers, but does with the camera
        { var label = Open.Of(Headless.New("SteadySpot")); var at = (Vector2)label.Of(new Vector2(500, 300), 4f, 1); var still = true; for(var i = 2; i < 200; i++) still &= (Vector2)label.Of(new Vector2(500 + 2 * MathF.Sin(i * 2.1f), 300 + 2 * MathF.Cos(i * 1.7f)), 4f, i) == at; Check(still, "it shivers"); var far = (Vector2)label.Of(new Vector2(640, 300), 4f, 200); Check(MathF.Abs(far.X - 640) <= 5, "it's left behind", far); Check((Vector2)label.Of(new Vector2(90, 90), 4f, 300) == new Vector2(90, 90), "it comes from where it was, long ago"); }
        // no more goes into a name's box than a name may have
        { var slice = Open.Kind("WheelSlice"); foreach(var (letter, most) in new[] { ("a", 40), ("é", 36), ("漢", 24), ("🎉", 6) }) { var name = ""; for(var i = 0; i < 100 && System.Text.Encoding.UTF8.GetByteCount(name + letter) <= (int)slice.Room(name); i++) name += letter; Check(name.EnumerateRunes().Count() == most && (string)slice.Fit(name) == name, $"so many '{letter}' go into a name", name.Length); Check(System.Text.Json.JsonEncodedText.Encode(name, System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping).EncodedUtf8Bytes.Length <= 72, $"'{letter}' takes more room in a message than it may"); } }
        Frames(5);
    }
}
