using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Dalamud.Game.ClientState.Objects.SubKinds;

namespace GrabbySlappy.Tests;

// Pinned by the hands: where the two go (source/PinnedHands.cs), by itself and as the arms are posed, who may (source/Pins.cs, AskedHands.cs, HandYes.cs),
// and what's told and heard of it. The built GrabbySlappy.dll outside the game (tests/Contracts/Headless.cs), on people made up in tests/Leaning/Figure.cs.
//   dotnet run            today's Debug build
internal static class Program {
    private const string PalUid = "TESTAPAL22", MyUid = "TESTASELF4";
    private const float Dt = 1 / 60f;
    private static int failed;
    private static Headless h = null!;
    private static string rig = "";
    private static readonly IPlayerCharacter Me = Headless.Someone("Testa Probe", 0, default), Pal = Headless.Someone("Proba Secunda", 2, new(0, 0, 1));

    private static int Main() {
        Headless.Load(Path.Combine(Headless.Meta("Here"), "..", "..", "source", "bin", "Debug", "GrabbySlappy.dll"));
        return Run();
    }

    // (Dalamud's own dlls are only found from there on)
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int Run() {
        Figure.Answers();
        rig = Path.Combine(Headless.Meta("Here"), "..", "ArmReach", "rig.txt");
        foreach(var (mine, theirs) in new[] { (1f, 1f), (1f, .75f), (.75f, 1f), (1.3f, 1f) }) Way(mine, theirs);
        Closer();
        foreach(var (mine, theirs) in new[] { (1f, 1f), (1.2f, 1f), (.85f, 1f) }) Posed(mine, theirs);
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
    private static void Begin() {
        Headless.Around(Me, Pal);
        h = Headless.Start();
        h["syncUid"] = MyUid;
        Headless.Kind("Presence")!.GetMethod("Begin", Headless.Any)!.Invoke(null, ["test"]);
    }

    // ---------------------------------------------------------------- where the hands go

    private static readonly MethodInfo FaceMeet = Headless.Kind("HandInHand")!.GetMethod("FaceMeet", Headless.Any)!, Raise = Headless.Kind("PinnedHands")!.GetMethod("Raise", Headless.Any)!;

    private static (Vector3 Palm, Vector3 Fingers, Vector3? Elbow) Hand(nint who, int side, nint other, bool held, float high) {
        object?[] face = [who, side, other, 1 - side, null, null, null, null, null];
        if(!(bool)FaceMeet.Invoke(null, face)!) throw new Exception("they don't meet");
        object?[] raise = [high, held, who, side, other, 1 - side, null, face[5], face[7], null];
        Raise.Invoke(null, raise);
        return ((Vector3)raise[7]!, (Vector3)raise[8]!, (Vector3?)raise[9]);
    }

    /// <summary>You hold their hands, they face you, and up they go: step by step.</summary>
    private static void Way(float mine, float theirs) {
        var name = $"{mine:0.00} pins {theirs:0.00}";
        Begin();
        var apart = .34f * MathF.Max(mine, theirs);
        Figure me = new(Me, new(3, 1, 2), mine, 30, rig: rig), pal = new(Pal, new Vector3(3, 1, 2) + Vector3.Transform(new(0, 0, apart), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 6)), theirs, 210, rig: rig);
        me.Stand(); pal.Stand();
        float far = 0, near = 1, step = 0, turn = 0, drop = 0, reach = 0, start = 0;
        var before = new Vector3[2]; var way = new Vector3[2];
        Vector3 beside = default, over = default;
        for(var i = 0; i <= 200; i++) {
            for(var side = 0; side < 2; side++) {
                var high = i / 200f;
                var a = Hand(Me.Address, side, Pal.Address, false, high);
                var b = Hand(Pal.Address, 1 - side, Me.Address, true, high);
                far = MathF.Max(far, Vector3.Distance(a.Palm, b.Palm)); near = MathF.Min(near, Vector3.Distance(a.Palm, b.Palm));
                float Of(Figure who, int s, Vector3 palm) { var x = s == 0 ? "l" : "r"; return Vector3.Distance(who.At($"j_ude_a_{x}"), palm) / (Vector3.Distance(who.At($"j_ude_a_{x}"), who.At($"j_ude_b_{x}")) + Vector3.Distance(who.At($"j_ude_b_{x}"), who.At($"j_te_{x}"))); }
                reach = MathF.Max(reach, MathF.Max(Of(me, side, a.Palm), Of(pal, 1 - side, b.Palm)));
                if(i == 0) start = MathF.Max(start, Vector3.Distance(a.Palm, Hand(Me.Address, side, Pal.Address, false, 1e-4f).Palm));
                else {
                    step = MathF.Max(step, Vector3.Distance(a.Palm, before[side]));
                    turn = MathF.Max(turn, MathF.Acos(Math.Clamp(Vector3.Dot(a.Fingers, way[side]), -1, 1)) * 180 / MathF.PI);
                    drop = MathF.Max(drop, before[side].Y - a.Palm.Y);
                }
                (before[side], way[side]) = (a.Palm, a.Fingers);
                if(i == 100 && side == 0) beside = b.Palm;
                if(i == 200 && side == 0) over = b.Palm;
            }
        }
        var head = pal.At("j_kao");
        Check($"{name}: palm on palm all the way", near > .01f && far < .06f, $"{near * 100:0.0} to {far * 100:0.0} cm");
        Check($"{name}: within both arms' reach", reach < 1.06f, $"{reach:0.00} of an arm");
        Check($"{name}: from where both hands are held, without a jump", start < .001f && step < .03f && turn < 4, $"{start * 1000:0.0} mm, {step * 100:0.0} cm and {turn:0.0} deg a step");
        Check($"{name}: up, never down", drop < .002f, $"{drop * 100:0.0} cm down");
        Check($"{name}: fingers up in the end", way[0].Y > .9f && way[1].Y > .9f);
        Check($"{name}: beside the head halfway, {(mine >= theirs ? "over it" : "higher")} in the end", MathF.Abs(beside.Y - head.Y) < .25f * theirs && over.Y > (mine >= theirs ? head.Y + .08f : beside.Y), $"head {head.Y:0.00}, {beside.Y:0.00}, {over.Y:0.00}");
        Check($"{name}: clear of the head", Horizontal(beside - head) > .12f * theirs, $"{Horizontal(beside - head) * 100:0} cm");
    }
    private static float Horizontal(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);

    private static void Closer() {
        var apart = Headless.Kind("PinnedHands")!.GetMethod("Apart", Headless.Any)!.CreateDelegate<Func<float, float, float, float, float>>();
        Check("not pinned: as far apart as ever", apart(.6f, 0, .46f, .46f) == .6f);
        Check("pinned: closer, not inside each other", apart(.6f, 1, .46f, .46f) is > .28f and < .4f, $"{apart(.6f, 1, .46f, .46f)}");
        Check("closer already: they stay", apart(.3f, 1, .46f, .46f) == .3f);
    }

    /// <summary>Through the plugin: your two hands, and their arms that come along.</summary>
    private static void Posed(float mine, float theirs) {
        var name = $"posed, {mine:0.00} pins {theirs:0.00}";
        Begin();
        Figure me = new(Me, default, mine, 0, rig: rig), pal = new(Pal, new(0, 0, .34f * MathF.Max(mine, theirs)), theirs, 180, rig: rig);
        h.Call("armsAhead.PreparePlacedArms");
        foreach(var who in new[] { Me.Address, Pal.Address }) h.Call("armsAhead.PrepareArmContact", who);   // (these holds are given straight to the poser)
        object[] holds = [Both(0, Pal.Address), Both(1, Pal.Address)];
        h.Put(Headless.OwnHands, holds);
        Hears($",\"pna\":[\"{MyUid}\"]");
        Headless.Set(Remote, "Owner", Pal.Address);
        float fast = 0, off = 0; var was = new Vector3[4];
        List<nint> followed = [];
        for(var i = 0; i < 420; i++) {
            if(i == 90) foreach(var hold in holds) Headless.Set(hold, "Pin", 1f);
            if(i == 300) foreach(var hold in holds) Headless.Set(hold, "Pin", 0f);
            me.Stand(); pal.Stand();
            Headless.Kind("Presence")!.GetMethod("Begin", Headless.Any)!.Invoke(null, ["test"]);
            h.Call("BoneUpdate");
            h["lastDt"] = h["lastDtReal"] = Dt;
            h.Call("handDeeds.Pins.Update");
            h.Call("holds.UpdatePartners", h.Call("holds.get_ActingNow"), h.Get("remotes"));
            h["inBoneUpdate"] = true;
            h.Call("handPoser.ApplyHandSet", Me.Address, h.Call("holds.get_Own"), true, followed, false, false, false);
            h.Call("handPoser.ApplyHandSet", Pal.Address, ((IDictionary)h.Get("holds.partners")!)[Pal.Address]!, false, followed, false, false, false);
            h["inBoneUpdate"] = false;
            Vector3[] now = [me.At("j_te_l"), me.At("j_te_r"), pal.At("j_te_l"), pal.At("j_te_r")];
            if(i > 80) for(var k = 0; k < 4; k++) fast = MathF.Max(fast, Vector3.Distance(now[k], was[k]) / Dt);
            was = now;
            if(i > 80) off = MathF.Max(off, MathF.Max(Vector3.Distance(me.At("j_naka_a_l"), pal.At("j_naka_a_r")), Vector3.Distance(me.At("j_naka_a_r"), pal.At("j_naka_a_l"))));
            var head = pal.At("j_kao");
            if(i == 89) Check($"{name}: both hands held, between the two", now.All(w => w.Y < head.Y - .15f * theirs));
            if(i == 299) {
                Check($"{name}: up, their wrists by or over the head", now[2].Y > head.Y - .03f && now[3].Y > head.Y - .03f, $"head {head.Y:0.00}, {now[2].Y:0.00} {now[3].Y:0.00}");
                Check($"{name}: their elbows out to the sides, not through the head", pal.At("j_ude_b_l").X < head.X - .1f * theirs && pal.At("j_ude_b_r").X > head.X + .1f * theirs, $"{pal.At("j_ude_b_l").X:0.00} {pal.At("j_ude_b_r").X:0.00}");
                Check($"{name}: my elbows not behind me", me.At("j_ude_b_l").Z > -.12f && me.At("j_ude_b_r").Z > -.12f, $"{me.At("j_ude_b_l").Z:0.00}");
            }
            if(i == 419) Check($"{name}: let down again to where they were", now.All(w => w.Y < head.Y - .15f * theirs));
        }
        Check($"{name}: their hands in mine all the way", off < .13f, $"{off * 100:0.0} cm from knuckle to knuckle");
        Check($"{name}: nothing jumps", fast < 3.5f, $"{fast:0.0} m/s");
    }

    // ---------------------------------------------------------------- a pair's hands on yours

    private static object Remote => ((IDictionary)h.Get("remotes")!)[PalUid]!;
    private static object Pins => h.Get("handDeeds.Pins")!;
    private static float High => (float)Pins.GetType().GetProperty("Ring", Headless.Any)!.GetValue(Pins)!;
    private static bool OnYou => (bool)Pins.GetType().GetProperty("OnYou", Headless.Any)!.GetValue(Pins)!;
    private static string Asking => (string)Headless.Field(Pins.GetType(), "asking")!.GetValue(Pins)!;
    private static object Rules => Headless.Field(h.Its("consents").GetType(), "Pin")!.GetValue(h.Its("consents"))!;
    private static void Rule(string what) => Rules.GetType().GetMethod(what, Headless.Any)!.Invoke(Rules, [PalUid]);
    private static string Said() {
        var text = new StringBuilder();
        Pins.GetType().GetMethod("State", Headless.Any)!.Invoke(Pins, [text]);
        return text.ToString();
    }
    private static void Hears(string words) {
        using var message = JsonDocument.Parse("{\"t\":\"state\",\"d\":{\"v\":1,\"h\":[]" + words + "}}");
        h.Call("ReceiveState", PalUid, (nint)0, message.RootElement);
    }
    private static int HandZone(int side) => (int)Headless.Kind("ZoneDef")!.GetMethod("HandZone", Headless.Any)!.Invoke(null, [side])!;
    private static object Both(int side, nint of, float pin = 0) => Headless.New("HandHold", ("Side", side), ("Actor", of), ("Zone", HandZone(1 - side)), ("Weight", 1f), ("Pin", pin));
    private static float Shown(object hold) => (float)Headless.HandValue(hold, "PinShown")!;
    private static object Theirs(int side) => Headless.HandItems(Remote).GetValue(side)!;

    /// <summary>A pair who holds your hands, both or one, and wants them so high.</summary>
    private static void Start(float pin = 1, bool both = true) {
        Begin();
        Hears("");
        Headless.Set(Remote, "Owner", Pal.Address);
        var wanted = Array.CreateInstance(Headless.Kind("WantedHold")!, 2);
        for(var side = 0; side < (both ? 2 : 1); side++) {
            Headless.HandItems(Remote).SetValue(Both(side, Me.Address), side);
            wanted.SetValue(Headless.New("WantedHold", ("To", Headless.MyIdent()), ("Zone", HandZone(1 - side)), ("Pin", pin)), side);
        }
        Headless.Set(Remote, "Wanted", wanted);
    }
    private static void Frame(float seconds = Dt) {
        for(var t = 0f; t < seconds - 1e-4f; t += Dt) {
            h["lastDt"] = Dt;
            h.Call("handDeeds.Pins.Update");
        }
    }

    private static void Asked() {
        Start();
        Frame(1);
        Check("not asked yet: held as ever, and you are asked", !OnYou && High == 0 && Shown(Theirs(0)) == 0 && Asking == PalUid && Said() == "", $"{OnYou} {High} [{Asking}] {Said()}");
        Rule("Once");
        Frame(1);
        Check("a yes for this once: up they go, both, and they're told", OnYou && High == 1 && Shown(Theirs(0)) == 1 && Shown(Theirs(1)) == 1 && Asking == "" && Said() == $",\"pna\":[\"{PalUid}\"]", $"{OnYou} {High} [{Asking}] {Said()}");
        h.Call("holds.UpdatePartners", h.Call("holds.get_ActingNow"), h.Get("remotes"));
        var set = ((IDictionary)h.Get("holds.partners")!)[Me.Address]!;
        var arms = (Array)Headless.Field(set.GetType(), "items")!.GetValue(set)!;
        Check("...your own arms with them", arms.Cast<object>().All(a => Shown(a) == 1));
        h.Call("handDeeds.Pins.GetFree");
        Frame(1);
        Check("enough: down again within a second, a refusal is said, nothing's asked again", !OnYou && High == 0 && Shown(Theirs(0)) == 0 && Asking == "" && Said() == $",\"pnn\":[\"{PalUid}\"]", $"{OnYou} {High} [{Asking}] {Said()}");
        Start();
        h["SyncPairs"] = new[] { Headless.New("SyncPair", ("Uid", PalUid), ("PinOk", true)) };
        Frame(1);
        Check("ticked: without a question", OnYou && Asking == "");
        h.Call("handDeeds.Pins.GetFree");
        Frame();
        Check("...and enough counts then too", !OnYou);
        foreach(var tick in new[] { "HandsOk", "CarryOk", "LewdOk", "TouchOk", "ChokeOk" }) {
            Start();
            h["SyncPairs"] = new[] { Headless.New("SyncPair", ("Uid", PalUid), (tick, true)) };
            Frame();
            Check($"{tick} is no yes to it", !OnYou && Asking == PalUid);
        }
        Start(both: false);
        Rule("Once");
        Frame(1);
        Check("only one hand held: nothing", !OnYou && Asking == "" && High == 0);
        Start();
        Rule("Once");
        h.Put(Headless.OwnHands, Both(0, Pal.Address), null);
        Frame(1);
        Check("you hold on to them in return: nobody pins anybody", !OnYou && High == 0);
        Start();
        Rule("Once");
        h.Put("holdPoses.myHoldPoses", Pal.Address, new object[] { 1, 5d });
        Frame(1);
        Check("held some other way, picked for it: that way", !OnYou && High == 0);
        Start(0);
        Frame(1);
        Check("both hands only held: nothing's asked", !OnYou && Asking == "");
        Start();
        Rule("Once");
        Frame(1);
        h.Call("handDeeds.Clear");
        Check("turned off: nobody's yes left", !OnYou && High == 0 && Said() == "", Said());
    }

    // ---------------------------------------------------------------- your hands on a pair's

    private static void Told() {
        Begin();
        Hears("");
        Headless.Set(Remote, "Owner", Pal.Address);
        object[] mine = [Both(0, Pal.Address, .6f), Both(1, Pal.Address, .6f)];
        h.Put(Headless.OwnHands, mine);
        bool All(Func<object, bool> so) => mine.All(so);
        Frame(1);
        Check("they haven't said yes: held as ever", All(m => Shown(m) == 0 && (float)Headless.HandValue(m, "Pin")! == .6f));
        Hears($",\"pna\":[\"{MyUid}\"]");
        Headless.Set(Remote, "Owner", Pal.Address);
        Frame(1);
        Check("they have: up, as high as you want", All(m => MathF.Abs(Shown(m) - .6f) < 1e-3f), $"{Shown(mine[0])}");
        Hears($",\"pnn\":[\"{MyUid}\"]");
        Headless.Set(Remote, "Owner", Pal.Address);
        Frame(1);
        Check("a no: down, and not up again by itself", All(m => Shown(m) == 0 && (float)Headless.HandValue(m, "Pin")! == 0));
        foreach(var bad in new[] { "\"pna\":5,\"pnn\":{}", "\"pna\":[1,null,\"\",{}]" }) {
            Hears("," + bad);
            foreach(var m in mine) Headless.Set(m, "Pin", 1f);
            Frame();
            Check($"nonsense is no yes: {bad}", All(m => Shown(m) == 0));
        }
    }

    private static void Every() {
        Start();
        Rule("Once");
        var update = Pins.GetType().GetMethod("Update", Headless.Any)!.CreateDelegate<Action>(Pins);
        h["lastDt"] = 1e-5f;
        for(var i = 0; i < 50; i++) update();
        long from = GC.GetAllocatedBytesForCurrentThread(), made = StandIn.Bytes;
        for(var i = 0; i < 100; i++) update();
        var leaves = (GC.GetAllocatedBytesForCurrentThread() - from - (StandIn.Bytes - made)) / 100;
        Check("every frame: nothing for the garbage collector", leaves == 0, $"{leaves} bytes a frame");
    }
}
