using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Dalamud.Game.ClientState.Objects.SubKinds;

namespace GrabbySlappy.Tests;

// Tickled: how the laughing comes and goes (source/Giggles.cs), where it can be done (source/Ticklish.cs), who may (source/HandYes.cs), what's told and heard
// of it, and what's seen (source/Laughing.cs). The built GrabbySlappy.dll outside the game (tests/Contracts/Headless.cs).
//   dotnet run            today's Debug build
internal static class Program {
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
        Level();
        Spots();
        Fingers();
        Face();
        Asked();
        Told();
        Every();
        Console.WriteLine(failed == 0 ? "all ok" : $"{failed} failed");
        return failed == 0 ? 0 : 1;
    }

    private static void Check(string what, bool ok, string saw = "") {
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}{(ok || saw == "" ? "" : $": {saw}")}");
        if(!ok) failed++;
    }

    // ---------------------------------------------------------------- by itself

    private static void Level() {
        static (Action<float, float> Step, Func<float> Level) One() {
            var it = Headless.New("Giggles");
            return (it.GetType().GetMethod("Step", Headless.Any)!.CreateDelegate<Action<float, float>>(it), () => (float)it.GetType().GetProperty("Level", Headless.Any)!.GetValue(it)!);
        }
        var (go, now) = One();
        for(var t = 0f; t < .5f; t += Dt) go(Dt, 1);
        Check("the first giggle's there at once", now() is > .2f and < .35f, $"{now():0.00}");
        for(var t = .5f; t < 20; t += Dt) go(Dt, 1);
        Check("helpless after some twenty seconds", now() > .95f, $"{now():0.00}");
        for(var t = 0f; t < 5.2f; t += Dt) go(Dt, 0);
        Check("calm again within five", now() == 0, $"{now():0.00}");
        (go, now) = One();
        for(var t = 0f; t < 600; t += Dt) go(Dt, .2f);
        Check("a light hand never gets anybody all the way", MathF.Abs(now() - .4f) < .01f, $"{now():0.00}");
        go(Dt, float.NaN); go(float.NaN, 1); go(Dt, float.PositiveInfinity);
        Check("a number that's none changes nothing", MathF.Abs(now() - .4f) < .01f, $"{now()}");
    }

    private static void Spots() {
        bool Is(string area, string kind, float sideways) => (bool)(Hand(1, area, kind, sideways) is var it ? it.GetType().GetProperty("OnTicklish", Headless.Any)!.GetValue(it) : null)!;
        foreach(var (what, yes, area, kind, sideways) in new[] {
            ("a foot", true, "Feet", "Skin", 0f), ("the belly", true, "None", "Belly", 0f), ("a side", true, "None", "Body", .8f), ("a hip", true, "Hips", "Body", -.7f),
            ("the middle of the chest", false, "None", "Body", .1f), ("the back", false, "Back", "Body", 0f), ("the throat", false, "Throat", "Skin", .8f), ("an arm", false, "None", "Skin", .8f),
        }) Check($"{what}: {(yes ? "" : "not ")}ticklish", Is(area, kind, sideways) == yes);
    }

    private static MethodInfo Of(string type, string method) => Headless.Kind(type)!.GetMethod(method, Headless.Any)!;

    private static void Fingers() {
        var lift = Of("Ticklish", "Lift").CreateDelegate<Func<float, int, int, double, float>>();
        float most = 0, least = 1, fast = 0;
        for(var i = 0; i < 2000; i++) for(var finger = 0; finger < 5; finger++) {
            var t = 7200 + i * .01;
            var now = lift(1, finger, i % 2, t);
            (most, least) = (MathF.Max(most, now), MathF.Min(least, now));
            fast = MathF.Max(fast, MathF.Abs(lift(1, finger, i % 2, t + 1 / 60.0) - now));
        }
        Check("the fingers lift off and come down, never into the skin", least is >= 0 and < .02f && most is > .3f and < .5f, $"{least} {most}");
        Check("...without a jump", fast < .06f, $"{fast} of a curl a frame");
        Check("a hand that doesn't tickle: still", lift(0, 2, 0, 7200.1) == 0);
    }

    private static void Face() {
        var mouth = Of("Laughing", "Mouth").CreateDelegate<Func<double, uint, float, float>>();
        float most = 0, least = 1, fast = 0;
        for(var i = 0; i < 6000; i++) {
            var t = 7200 + i / 60.0;
            var now = mouth(t, 77, 1);
            (most, least) = (MathF.Max(most, now), MathF.Min(least, now));
            fast = MathF.Max(fast, MathF.Abs(mouth(t + 1 / 60.0, 77, 1) - now));
        }
        Check("the mouth laughs: open and shut, within what it opens", least < .05f && most is > .6f and <= .95f, $"{least} {most}");
        Check("...without a jump", fast < .3f, $"{fast} a frame");
        var expression = Headless.Kind("SignExpression")!;
        object Face(object from, float much) => Of("Laughing", "Face").Invoke(null, [from, 7200.0, 77u, much])!;
        float Get(object of, string what) => (float)expression.GetProperty(what)!.GetValue(of)!;
        var plain = Activator.CreateInstance(expression)!;
        Check("helpless: a laughing face", Get(Face(plain, 1), "Weight") == 1 && Get(Face(plain, 1), "Smile") > .9f);
        var busy = Activator.CreateInstance(expression)!;
        Headless.Set(busy, "Weight", 1f);
        Check("a mouth that's busy with something stays with that", Get(Face(busy, 1), "Smile") == 0);
    }

    // ---------------------------------------------------------------- a pair's hand on you

    private static object Remote => ((IDictionary)h.Get("remotes")!)[PalUid]!;
    private static object Tickles => h.Get("handDeeds.Tickles")!;
    private static float Gone => (float)Tickles.GetType().GetProperty("Ring", Headless.Any)!.GetValue(Tickles)!;
    private static bool OnYou => (bool)Tickles.GetType().GetProperty("OnYou", Headless.Any)!.GetValue(Tickles)!;
    private static string Asking => (string)Headless.Field(Tickles.GetType(), "asking")!.GetValue(Tickles)!;
    private static object Rules => Headless.Field(h.Its("consents").GetType(), "Tickle")!.GetValue(h.Its("consents"))!;
    private static void Rule(string what) => Rules.GetType().GetMethod(what, Headless.Any)!.Invoke(Rules, [PalUid]);
    private static object? SaysOf(string what) => Headless.PairValue(Remote, "Tickle") is { } its ? Of(its, what) ?? Of(Of(its, "Hands")!, what) : null;
    private static object? Of(object it, string what) => Headless.Field(it.GetType(), what)?.GetValue(it);
    private static string Said() {
        var text = new StringBuilder();
        Tickles.GetType().GetMethod("State", Headless.Any)!.Invoke(Tickles, [text]);
        return text.ToString();
    }

    private static int Zone(string kind) {
        var all = (Array)Headless.Field(Headless.Dll.GetType("GrabbySlappy.ZoneDef")!, "All")!.GetValue(null)!;
        return Enumerable.Range(0, all.Length).First(i => all.GetValue(i)!.GetType().GetProperty("Kind")!.GetValue(all.GetValue(i))!.ToString() == kind);
    }

    /// <summary>A hand resting on that part of somebody's skin.</summary>
    private static object Hand(nint on, string area, string kind = "Skin", float sideways = 0) {
        var cloud = Headless.New("SkinCloud");
        ((IList)Headless.Field(cloud.GetType(), "Vertices")!.GetValue(cloud)!).Add(Headless.New("SkinVertex", ("Area", Enum.Parse(Headless.Kind("TouchArea")!, area)), ("Kind", Enum.Parse(Headless.Kind("ZoneKind")!, kind)), ("RestNormal", new Vector3(sideways, 0, 1 - sideways)), ("Index", 0)));
        return Headless.New("HandHold", ("Side", 0), ("Actor", on), ("Zone", Zone("Skin")), ("ClickedCloud", cloud), ("ClickedVertex", 0));
    }

    private static void Hears(string words) {
        using var message = JsonDocument.Parse("{\"t\":\"state\",\"d\":{\"v\":1,\"h\":[]" + words + "}}");
        h.Call("ReceiveState", PalUid, (nint)0, message.RootElement);
    }

    /// <summary>A pair whose hand is on you there, and wants to tickle so hard.</summary>
    private static void Start(float hard = 1, string area = "Feet") {
        Headless.Around(Me, Pal);
        h = Headless.Start();
        h["syncUid"] = MyUid;
        Hears("");
        Headless.Set(Remote, "Owner", Pal.Address);
        Headless.HandItems(Remote).SetValue(Hand(Me.Address, area), 0);
        Wants(hard);
    }
    private static void Wants(float hard) {
        var wanted = Array.CreateInstance(Headless.Kind("WantedHold")!, 2);
        wanted.SetValue(Headless.New("WantedHold", ("To", Headless.MyIdent()), ("Zone", Zone("Skin")), ("Tickle", hard)), 0);
        Headless.Set(Remote, "Wanted", wanted);
    }
    private static void Frame(float seconds = Dt) {
        for(var t = 0f; t < seconds - 1e-4f; t += Dt) {
            h["lastDt"] = Dt;
            h.Call("handDeeds.Tickles.Update");
        }
    }

    private static void Asked() {
        Start();
        Frame(2);
        Check("not asked yet: nobody laughs, and you are asked", !OnYou && Gone == 0 && Asking == PalUid && Said() == "", $"{OnYou} {Gone} [{Asking}] {Said()}");
        Rule("Once");
        Frame(2);
        Check("a yes for this once: it goes, and they're told", OnYou && Gone > .2f && Asking == "" && Said().StartsWith($",\"tka\":[\"{PalUid}\"],\"tkl\":", StringComparison.Ordinal), $"{OnYou} {Gone} [{Asking}] {Said()}");
        h["lastDt"] = Dt;
        for(var i = 0; i < 60; i++) h.Call("tipsiness.Update");
        Check("...and it shows on you", Shows() > .1f, $"{Shows()}");
        var had = Gone;
        h.Call("handDeeds.Tickles.GetFree");
        Frame(1);
        Check("enough: it's over at once, a refusal is said, nothing's asked again", !OnYou && Gone < had && Asking == "" && Said().Contains($"\"tkn\":[\"{PalUid}\"]") && !Said().Contains("tka"), $"{OnYou} {Gone} [{Asking}] {Said()}");
        Start();
        h["SyncPairs"] = new[] { Headless.New("SyncPair", ("Uid", PalUid), ("TickleOk", true)) };
        Frame(1);
        Check("ticked: without a question", OnYou && Asking == "");
        h.Call("handDeeds.Tickles.GetFree");
        Frame();
        Check("...and enough counts then too", !OnYou);
        Start();
        h["ShowNsfwOptions"] = false;
        Frame(1);
        Check("the 18+ options out of sight: asked as ever, it's none of those", !OnYou && Asking == PalUid && Said() == "");
        foreach(var tick in new[] { "DpsOk", "LewdOk", "TouchOk", "ChokeOk" }) {
            Start();
            h["SyncPairs"] = new[] { Headless.New("SyncPair", ("Uid", PalUid), (tick, true)) };
            Frame();
            Check($"{tick} is no yes to it", !OnYou && Asking == PalUid);
        }
        Start(area: "Throat");
        Rule("Once");
        Frame(1);
        Check("a hand where nobody's ticklish: nothing", !OnYou && Asking == "" && Gone == 0);
        Start(0);
        Frame(1);
        Check("one that only rests there: nothing's asked", !OnYou && Asking == "");
        Start();
        Rule("Once");
        Frame(3);
        h.Call("handDeeds.Clear");
        Check("turned off: calm at once, nobody's yes left", Gone == 0 && !OnYou && Said() == "", Said());
    }

    private static float Shows(nint who = 0) {
        var people = (IDictionary)h.Get("tipsiness.people")!;
        return people[who == 0 ? Me.Address : who] is { } level ? (float)level.GetType().GetProperty("Laughs", Headless.Any)!.GetValue(level)! : 0;
    }

    // ---------------------------------------------------------------- your hand on a pair

    private static void Told() {
        Start(0);
        var mine = Hand(Pal.Address, "None", "Body", .8f);
        Headless.Set(mine, "Tickle", .6f);
        h.Put(Headless.OwnHands, mine);
        float Shown() => (float)Headless.HandValue(mine, "TickleShown")!;
        float Want() => (float)Headless.HandValue(mine, "Tickle")!;
        Frame(1);
        Check("they haven't said yes: your fingers lie still", Shown() == 0 && Want() == .6f, $"{Shown()} {Want()}");
        Hears($",\"tka\":[\"{MyUid}\"],\"tkl\":0.6");
        Frame(2);
        Check("they have: they go, and how far gone they are is seen", MathF.Abs(Shown() - .6f) < 1e-3f && MathF.Abs((float)SaysOf("Laughs")! - .6f) < .01f, $"{Shown()} {SaysOf("Laughs")}");
        for(var i = 0; i < 60; i++) h.Call("tipsiness.Update");
        Check("...on them too", Shows(Pal.Address) > .1f, $"{Shows(Pal.Address)}");
        Hears($",\"tkn\":[\"{MyUid}\"]");
        Frame(3);
        Check("a no: still again and let go of, and they calm down", Shown() == 0 && Want() == 0 && (float)SaysOf("Laughs")! == 0, $"{Shown()} {SaysOf("Laughs")}");
        foreach(var bad in new[] { "\"tkl\":-5", "\"tkl\":1e30", "\"tkl\":\"x\"", "\"tka\":5,\"tkn\":{}", "\"tka\":[1,null,\"\",{}]" }) {
            Hears("," + bad);
            Check($"nonsense is taken for nothing: {bad}", (float)SaysOf("laughs")! is >= 0 and <= 1 && ((IEnumerable)SaysOf("takes")!).Cast<string>().Count() == 0);
        }
    }

    private static void Every() {
        Start();
        Rule("Once");
        var update = Tickles.GetType().GetMethod("Update", Headless.Any)!.CreateDelegate<Action>(Tickles);
        h["lastDt"] = 1e-5f;
        for(var i = 0; i < 50; i++) update();
        long from = GC.GetAllocatedBytesForCurrentThread(), made = StandIn.Bytes;
        for(var i = 0; i < 100; i++) update();
        var leaves = (GC.GetAllocatedBytesForCurrentThread() - from - (StandIn.Bytes - made)) / 100;
        Check("every frame: nothing for the garbage collector", leaves == 0, $"{leaves} bytes a frame");
    }
}
