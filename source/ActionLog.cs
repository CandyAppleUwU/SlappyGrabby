using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace GrabbySlappy;

// Who did what to whom, for the support log (SupportLog.cs): once a frame the state everything else already keeps
// (hands, DPS, oral, kisses, carries, toys, hugs) is compared with the frame before, and only what changed is written.
// Yours, pairs' and GPose's alike. Instant things (a slap, a climax, a command) are logged where they happen.
public sealed partial class Plugin {
    private sealed class HoldSeen {
        public HandHold Hold = null!;
        public nint Actor;
        public string Part = "";   // (as said when grabbed: "their own penis", "X's skin (near ...)")
        public int Zone, Frame;
        public bool Releasing, Stroking, Away;
    }
    private readonly Dictionary<(nint Owner, int Side), HoldSeen> holdsSeen = new();
    private readonly List<(nint Owner, int Side)> holdsGone = new();
    private int actionFrame;
    // (last frame's: who, whom, what)
    private (nint From, nint On, int Which)[] dpsSeen = Array.Empty<(nint, nint, int)>();
    private (nint From, nint On, bool Lick)[] oralSeen = Array.Empty<(nint, nint, bool)>();
    private (nint Kisser, nint Target)[] kissesSeen = Array.Empty<(nint, nint)>();
    private (nint Carrier, nint Carried, int Kind)[] carrySeen = Array.Empty<(nint, nint, int)>();
    private (nint Actor, int Side, int Kind, bool Motion, nint Target)[] toysSeen = Array.Empty<(nint, int, int, bool, nint)>();
    private nint hugSeen;
    private bool playingSaid, gposeSeen;
    private uint zoneSeen;

    private static string SessionHeader(string what) =>
        $"Slappy & Grabby {typeof(Plugin).Assembly.GetName().Version} - {what} {DateTime.Now:yyyy-MM-dd HH:mm:ss} - game in {Client.ClientLanguage} - {Environment.OSVersion}";

    private void StartSupportLog() {
        SupportLog.Start(Interface.GetPluginConfigDirectory(), SessionHeader("loaded"), Client.IsLoggedIn);
        Client.Login += OnLoginLog;
    }

    private void StopSupportLog() {
        Client.Login -= OnLoginLog;
        SupportLog.Stop();
    }

    private void OnLoginLog() {
        SupportLog.LoggedIn(SessionHeader("logged in"));
        playingSaid = false;
    }

    private int exporting;

    /// <summary>(Settings, Diagnostics) The kept sessions in one file, its folder opened on it.</summary>
    internal void ExportSupportLog(string summary) {
        if(Interlocked.Exchange(ref exporting, 1) == 1) return;
        string header;
        try { header = $"Slappy & Grabby support log, saved {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{summary}\n{PerfSetup()}"; }
        catch(Exception ex) { header = $"Slappy & Grabby support log, saved {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{summary}\n(setup: {ex.Message})"; }
        // (off the game's thread: three sessions can be a lot to read and pack)
        Task.Run(() => {
            try {
                var path = SupportLog.Export(header);
                System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
            } catch(Exception ex) {
                Log.Error(ex, "[Log] export failed");
                _ = Framework.RunOnFrameworkThread(() => Chat.PrintError($"[Slappy & Grabby] couldn't save the log: {ex.Message}"));
            } finally { Volatile.Write(ref exporting, 0); }
        });
    }

    // /slappy mark <words>: a line to find a moment by later, on disk at once
    private void MarkLog(string note) {
        Log.Act("Mark", note.Length > 0 ? note : "-");
        SupportLog.Flush();
        Chat.Print("[Slappy & Grabby] marked in the log");
    }

    /// <summary>Someone as the log names them: "you" added for your own character.</summary>
    internal string LogName(nint who) => who == 0 ? "nobody" : IsYou(who) ? $"{ShownNameOf(who)} (you)" : ShownNameOf(who);

    private bool IsYou(nint who) => who != 0 && (who == Objects.LocalPlayer?.Address || who == SelfActor()?.Address);

    // "your" for you, "Name's" for anyone else
    private string Poss(nint who) => IsYou(who) ? "your" : $"{LogName(who)}'s";

    private static string ZoneLabel(int zone) => zone >= 0 && zone < ZoneDef.All.Length ? ZoneDef.All[zone].Name.ToLowerInvariant() : $"part {zone}";
    private static string HandName(int side) => side == 0 ? "left hand" : "right hand";

    private string PartName(HandHold hold) {
        var zone = ZoneLabel(hold.Zone);
        if(hold.ClickedCloud is { } cloud && hold.ClickedVertex >= 0 && hold.ClickedVertex < cloud.Vertices.Count) {
            var spot = cloud.Vertices[hold.ClickedVertex];
            if(spot.Area != TouchArea.None) zone += $" ({spot.Area.ToString().ToLowerInvariant()})";
            else if(spot.PartBone.Length > 0 && hold.Zone >= 0 && hold.Zone < ZoneDef.All.Length && ZoneDef.All[hold.Zone].Kind == ZoneKind.Skin) zone += $" (near {spot.PartBone})";
        }
        return zone;
    }

    private string Whose(nint doer, nint on) => on == doer ? "their own" : Poss(on);

    private string HoldText(nint owner, HandHold hold) {
        var who = LogName(owner);
        var whose = Whose(owner, hold.Actor);
        var hand = HandName(hold.Side);
        if(hold.Leash) return $"{who} holds {LogName(hold.Actor)} on a leash ({hand})";
        if(hold.TailDrag) return $"{who} drags {LogName(hold.Actor)} by the tail ({hand})";
        if(hold.Finger) return $"{who} fingers {whose} {(hold.FingerWhich == 1 ? "butthole" : "pussy")} ({hand})";
        if(hold.Pat) return $"{who} pats {whose} penis ({hand})";
        if(hold.Fondle) return $"{who} grabs {whose} breasts ({hand})";
        if(hold.Titjob) return $"{who} holds {whose} breast for a titjob ({hand})";
        return $"{who} grabs {whose} {PartName(hold)} ({hand})";
    }

    private void ActionLogTick() {
        actionFrame++;
        SupportLog.Detailed = LoggingOn;
        if(!playingSaid && Objects.LocalPlayer is { } player) { Log.Act("Session", $"playing as {LogName(player.Address)}"); playingSaid = true; }
        if(Client.TerritoryType != zoneSeen) { zoneSeen = Client.TerritoryType; Log.Act("Session", $"zone {zoneSeen}"); }
        if(Client.IsGPosing != gposeSeen) { gposeSeen = Client.IsGPosing; Log.Act("Session", gposeSeen ? "GPose entered" : "GPose left"); }
        // hands: yours, each pair's, GPose's
        var me = SelfActor()?.Address ?? 0;
        if(me != 0) for(var s = 0; s < 2; s++) SeeHold(me, s, handsOwn[s]);
        foreach(var remote in remotes.Values) if(remote.Owner != 0) for(var s = 0; s < 2; s++) SeeHold(remote.Owner, s, remote.Hands[s]);
        foreach(var (owner, set) in gposeHands) if(owner != me) for(var s = 0; s < set.Length && s < 2; s++) SeeHold(owner, s, set[s]);
        foreach(var (key, seen) in holdsSeen) if(seen.Frame != actionFrame) holdsGone.Add(key);
        if(holdsGone.Count > 0) {
            foreach(var key in holdsGone) {
                var seen = holdsSeen[key];
                if(!seen.Releasing) Log.Act("Grab", $"{LogName(key.Owner)} let go of {seen.Part} ({HandName(key.Side)})");
                holdsSeen.Remove(key);
            }
            holdsGone.Clear();
        }

        if(Diff(dpsNow, dpsSeen, static d => (d.From, d.On, d.Which)) is { } dps) {
            foreach(var d in dps) if(Array.IndexOf(dpsSeen, d) < 0) Log.Act("DPS", DpsText(d.From, d.On, d.Which, true));
            foreach(var d in dpsSeen) if(Array.IndexOf(dps, d) < 0) Log.Act("DPS", DpsText(d.From, d.On, d.Which, false));
            dpsSeen = dps;
        }
        if(Diff(oralNow, oralSeen, static o => (o.From, o.On, o.Lick)) is { } oral) {
            foreach(var o in oral) if(Array.IndexOf(oralSeen, o) < 0) Log.Act("Oral", $"started: {LogName(o.From)} -> {LogName(o.On)} ({(o.Lick ? "licking" : "sucking")})");
            foreach(var o in oralSeen) if(Array.IndexOf(oral, o) < 0) Log.Act("Oral", $"stopped: {LogName(o.From)} -> {LogName(o.On)} ({(o.Lick ? "licking" : "sucking")})");
            oralSeen = oral;
        }
        if(Diff(kissNow, kissesSeen, static k => (k.Kisser, k.Target)) is { } kisses) {
            foreach(var k in kisses) if(Array.IndexOf(kissesSeen, k) < 0) Log.Act("Kiss", $"{LogName(k.Kisser)} kisses {LogName(k.Target)}");
            foreach(var k in kissesSeen) if(Array.IndexOf(kisses, k) < 0) Log.Act("Kiss", $"{LogName(k.Kisser)} stopped kissing {LogName(k.Target)}");
            kissesSeen = kisses;
        }
        if(Diff(carryNow, carrySeen, static c => (c.Carrier, c.Carried, c.Kind)) is { } carries) {
            foreach(var c in carries) if(Array.IndexOf(carrySeen, c) < 0) Log.Act("Carry", $"{LogName(c.Carrier)} carries {LogName(c.Carried)} ({CarryKindName(c.Kind)})");
            foreach(var c in carrySeen) if(Array.IndexOf(carries, c) < 0) Log.Act("Carry", $"{LogName(c.Carrier)} put {LogName(c.Carried)} down");
            carrySeen = carries;
        }
        if(Diff(toyboxNow, toysSeen, static t => (t.Actor, t.Toy.Side, t.Toy.Kind, t.Toy.Motion, t.Toy.Target)) is { } toys) {
            foreach(var t in toys) if(Array.IndexOf(toysSeen, t) < 0) Log.Act("Toys", ToyText(t, true));
            foreach(var t in toysSeen) if(Array.IndexOf(toys, t) < 0 && !SameToy(toys, t)) Log.Act("Toys", ToyText(t, false));
            toysSeen = toys;
        }
        if(hugOn != hugSeen) {
            if(hugSeen != 0) Log.Act("Hug", $"{LogName(SelfActor()?.Address ?? 0)} let go of {LogName(hugSeen)}");
            if(hugOn != 0) Log.Act("Hug", $"{LogName(SelfActor()?.Address ?? 0)} hugs {LogName(hugOn)}");
            hugSeen = hugOn;
        }
    }

    private void SeeHold(nint owner, int side, HandHold? hold) {
        if(hold == null || hold.Test || hold.Slap) return;   // (slaps: logged when they land)
        var key = (owner, side);
        if(!holdsSeen.TryGetValue(key, out var seen) || !ReferenceEquals(seen.Hold, hold)) {
            if(seen != null && !seen.Releasing) Log.Act("Grab", $"{LogName(owner)} let go of {seen.Part} ({HandName(side)})");
            Log.Act("Grab", HoldText(owner, hold));
            holdsSeen[key] = seen = new HoldSeen { Hold = hold, Actor = hold.Actor, Part = $"{Whose(owner, hold.Actor)} {PartName(hold)}", Zone = hold.Zone, Releasing = hold.Releasing, Stroking = hold.Stroking, Away = hold.Away };
        } else {
            if(hold.Actor != seen.Actor || hold.Zone != seen.Zone) {
                seen.Part = $"{Whose(owner, hold.Actor)} {PartName(hold)}";
                Log.Act("Grab", $"{LogName(owner)} moved the {HandName(side)} to {seen.Part}");
            }
            if(hold.Stroking != seen.Stroking) Log.Act("Grab", $"{LogName(owner)} {(hold.Stroking ? "started" : "stopped")} stroking {seen.Part} ({HandName(side)})");
            if(hold.Away != seen.Away) Log.Act("Grab", $"{Poss(owner)} {HandName(side)} {(hold.Away ? "is out of reach" : "is back in reach")}");
            if(hold.Releasing && !seen.Releasing) Log.Act("Grab", $"{LogName(owner)} let go of {seen.Part} ({HandName(side)})");
            (seen.Actor, seen.Zone, seen.Releasing, seen.Stroking, seen.Away) = (hold.Actor, hold.Zone, hold.Releasing, hold.Stroking, hold.Away);
        }
        seen.Frame = actionFrame;
    }

    // (giver -> receiver, and the receiver's spot: Dps.cs)
    private string DpsText(nint from, nint on, int which, bool started) {
        var spot = DpsSpot(which);
        if(DpsAnal(from, on, which) && which != 1) spot += " on the butthole";
        return $"{(started ? "started" : "stopped")}: {LogName(from)} -> {Whose(from, on)} {spot}";
    }

    private static string DpsSpot(int which) => which >= 0 && which < DpsNames.Length ? DpsNames[which] : $"spot {which}";

    // this frame's list as keys - null when they're the same as last frame's (the lists are remade every frame: no
    // garbage unless something changed)
    private static K[]? Diff<T, K>(T[] now, K[] seen, Func<T, K> key) {
        var same = now.Length == seen.Length;
        for(var i = 0; same && i < now.Length; i++) same = EqualityComparer<K>.Default.Equals(seen[i], key(now[i]));
        if(same) return null;
        var next = new K[now.Length];
        for(var i = 0; i < now.Length; i++) next[i] = key(now[i]);
        return next;
    }

    // (the same toy still held, only moving or aimed elsewhere now)
    private static bool SameToy((nint Actor, int Side, int Kind, bool Motion, nint Target)[] toys, (nint Actor, int Side, int Kind, bool Motion, nint Target) t) {
        foreach(var n in toys) if(n.Actor == t.Actor && n.Side == t.Side && n.Kind == t.Kind) return true;
        return false;
    }

    private sealed partial class OptionsWindow {
        private float[]? settingsSeen;
        private static float ActionWidth => 7.5f * Em;

        // what the Diagnostics button used to copy: version, sync, Auto-Pair, integrations
        private string Summary(Settings c) {
            var state = SyncState(c);
            UpdateOverview(c, state == "Connected");
            return Diagnostics(state, c.AutoPair, integrations);
        }

        // (Diagnostics page) a button in the row itself: nothing opens under it
        private bool RowAction(Option o, Settings c, float width) {
            var now = ImGui.GetTime();
            // (the folder opening on the new file is the feedback; a failure goes to chat)
            if(o.Id == "SaveLog") {
                if(ToolButton("Open folder", FontAwesomeIcon.FolderOpen, width, PageColour(o.Page))) plugin.ExportSupportLog(Summary(c));
            } else if(o.Id == "CopySummary") {
                var copied = now < copiedUntil;
                if(ToolButton(copied ? "Copied" : "Copy", copied ? FontAwesomeIcon.Check : FontAwesomeIcon.Copy, width,
                    copied ? PageColour(Page.Walking) : PageColour(o.Page))) {
                    ImGui.SetClipboardText(Summary(c));
                    copiedUntil = now + 1.6;
                }
            }
            return false;
        }

        // the settings changed since last looked at, by title: before -> after
        private void LogSettingChanges() {
            var c = plugin.mainConfig;
            var now = new float[Catalog.Length];
            for(var i = 0; i < Catalog.Length; i++) now[i] = Catalog[i].Read is { } read ? read(c) : float.NaN;
            if(settingsSeen != null)
                for(var i = 0; i < now.Length; i++)
                    if(!now[i].Equals(settingsSeen[i])) Log.Act("Settings", $"{Catalog[i].Page} / {Catalog[i].Title}: {Shown(Catalog[i], settingsSeen[i])} -> {Shown(Catalog[i], now[i])}");
            settingsSeen = now;
        }

        private static string Shown(Option o, float v) => o.Kind == Control.Toggle ? (v != 0 ? "on" : "off") : v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string CarryKindName(int kind) => kind >= 0 && kind < CarryData.Names.Length ? CarryData.Names[kind] : $"kind {kind}";

    private string ToyText((nint Actor, int Side, int Kind, bool Motion, nint Target) t, bool started) {
        var toy = t.Kind >= 0 && t.Kind < ToyKinds ? Toys[t.Kind].Name : $"toy {t.Kind}";
        var use = t.Target != 0 ? $" on {LogName(t.Target)}" : string.Empty;
        var motion = t.Motion ? ", moving" : string.Empty;
        return $"{LogName(t.Actor)} {(started ? "holds" : "put down")} the \"{toy}\" toy{use} ({HandName(t.Side)}{motion})";
    }
}
