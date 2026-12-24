using System.Numerics;
using Ape;
using static MadeFiles;

namespace GrabbySlappy {
    // (what's cut out of ShotHits.cs, for the checks)
    public sealed partial class Plugin {
        internal static HitSurface? Surface(BodyMeasures body, HitSurface? hits) => ShotSurface(body, hits);
        internal static bool Takes(BodyMeasures body, HitPart part) => ShotTakes(body, part);
    }
}

namespace GrabbySlappy.Tests {
    // Cum landing on someone with a file that can't be read into their measured surface: a body in the format from before Dawntrail
    // isn't in it, and what flew at the belly went straight through - on the face it stayed. Made-up models, read by the real
    // readers: APE's (the surface) and Slappy's own (its skin points). No game needed.
    internal static class Program {
        private const string Top = "c0801e0001_top.mdl", Legs = "c0801e0001_dwn.mdl", Face = "c0801f0001_fac.mdl";
        private const float Reach = 0.014f, Step = 0.04f;   // (a drop's, and how far it gets in a frame)
        private const uint Old = 0x01000005;
        private static readonly (string File, string Material, string Bone, Vector3 At, float Half)[] Pieces = {
            (Top, "/mt_c0801b0001_a.mtrl", "j_sebo_a", new(0, 1.1f, 0), 0.12f), (Legs, "/mt_c0801e0001_dwn_a.mtrl", "j_kosi", new(0, 0.8f, 0), 0.12f),
            (Face, "/mt_c0801f0001_fac_a.mtrl", "j_kao", new(0, 1.6f, 0), 0.1f) };
        private static readonly SkeletonInput Skeleton = new(["n_root", "j_kosi", "j_sebo_a", "j_kao"], [-1, 0, 0, 0], [
            At(0), At(0.8f), At(1.1f), At(1.6f)]);
        private static int failed;

        private static BoneTransform At(float y) => new(new(0, y, 0), Quaternion.Identity, Vector3.One);

        private static void Check(string what, bool ok, string saw = "") {
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}{(saw.Length > 0 ? ": " + saw : "")}");
            if(!ok) failed++;
        }

        /// <summary>Someone in these three pieces: which of them are in the old format, gone, or hidden by another piece.</summary>
        private sealed class Someone {
            public readonly BodyMeasures Body;
            public readonly HitSurface? Made;                                // (the surface as APE makes it)
            private readonly List<(Vector3 At, Vector3 Normal)> points = new();   // (Slappy's skin points)
            private readonly PosedHits posed = new();

            public Someone(string[]? old = null, string[]? gone = null, string[]? hidden = null) {
                var files = Pieces.ToDictionary(p => p.File, p => {
                    var file = Model([], Box(p.Material, p.At, p.Half, p.Bone));
                    return old?.Contains(p.File) == true ? InOldFormat(file) : file;
                });
                var input = new CharacterInput(801, [Skeleton], [.. Pieces.Select(p => new ModelInput(p.File, p.File, Hidden: hidden?.Contains(p.File) == true))]);
                var reader = new BodyReader(f => gone?.Contains(f) == true ? null : files.GetValueOrDefault(f));
                Body = reader.Measure(input);
                Made = HitSurface.From(reader.Read(input));
                foreach(var (name, file) in files)
                    if(gone?.Contains(name) != true && hidden?.Contains(name) != true)
                        foreach(var mesh in MdlReader.Read(file).Meshes) points.AddRange(mesh.Vertices.Select(v => (v.Position, v.Normal)));
            }

            public bool Measured => Plugin.Surface(Body, Made) != null;

            /// <summary>Where a drop lands on its way, looked at frame by frame. Null: it goes on through.</summary>
            public Vector3? Lands(Vector3 from, Vector3 to) => Lands(from, to, Plugin.Surface(Body, Made));

            public Vector3? Lands(Vector3 from, Vector3 to, HitSurface? surface) {
                var way = Vector3.Normalize(to - from);
                if(surface != null) posed.Set(surface, Array.ConvertAll(Body.Bones, b => b.Reference));
                var take = surface?.Where(part => Plugin.Takes(Body, part));
                for(var gone = 0f; gone < Vector3.Distance(from, to); gone += Step) {
                    var (a, b) = (from + way * gone, from + way * (gone + Step));
                    if(surface != null) { if(posed.Hit(a, b, Reach, take, out var met)) return met.At; }
                    else if(ByPoints(a, b) is { } at) return at;
                }
                return null;
            }

            /// <summary>By the skin points, as ShotHitSkin does it: the one nearest the way, near enough, not from its inside.</summary>
            private Vector3? ByPoints(Vector3 a, Vector3 b) {
                var ab = b - a;
                var best = Reach;
                Vector3? found = null;
                foreach(var (at, normal) in points) {
                    if(Vector3.Dot(normal, ab) > 0.2f * ab.Length()) continue;
                    var far = Vector3.Distance(at, a + ab * Math.Clamp(Vector3.Dot(at - a, ab) / ab.LengthSquared(), 0f, 1f));
                    if(far <= best) (best, found) = (far, at);
                }
                return found;
            }
        }

        /// <summary>A closed box round a place, a point about every centimetre.</summary>
        private static Mesh Box(string material, Vector3 at, float half, string bone) {
            const int cells = 20;
            var (positions, normals, triangles) = (new List<Vector3>(), new List<Vector3>(), new List<int>());
            foreach(var n in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ }) {
                var u = MathF.Abs(n.X) > 0.5f ? Vector3.UnitY : Vector3.UnitX;
                var v = Vector3.Cross(n, u);
                int first = positions.Count, row = cells + 1;
                for(var i = 0; i < row * row; i++) {
                    positions.Add(at + (n + u * (i % row * 2f / cells - 1) + v * (i / row * 2f / cells - 1)) * half);
                    normals.Add(n);
                    if(i % row < cells && i / row < cells) triangles.AddRange([first + i, first + i + 1, first + i + row + 1, first + i, first + i + row + 1, first + i + row]);
                }
            }
            return new(material, [.. positions], [.. normals], [.. Enumerable.Repeat(new[] { (bone, (byte)255) }, positions.Count)], [new([.. triangles])]);
        }

        /// <summary>A made model (no shapes in it) in the format from before Dawntrail: its bone table is 64 places and how many are used.</summary>
        private static byte[] InOldFormat(byte[] file) {
            var data = BitConverter.ToInt32(file, 16);
            var bones = 1;                                    // (each of these pieces hangs on one: a table of one, and a place left empty)
            var table = data - 4 - 2 * (bones + (bones & 1));
            var old = new byte[64 * 2 + 4];
            old[64 * 2] = (byte)bones;
            byte[] made = [.. file[..table], .. old, .. file[data..]];
            var more = made.Length - file.Length;
            BitConverter.TryWriteBytes(made, Old);
            BitConverter.TryWriteBytes(made.AsSpan(16), data + more);
            BitConverter.TryWriteBytes(made.AsSpan(28), BitConverter.ToInt32(file, 28) + more);
            return made;
        }

        private static Vector3? At(Someone who, float y) => who.Lands(new(0.013f, y, 0.6f), new(0.013f, y, -0.6f));
        private static string Say(Vector3? at) => at is { } p ? $"{p.Z * 100:F1} cm in front" : "straight through";
        private static bool Front(Vector3? at, float half) => at is { } p && MathF.Abs(p.Z - half) < 0.002f;

        private static int Main() {
            var now = new Someone();
            Check("all of it readable: landed on as measured", now.Measured && now.Body.Whole);
            Check("... on the belly, the legs and the face", Front(At(now, 1.1f), 0.12f) && Front(At(now, 0.8f), 0.12f) && Front(At(now, 1.6f), 0.1f), $"{Say(At(now, 1.1f))}, {Say(At(now, 0.8f))}, {Say(At(now, 1.6f))}");

            var body = new Someone(old: [Top]);
            Check("a body from before Dawntrail: APE says it couldn't read it", !body.Body.Whole && body.Body.Problems.Any(p => p.Contains(Top)), string.Join(" ", body.Body.Problems));
            var (belly, face) = (body.Lands(new(0.013f, 1.1f, 0.6f), new(0.013f, 1.1f, -0.6f), body.Made), body.Lands(new(0.013f, 1.6f, 0.6f), new(0.013f, 1.6f, -0.6f), body.Made));
            Check("... its surface alone has no belly, but a face (what was reported)", body.Made != null && belly == null && Front(face, 0.1f), $"belly {Say(belly)}, face {Say(face)}");
            Check("... so cum lands by the skin points: on the belly too", !body.Measured && Front(At(body, 1.1f), 0.12f), Say(At(body, 1.1f)));
            Check("... and still on the legs and the face", Front(At(body, 0.8f), 0.12f) && Front(At(body, 1.6f), 0.1f), $"{Say(At(body, 0.8f))}, {Say(At(body, 1.6f))}");

            var legs = new Someone(old: [Legs]);
            Check("clothes from before Dawntrail: landed on", Front(At(legs, 0.8f), 0.12f) && Front(At(legs, 1.1f), 0.12f), $"{Say(At(legs, 0.8f))}, belly {Say(At(legs, 1.1f))}");
            var all = new Someone(old: [Top, Legs, Face]);
            Check("nothing but old files: landed on", Front(At(all, 1.1f), 0.12f) && Front(At(all, 0.8f), 0.12f) && Front(At(all, 1.6f), 0.1f));
            var hidden = new Someone(old: [Legs], hidden: [Legs]);
            Check("an old file that's hidden by another piece doesn't matter: still as measured", hidden.Measured && Front(At(hidden, 1.1f), 0.12f));
            var missing = new Someone(gone: [Legs]);
            Check("a file that's gone for a moment: the rest landed on all the same", !missing.Measured && Front(At(missing, 1.1f), 0.12f) && Front(At(missing, 1.6f), 0.1f));
            Check("no surface made yet: none", Plugin.Surface(now.Body, null) == null);

            // (from all round, at everything: with the old body it has to land wherever it does with the new one, and about there)
            var dice = new Random(7);
            int shots = 0, landed = 0, both = 0;
            var worst = 0f;
            for(var i = 0; i < 3000; i++) {
                var piece = Pieces[dice.Next(3)];
                Vector3 Within(float most) => new Vector3(dice.NextSingle() - 0.5f, dice.NextSingle() - 0.5f, dice.NextSingle() - 0.5f) * (2 * most);
                var to = piece.At + Within(piece.Half * 0.7f);
                var turn = dice.NextSingle() * MathF.Tau;
                var from = piece.At + new Vector3(MathF.Sin(turn), (dice.NextSingle() - 0.5f) * 0.4f, MathF.Cos(turn)) * 0.6f;
                if(now.Lands(from, to) is not { } there) continue;
                shots++;
                if(body.Lands(from, to) is not { } here) continue;
                landed++;
                var off = Vector3.Distance(there, here);
                worst = MathF.Max(worst, off);
                if(off < 0.05f) both++;
            }
            Check("3000 shots from all round: with the old body they land as with the new one", shots > 2500 && landed == shots && both == shots, $"{landed} of {shots} landed, at most {worst * 100:F1} cm from there");

            Console.WriteLine(failed == 0 ? "all ok" : $"{failed} failed");
            return failed;
        }
    }
}
