using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace GrabbySlappy;

// Every session's log on disk: logs/session-*.log, the newest 3. A session is a plugin load or a log-in. Lines wait in
// memory and go to disk every few seconds (errors at once) off the game's thread, the Windows user name taken out of paths.
// Detailed (the dev switch) adds the Trace tier and gives a bigger budget, a bigger file and a faster flush.
internal static class SupportLog {
    internal enum Tier { Trace, Debug, Info, Warn, Error }
    private static readonly string[] TierNames = { "Trace", "Debug", "Info", "Warn", "Error" };

    private const int Keep = 3;
    private const long ZipPast = 8L << 20;     // exports bigger than this go out zipped
    private const int ErrorsPerSecond = 20;    // Warn + Error; past it: counted, not written
    private const int OnceMost = 1000;
    private const long FoldMs = 10_000;        // the same line again within this of writing it: counted (then written again, with its time)
    private static int FlushMs => detailed ? 1000 : 5000;
    private static long FileCap => detailed ? 32L << 20 : 8L << 20;   // past it: errors and exceptions only
    private static long StopAt => FileCap + (4L << 20);                // past it: nothing
    private static int LinesPerSecond => detailed ? 1000 : 200;        // below Warn; past it: counted, not written
    private static readonly UTF8Encoding Utf8 = new(false);

    private static readonly object gate = new(), fileGate = new();
    private static readonly StringBuilder pending = new();
    private static readonly HashSet<string> once = new();
    private static string? folder;
    private static FileStream? stream;   // (held open: another game client on this PC can't delete it)
    private static Regex? userName;
    private static Timer? timer;
    private static long written;
    private static volatile bool capped, full, detailed;
    private static bool loggedIn;
    // repeat folding and the budgets (under gate)
    private static (Tier Tier, string? Module, string? Text, string? Why) last;
    private static int repeats, secondLines, secondErrors, dropped;
    private static long second, lastAt;

    internal static string? Folder => folder;

    internal static bool Detailed {
        get => detailed;
        set {
            if(detailed == value) return;
            detailed = value;
            try { timer?.Change(FlushMs, FlushMs); } catch(ObjectDisposedException) { }
        }
    }

    internal static void Start(string configFolder, string header, bool alreadyLoggedIn) {
        folder = Path.Combine(configFolder, "logs");
        userName = UserNamePattern();
        loggedIn = alreadyLoggedIn;
        NewSession(header);
        timer = new Timer(_ => Flush(), null, FlushMs, FlushMs);
    }

    internal static void Stop() {
        timer?.Dispose();
        timer = null;
        lock(fileGate) {
            try { FlushLocked(); } catch(Exception) { }
            Close();
        }
        folder = null;
    }

    // a relog starts a new file; the first log-in after a load stays in the load's file
    internal static void LoggedIn(string header) {
        if(loggedIn) NewSession(header);
        loggedIn = true;
    }

    internal static void Write(Tier tier, string text, Exception? ex = null) {
        if(folder == null || full || tier == Tier.Trace && !detailed) return;
        var (module, body) = Split(text);
        var why = ex == null ? null : $"{ex.GetType().FullName}: {ex.Message}";
        var ms = Environment.TickCount64;
        lock(gate) {
            if(capped && tier < Tier.Warn) return;
            // (the line before again soon after, an exception's too: counted, not written)
            if(last.Text == body && last.Tier == tier && last.Module == module && last.Why == why && ms - lastAt < FoldMs) { repeats++; return; }
            if(ms / 1000 != second) { EndRepeats(); NoteDropped(); second = ms / 1000; secondLines = secondErrors = 0; }
            if(tier >= Tier.Warn ? ++secondErrors > ErrorsPerSecond : ++secondLines > LinesPerSecond) { dropped++; return; }
            EndRepeats();
            last = (tier, module, body, why);
            lastAt = ms;
            pending.Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append(" [").Append(TierNames[(int)tier]).Append("][").Append(module).Append("] ");
            Indented(body);
            if(ex != null) { pending.Append("    "); Indented(ex.ToString()); }
        }
        if(tier == Tier.Error) try { timer?.Change(0, FlushMs); } catch(ObjectDisposedException) { }
    }

    // the first time a text comes up this session; later ones dropped
    internal static void WriteOnce(Tier tier, string text) {
        lock(gate) if(once.Count >= OnceMost || !once.Add(text)) return;
        Write(tier, text);
    }

    internal static void Flush() {
        try {
            lock(fileGate) FlushLocked();
        } catch(Exception) { }   // (a timer thread: a throw here would take the game down)
    }

    /// <summary>The kept sessions in one file, oldest first, next to them. Returns its path.</summary>
    internal static string Export(string header) {
        string logs;
        string[] sessions;
        lock(fileGate) {
            FlushLocked();
            logs = folder ?? throw new InvalidOperationException("logging isn't running");
            sessions = Sessions();
        }
        // (the reading and packing outside the lock: logging goes on meanwhile)
        var text = new StringBuilder(header).Append('\n');
        foreach(var path in sessions.Reverse()) {
            text.Append("\n===== ").Append(Path.GetFileName(path)).Append(" =====\n");
            try {
                using var read = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(read, Utf8);
                text.Append(reader.ReadToEnd());
            } catch(IOException ex) { text.Append("(couldn't be read: ").Append(ex.GetType().Name).Append(")\n"); }
        }
        foreach(var old in Directory.GetFiles(logs, "SlappyGrabby-log-*")) try { File.Delete(old); } catch(Exception) { }
        var name = $"SlappyGrabby-log-{DateTime.Now:yyyy-MM-dd_HH-mm}";
        var bytes = Utf8.GetBytes(Scrub(text.ToString()));   // (files from older versions weren't)
        if(bytes.Length <= ZipPast) {
            var plain = Path.Combine(logs, name + ".txt");
            File.WriteAllBytes(plain, bytes);
            return plain;
        }
        var zipped = Path.Combine(logs, name + ".zip");
        using(var zip = ZipFile.Open(zipped, ZipArchiveMode.Create))
        using(var entry = zip.CreateEntry(name + ".txt", CompressionLevel.Optimal).Open())
            entry.Write(bytes);
        return zipped;
    }

    private static void NewSession(string header) {
        lock(fileGate) {
            try { FlushLocked(); } catch(Exception) { }
            Close();
            lock(gate) { last = default; repeats = 0; once.Clear(); }
            var logs = folder;
            if(logs == null) return;
            try {
                Directory.CreateDirectory(logs);
                var path = Path.Combine(logs, $"session-{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}.log");
                stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                written = 0;
                capped = full = false;
                Append(stream, Scrub(header) + "\n");
                stream.Flush();
                foreach(var old in Sessions().Skip(Keep)) try { File.Delete(old); } catch(Exception) { }   // (one still open stays)
            } catch(Exception) { }   // (no file: lines are dropped at the next flush)
        }
    }

    // newest first (the names sort by time)
    private static string[] Sessions() => folder == null || !Directory.Exists(folder) ? Array.Empty<string>()
        : Directory.GetFiles(folder, "session-*.log").OrderByDescending(f => f, StringComparer.Ordinal).ToArray();

    private static void FlushLocked() {
        string chunk;
        lock(gate) {
            EndRepeats();
            NoteDropped();
            chunk = pending.ToString();
            pending.Clear();
        }
        if(stream is not { } to) return;
        if(chunk.Length > 0) Append(to, Scrub(chunk));
        // (every flush, lines or not: turning Detailed on lifts the cap again)
        var over = written > FileCap;
        if(over && !capped) Notice(to, "this session's log is full, only errors and exceptions from here");
        capped = over;
        var stop = written > StopAt;
        if(stop && !full) Notice(to, "this session's log is full, nothing more from here");
        full = stop;
        to.Flush();
    }

    // (a line's repeats aren't counted on past one of these)
    private static void Notice(FileStream to, string text) {
        lock(gate) { last = default; repeats = 0; }
        Append(to, $"{DateTime.Now:HH:mm:ss.fff} [Warn][Log] {text}\n");
    }

    // (a write that failed stays buffered and throws again on Dispose: the file is let go either way)
    private static void Close() {
        try { stream?.Dispose(); } catch(Exception) { }
        stream = null;
    }

    private static void Append(FileStream to, string text) {
        var bytes = Utf8.GetBytes(text);
        to.Write(bytes);
        written += bytes.Length;
    }

    // the user name in a path ("\Users\name\", "/home/name/", any case), as Windows, Wine and Linux write it
    private static Regex? UserNamePattern() {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\', '/');
        var names = new[] { Environment.UserName, Path.GetFileName(profile) }.Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase).Select(Regex.Escape).ToArray();
        return names.Length == 0 ? null
            : new Regex($@"(?<=[\\/](?:users|home)[\\/])(?:{string.Join("|", names)})(?=[\\/])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    internal static string Scrub(string text) => userName?.Replace(text, "you") ?? text;

    // "[module] text" -> module, text
    private static (string Module, string Text) Split(string text) {
        if(text.Length > 2 && text[0] == '[') {
            var end = text.IndexOf(']', 1);
            if(end > 1 && end <= 40) return (text[1..end], text.Length > end + 1 && text[end + 1] == ' ' ? text[(end + 2)..] : text[(end + 1)..]);
        }
        return ("General", text);
    }

    private static void Indented(string text) {
        if(text.Contains('\n')) pending.Append(text.TrimEnd().Replace("\r", string.Empty).Replace("\n", "\n    "));
        else pending.Append(text);
        pending.Append('\n');
    }

    // (the line itself stays the one to count on, across flushes too, for FoldMs after it was written)
    private static void EndRepeats() {
        if(repeats > 0) pending.Append("    (same line ").Append(repeats).Append(repeats == 1 ? " more time)\n" : " more times)\n");
        repeats = 0;
    }

    private static void NoteDropped() {
        if(dropped == 0) return;
        pending.Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append(" [Debug][Log] ").Append(dropped).Append(" lines skipped (too many in a second)\n");
        dropped = 0;
        last = default;   // (repeats after it would read as the note's)
    }
}
