using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using Dalamud.Game.ClientState.Objects.SubKinds;

namespace GrabbySlappy.Tests;

// A throat squeezed: how the breath goes and comes back (source/Breath.cs), who may (source/ChokeRules.cs), what's told and heard of it, and that they go down
// with none left (source/Chokes.cs). The built GrabbySlappy.dll outside the game (tests/Contracts/Headless.cs).
//   dotnet run            today's Debug build
internal static partial class Program {
    private const string PalUid = "TESTAPAL22", MyUid = "TESTASELF4";
    private const float Dt = 1 / 30f;
    private static int failed;
    private static Headless h = null!;
    private static readonly IPlayerCharacter Me = Headless.Someone("Testa Probe", 0, default), Pal = Headless.Someone("Proba Secunda", 2, new(0, 0, 1));

    private static int Main() {
        Headless.Load(Path.Combine(Headless.Meta("Here"), "..", "..", "source", "bin", "Debug", "GrabbySlappy.dll"));
        return Run();
    }

    // (Dalamud's own dlls are only found from there on)
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int Run() {
        Figure.Answers();
        Breath();
        Asked();
        Down();
        Told();
        Bodies();
        Mouse.Run();
        FreeHand.Run();
        Every();
        Console.WriteLine(failed == 0 ? "all ok" : $"{failed} failed");
        return failed == 0 ? 0 : 1;
    }

    private static void Check(string what, bool ok, string saw = "") {
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}{(ok || saw == "" ? "" : $": {saw}")}");
        if(!ok) failed++;
    }

    // ---------------------------------------------------------------- the breath, by itself

    private static void Breath() {
        static (Action<float, float> Step, Func<float> Left) One() {
            var it = Headless.New("Breath");
            return (it.GetType().GetMethod("Step", Headless.Any)!.CreateDelegate<Action<float, float>>(it), () => (float)it.GetType().GetProperty("Left", Headless.Any)!.GetValue(it)!);
        }
        static float Takes(float squeeze) {
            var (step, left) = One();
            var t = 0f;
            while(left() > 0 && t < 2000) { step(Dt, squeeze); t += Dt; }
            return t;
        }
        float hard = Takes(1), half = Takes(.5f);
        Check("squeezed as hard as it goes: gone in some 25 seconds", MathF.Abs(hard - 25) < .5f, $"{hard:0.0} s");
        Check("half as hard: four times as long", MathF.Abs(half / hard - 4) < .1f, $"{half:0.0} s");
        Check("a hand that only rests there takes none", Takes(0) >= 2000);
        var (go, now) = One();
        for(var t = 0f; t < 20; t += Dt) go(Dt, 1);
        var low = now();
        for(var t = 0f; t < 7; t += Dt) go(Dt, 0);
        Check("let go of: all of it back within seven seconds", low < .25f && now() == 1, $"{low:0.00}, then {now():0.00}");
        go(Dt, float.NaN); go(float.NaN, 1); go(Dt, float.PositiveInfinity);
        Check("a number that's none changes nothing", now() == 1, $"{now()}");
        go(Dt, 1000);
        Check("harder than it goes is as hard as it goes", MathF.Abs(1 - now() - Dt / 25) < 1e-4f, $"{now()}");
    }

    // ---------------------------------------------------------------- a pair's hand on you

    private static object Remote => ((IDictionary)h.Get("remotes")!)[PalUid]!;
    private static object Chokes => h.Its("chokes");
    private static float Left => (float)Chokes.GetType().GetProperty("Left", Headless.Any)!.GetValue(Chokes)!;
    private static bool OnYou => (bool)Chokes.GetType().GetProperty("OnYou", Headless.Any)!.GetValue(Chokes)!;
    private static string Asking => (string)Headless.Field(Chokes.GetType(), "asking")!.GetValue(Chokes)!;
    private static object Rules => Headless.Field(h.Its("consents").GetType(), "Choke")!.GetValue(h.Its("consents"))!;
    private static void Rule(string what) => Rules.GetType().GetMethod(what, Headless.Any)!.Invoke(Rules, [PalUid]);
    private static object? SaysOf(string what) => Headless.PairValue(Remote, "Choke") is { } its ? Headless.Field(its.GetType(), what)!.GetValue(its) : null;
    private static string Said() {
        var text = new StringBuilder();
        Chokes.GetType().GetMethod("State", Headless.Any)!.Invoke(Chokes, [text]);
        return text.ToString();
    }

    private static int Zone(string kind) {
        var all = (Array)Headless.Field(Headless.Dll.GetType("GrabbySlappy.ZoneDef")!, "All")!.GetValue(null)!;
        return Enumerable.Range(0, all.Length).First(i => all.GetValue(i)!.GetType().GetProperty("Kind")!.GetValue(all.GetValue(i))!.ToString() == kind);
    }

    /// <summary>A hand resting on that part of somebody's skin.</summary>
    private static object Hand(nint on, string area) {
        var cloud = Headless.New("SkinCloud");
        ((IList)Headless.Field(cloud.GetType(), "Vertices")!.GetValue(cloud)!).Add(Headless.New("SkinVertex", ("Area", Enum.Parse(Headless.Kind("TouchArea")!, area)), ("Index", 0)));
        return Headless.New("HandHold", ("Side", 0), ("Actor", on), ("Zone", Zone("Skin")), ("ClickedCloud", cloud), ("ClickedVertex", 0));
    }

    private static void Hears(string words) {
        using var message = JsonDocument.Parse("{\"t\":\"state\",\"d\":{\"v\":1,\"h\":[]" + words + "}}");
        h.Call("ReceiveState", PalUid, (nint)0, message.RootElement);
    }

    /// <summary>A pair whose hand is on you there, and wants to squeeze so hard.</summary>
    private static void Start(float squeeze = 1) {
        Headless.Around(Me, Pal);
        h = Headless.Start();
        h["syncUid"] = MyUid;
        h["RpPassOut"] = true;
        Hears("");
        Headless.Set(Remote, "Owner", Pal.Address);
        Wants(squeeze);
    }
    private static void Wants(float squeeze, float lift = 0, string more = "") => Hears($",\"thr\":{{\"to\":\"{Headless.MyIdent()}\",\"b\":0,\"sq\":{squeeze.ToString(CultureInfo.InvariantCulture)},\"lf\":{lift.ToString(CultureInfo.InvariantCulture)}}}{more}");
    private static void Frame(float seconds = Dt) {
        for(var t = 0f; t < seconds - 1e-4f; t += Dt) {
            h["lastDt"] = Dt;
            h.Call("chokes.Update");
        }
    }

    private static void Asked() {
        Start();
        Frame(2);
        Check("not asked yet: nothing's squeezed, and you are asked", !OnYou && Left == 1 && Asking == PalUid && Said() == "", $"{OnYou} {Left} [{Asking}] {Said()}");
        Rule("Once");
        Frame(2);
        Check("a yes for this once: it goes, and they're told", OnYou && Left < 1 && Asking == "" && Said().StartsWith($",\"chk\":[\"{PalUid}\"],\"brt\":", StringComparison.Ordinal), $"{OnYou} {Left} [{Asking}] {Said()}");
        var had = Left;
        h.Call("chokes.GetFree");
        Frame(1);
        Check("enough: it's over at once, a refusal is said, nothing's asked again", !OnYou && Left > had && Asking == "" && Said().Contains($"\"chn\":[\"{PalUid}\"]") && !Said().Contains("chk"), $"{OnYou} {Left} [{Asking}] {Said()}");
        Start();
        h["SyncPairs"] = new[] { Headless.New("SyncPair", ("Uid", PalUid), ("ChokeOk", true)) };
        Frame(1);
        Check("ticked: without a question", OnYou && Asking == "");
        h.Call("chokes.GetFree");
        Frame();
        Check("...and enough counts then too", !OnYou);
        Start();
        h["ShowNsfwOptions"] = false;
        Frame(1);
        Check("the 18+ options out of sight: a no without a question", !OnYou && Asking == "" && Said() == $",\"chn\":[\"{PalUid}\"]", $"{OnYou} [{Asking}] {Said()}");
        Start();
        h["SyncPairs"] = new[] { Headless.New("SyncPair", ("Uid", PalUid), ("ChokeOk", true)) };
        h["ShowNsfwOptions"] = false;
        Frame(1);
        Check("...but whoever's ticked is still allowed, and enough is still enough", OnYou);
        h.Call("chokes.GetFree");
        Frame();
        Check("......the way out with them out of sight too", !OnYou);
        foreach(var tick in new[] { "DpsOk", "LewdOk", "TouchOk" }) {
            Start();
            h["SyncPairs"] = new[] { Headless.New("SyncPair", ("Uid", PalUid), (tick, true)) };
            Frame();
            Check($"{tick} is no yes to it", !OnYou && Asking == PalUid);
        }
        Start(0);
        Rule("Once");
        Frame(2);
        Check("only held, not squeezed: on, and no breath's gone", OnYou && Left == 1, $"{OnYou} {Left}");
        Wants(0, 1);
        Frame(2);
        Check("...but hung by it: some is", Left < .99f, $"{Left}");
        Start();
        Hears(""); Headless.Set(Remote, "Wanted", Older(.8f));
        Rule("Once");
        Frame(1);
        Check("a version before this one, squeezing with a hand that rests there: that too", OnYou && Left < 1);
        // ---- struggling
        Start(.5f);
        Rule("Once");
        Frame(1);
        h.Call("chokes.Struggle");
        Frame();
        Check("a pull: it's seen, and told", Said().Contains("\"chf\":0.3") && OnYou, Said());
        for(var i = 0; i < 40 && OnYou; i++) { h.Call("chokes.Struggle"); Frame(.1f); }
        Check("pulled often enough: free, and they let go", !OnYou && Said().Contains($"\"chn\":[\"{PalUid}\"]"), Said());
        Frame(1);
        var still = Rules.GetType().GetMethod("ToldNo", Headless.Any)!;
        for(var t = 0; t < 25 && (bool)still.Invoke(Rules, [PalUid])!; t++) System.Threading.Thread.Sleep(100);
        Check("...but that's no refusal: a moment later they may again", !(bool)still.Invoke(Rules, [PalUid])!);
    }
    private static Array Older(float squeeze) {
        var wanted = Array.CreateInstance(Headless.Kind("WantedHold")!, 2);
        wanted.SetValue(Headless.New("WantedHold", ("To", Headless.MyIdent()), ("Zone", Zone("Skin")), ("Squeeze", squeeze)), 0);
        return wanted;
    }

    private static string Stage => h.Get("passedOut.sleepy") is var s ? s!.GetType().GetProperty("Now", Headless.Any)!.GetValue(s)!.ToString()! : "";
    private static void Down() {
        foreach(var wanted in new[] { true, false }) {
            Start();
            h["RpPassOut"] = wanted;
            Rule("Once");
            var t = 0f;
            for(; t < 40 && Stage == "Awake"; t += Dt) { Frame(); h.Call("passedOut.Update"); }
            if(!wanted) { Check("passing out not wanted: never, out of breath or not", Stage == "Awake" && Left == 0, $"{Stage} {Left}"); continue; }
            Check("no breath left: down", Stage == "Going" && MathF.Abs(t - 25) < 1, $"{Stage} after {t:0.0} s");
            Frame();
            var sleepy = h.Get("passedOut.sleepy")!;
            var left = (float)sleepy.GetType().GetProperty("Left", Headless.Any)!.GetValue(sleepy)!;
            Check("...for some twenty seconds, not the minute of a bottle too many", left is > 18 and <= 20, $"{left:0.0} s");
            Check("...and nobody squeezes somebody who's out", !OnYou && Left > 0, $"{OnYou} {Left}");
        }
        h.Call("chokes.Clear");
        Check("turned off: all of it back, nobody's yes left", Left == 1 && !OnYou && Said() == "", Said());
    }

    // ---------------------------------------------------------------- your hand on a pair

    private static string Whose => h.Call("chokes.get_Yours") is { } y ? y.ToString()! : "";
    private static void Told() {
        Start(0); Hears("");
        _ = new Figure(Me, new(0, 0, 0)); _ = new Figure(Pal, new(0, 0, 1), yaw: 180);
        object? Take(bool two = false, bool left = true) => h.Call("chokes.Take", Pal.Address, two, left);
        h["ShowNsfwOptions"] = false;
        Check("the 18+ options out of sight: none is begun", Take() is false && Said() == "");
        h["ShowNsfwOptions"] = true;
        Check("taken: told at once, and they're asked", Take() is true && Said().Contains("\"thr\":{\"to\":\"") && Said().Contains("\"b\":0") && Whose.Contains("Waits = True"), Said() + Whose);
        h.Call("chokes.Squeeze", .6f); h.Call("chokes.Lift", .5f); h.Call("chokes.Change", true, false);
        Frame(1);
        Check("how, as it changes", Said().Contains("\"b\":2") && Said().Contains("\"sq\":0.6,\"lf\":0.5"), Said());
        Check("they haven't said yes: nothing's to be seen of it", ((IDictionary)h.Get("chokes.shows")!).Count == 0);
        Hears($",\"chk\":[\"{MyUid}\"],\"brt\":0.4");
        Frame(2);
        Check("they have: it is, and their breath's seen", ((IDictionary)h.Get("chokes.shows")!).Count == 1 && MathF.Abs((float)SaysOf("breath")! - .4f) < .01f && Whose.Contains("Waits = False"), Whose);
        Hears($",\"chn\":[\"{MyUid}\"]");
        Frame(1);
        Check("a no: let go of", Whose == "" && !Said().Contains("thr"), Said());
        Check("...and not again while it lasts", Take() is false);
        foreach(var bad in new[] { "\"brt\":-5", "\"brt\":1e30", "\"brt\":\"x\"", "\"chk\":5,\"chn\":{}", "\"chk\":[1,null,\"\",{}]", "\"thr\":5", "\"thr\":{\"to\":7}", "\"thr\":{\"to\":\"\"}" }) {
            Hears("," + bad);
            Check($"nonsense is taken for nothing: {bad}", (float)SaysOf("breath")! is >= 0 and <= 1 && ((ICollection)Enumerable.ToList(((IEnumerable)SaysOf("takes")!).Cast<string>())).Count == 0 && Remote is { } && !Said().Contains("chk"));
        }
        Hears("");
        Take();
        Hears($",\"chk\":[\"{MyUid}\"],\"rpo\":[2,1,0,10,0.2]");
        h.Call("passedOut.Update");
        Frame();
        Check("they're out: over, and not on again by itself as they wake", Whose == "", Whose);
        h.Call("chokes.LetGo");
    }

    // ---------------------------------------------------------------- the bodies

    /// <summary>A pair has you by the throat, and it's posed for eight seconds. The game poses you both anew in only some of the frames, and something after us moves
    /// bones each frame (our own jiggle, Customize+).</summary>
    private static unsafe (Vector3[][] Seen, bool Posed) Held(Func<int, bool> anew, bool nudged, float lift = 0) {
        Start(.5f);
        Rule("Once");
        var rig = Path.Combine(Headless.Meta("Here"), "..", "ArmReach", "rig.txt");
        Figure mine = new(Me, new(0, 0, 0), yaw: 0, rig: rig), its = new(Pal, new(0, 0, .8f), yaw: 180, rig: rig);
        Wants(.5f, lift);
        var poser = h.Call("chokes.get_Poser")!;
        var (pose, drawn) = (poser.GetType().GetMethod("Pose", Headless.Any, [])!.CreateDelegate<Action>(poser), poser.GetType().GetMethod("Drawn", Headless.Any)!.CreateDelegate<Action>(poser));
        string[] bones = ["j_kosi", "j_sebo_c", "j_kubi", "j_kao", "j_te_l", "j_te_r"];
        var (seen, still) = (new List<Vector3[]>(), mine.At("j_te_l"));
        var posed = false;
        for(var i = 0; i < 480; i++) {
            h["renderFrame"] = i + 1;
            if(anew(i)) { mine.Stand(); its.Stand(); }
            h["lastDt"] = 1 / 60f;
            h.Call("chokes.Update");
            pose();
            posed |= Vector3.Distance(still, mine.At("j_te_l")) > .1f;
            seen.Add([.. bones.Select(mine.At), .. bones.Select(its.At)]);
            if(nudged) foreach(var who in new[] { mine, its }) for(var b = 0; b < who.Pose->ModelPose.Length; b++) who.Pose->ModelPose.Data[b].Translation.Y -= .004f + .003f * MathF.Sin(i * 1.7f + b);
            drawn();
        }
        return ([.. seen], posed);
    }

    private static void Bodies() {
        foreach(var lift in new[] { 0f, 1f }) {
            var (calm, posed) = Held(_ => true, false, lift);
            Check($"held{(lift > 0 ? " and lifted" : "")}: their arms go up to it", posed);
            static float Jump(Vector3[][] of) { var most = 0f; for(var i = 120; i < of.Length; i++) for(var b = 0; b < of[i].Length; b++) most = MathF.Max(most, Vector3.Distance(of[i][b], of[i - 1][b])); return most; }
            static float Off(Vector3[][] a, Vector3[][] b) => a.Zip(b, (x, y) => x.Zip(y, Vector3.Distance).Max()).Max();
            Check("...and nothing shakes: no bone jumps from one frame to the next", Jump(calm) < .004f, $"{Jump(calm) * 1000:0.0} mm");
            var (again, _) = Held(i => i % 3 == 0, true, lift);
            Check("the game poses them in some frames only, and others change them after us: the same, to the millimetre", Off(calm, again) < .001f, $"{Off(calm, again) * 1000:0.0} mm");
        }
    }

    private static void Every() {
        Start();
        Rule("Once");
        var update = Chokes.GetType().GetMethod("Update", Headless.Any)!.CreateDelegate<Action>(Chokes);
        h["lastDt"] = 1e-5f;
        for(var i = 0; i < 50; i++) update();
        long from = GC.GetAllocatedBytesForCurrentThread(), made = StandIn.Bytes;
        for(var i = 0; i < 100; i++) update();
        var leaves = (GC.GetAllocatedBytesForCurrentThread() - from - (StandIn.Bytes - made)) / 100;
        Check("every frame: nothing for the garbage collector", leaves == 0, $"{leaves} bytes a frame");
    }
}
