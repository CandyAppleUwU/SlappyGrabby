using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;

namespace SlappyProps;

// The props' models, one file a prop.
//   dotnet run -c Release --project tools/PropPieces -- split <RpProps.zip, .pack or folder> props source/Props [release]
//       a piece for each prop that's new or different, and the list, catalog.json and smoke.r8 that come with the plugin
//   dotnet run -c Release --project tools/PropPieces -- join props source/Props <RpProps.zip>
//       back into one zip, to work on
//   dotnet run -c Release --project tools/PropPieces -- tidy props <list> [list...]
//       the pieces none of these lists has: away (the release keeps them, for whoever has an older version)
//   dotnet run -c Release --project tools/PropPieces -- check props source/Props
//       every piece on the list is there, and is what the list says
internal static class Program {
    private static int Main(string[] args) {
        try {
            switch(args) {
                case ["split", var from, var pieces, var beside, .. var more]: Split(from, pieces, beside, more.FirstOrDefault() ?? "props"); return 0;
                case ["join", var pieces, var beside, var to]: Join(pieces, beside, to); return 0;
                case ["tidy", var pieces, .. var lists] when lists.Length > 0: Tidy(pieces, lists); return 0;
                case ["check", var pieces, var beside]: return Check(pieces, beside);
                default: Console.Error.WriteLine("split, join, tidy or check: see tools/PropPieces/Program.cs"); return 2;
            }
        } catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException) { Console.Error.WriteLine(ex.Message); return 1; }
    }

    private static void Split(string from, string pieces, string beside, string release) {
        var all = Read(from);
        Directory.CreateDirectory(pieces);
        Directory.CreateDirectory(beside);
        var list = new List<PropListed>();
        int made = 0; long bytes = 0;
        foreach(var prop in all.Where(f => f.Key.StartsWith("assets/", StringComparison.Ordinal)).GroupBy(f => f.Key.Split('/')[1]).OrderBy(g => g.Key, StringComparer.Ordinal)) {
            var id = PropPiece.Id(prop.Select(f => (f.Key, (Func<Stream>)(() => new MemoryStream(f.Value)))));
            var file = Path.Combine(pieces, $"{prop.Key}_{id}.prop");
            // (there already: as it is. Packed again it may come out different, and the one in the release stays the one it is)
            if(!File.Exists(file)) {
                var from_ = Stopwatch.StartNew();
                File.WriteAllBytes(file, Pack(prop));
                made++; bytes += new FileInfo(file).Length;
                Console.WriteLine($"  {Path.GetFileName(file)}  {new FileInfo(file).Length / 1048576.0:0.00} MB, {from_.Elapsed.TotalSeconds:0.0} s");
            }
            list.Add(Listed(file, prop.Key, id, prop.Sum(f => (long)f.Value.Length)));
        }
        var text = new PropList(release, list).Text();
        File.WriteAllText(Path.Combine(beside, "props.list"), text);
        File.WriteAllBytes(Path.Combine(beside, "catalog.json"), all["catalog.json"]);
        File.WriteAllBytes(Path.Combine(beside, "smoke.r8"), all["smoke/atlas.r8"]);
        Console.WriteLine($"{list.Count} props, {list.Sum(p => p.Size) / 1048576.0:0.0} MB. New or different: {made}, {bytes / 1048576.0:0.0} MB");
    }

    // (one piece: a pack as before, of that prop's files alone)
    private static byte[] Pack(IEnumerable<KeyValuePair<string, byte[]>> files) {
        using var zipped = new MemoryStream();
        using(var zip = new ZipArchive(zipped, ZipArchiveMode.Create, true))
            foreach(var (name, bytes) in files) { using var to = zip.CreateEntry(name, CompressionLevel.NoCompression).Open(); to.Write(bytes); }
        using var read = new ZipArchive(zipped, ZipArchiveMode.Read);
        var packed = new MemoryStream();
        PackedProps.Write(read, packed, 11, Math.Max(1, Environment.ProcessorCount / 2));
        return packed.ToArray();
    }

    private static PropListed Listed(string file, string type, string id, long loose) =>
        new(type, id, new FileInfo(file).Length, loose, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant());

    private static void Join(string pieces, string beside, string to) {
        var list = PropList.Read(File.ReadAllText(Path.Combine(beside, "props.list")));
        using var zip = new ZipArchive(File.Create(to), ZipArchiveMode.Create);
        void Put(string name, byte[] bytes) { var entry = zip.CreateEntry(name, CompressionLevel.Optimal); entry.LastWriteTime = new(2020, 1, 1, 0, 0, 0, default); using var into = entry.Open(); into.Write(bytes); }
        Put("catalog.json", File.ReadAllBytes(Path.Combine(beside, "catalog.json")));
        Put("smoke/atlas.r8", File.ReadAllBytes(Path.Combine(beside, "smoke.r8")));
        foreach(var one in list.All) foreach(var (name, bytes) in Read(Path.Combine(pieces, one.File)).OrderBy(f => f.Key, StringComparer.Ordinal)) Put(name, bytes);
        Console.WriteLine($"{list.All.Count} props in {to}");
    }

    private static void Tidy(string pieces, string[] lists) {
        var wanted = lists.SelectMany(l => PropList.Read(File.ReadAllText(l)).All).Select(p => p.File).ToHashSet();
        foreach(var file in Directory.GetFiles(pieces, "*.prop")) if(!wanted.Contains(Path.GetFileName(file))) { File.Delete(file); Console.WriteLine($"  away: {Path.GetFileName(file)}"); }
    }

    private static int Check(string pieces, string beside) {
        var wrong = 0;
        foreach(var one in PropList.Read(File.ReadAllText(Path.Combine(beside, "props.list"))).All) {
            var file = Path.Combine(pieces, one.File);
            var why = !File.Exists(file) ? "missing" : Listed(file, one.Type, one.Id, one.Loose) != one ? "isn't the one on the list" :
                PropPiece.Id(Read(file).Select(f => (f.Key, (Func<Stream>)(() => new MemoryStream(f.Value))))) != one.Id ? "has other files in it" : null;
            if(why == null) continue;
            wrong++; Console.WriteLine($"  {one.File}: {why}");
        }
        Console.WriteLine(wrong == 0 ? "all there" : $"{wrong} wrong");
        return wrong == 0 ? 0 : 1;
    }

    private static Dictionary<string, byte[]> Read(string from) {
        var all = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if(Directory.Exists(from)) { Folder(from); return all; }
        using var file = File.OpenRead(from);
        if(PackedProps.Is(file)) {
            var loose = Directory.CreateTempSubdirectory("slappy-pieces-").FullName;
            try { PackedProps.Unpack(file, loose); Folder(loose); } finally { Directory.Delete(loose, true); }
            return all;
        }
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        foreach(var entry in zip.Entries) {
            if(entry.FullName.EndsWith('/')) continue;
            using var one = entry.Open(); var bytes = new MemoryStream(); one.CopyTo(bytes);
            all[entry.FullName.Replace('\\', '/')] = bytes.ToArray();
        }
        return all;
        void Folder(string root) { foreach(var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) all[Path.GetRelativePath(root, f).Replace('\\', '/')] = File.ReadAllBytes(f); }
    }
}
