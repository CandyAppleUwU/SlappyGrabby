using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;

namespace GrabbySlappy;

// The game has a picture once, by its name (PaintedLooks), and a model's material asks it each time it's drawn: another one put in its place is seen at
// once, with no new model. Made the way the game makes its own from a file. The one that was there is let go of as the game does it: it's gone only once nothing's drawn with it.
/// <summary>A picture painted by us on a prop's model, in place of the one its material came with.</summary>
/// <param name="modelOf">What a prop's drawn with now, by whose it is and its slot. 0: nothing yet.</param>
internal sealed unsafe class PaintedProp(Func<nint, nint, nint> modelOf, Func<double> clock, int size, int mips) {
    private sealed class One {
        internal Texture* Picture { get; set; }            // (ours, held by us as well)
        internal int Is { get; set; } = -1; internal int Makes { get; set; } = -1;   // (which one that is; which is being painted)
        internal int Asked { get; set; } = -1; internal double AskedAt { get; set; }   // (which is wanted, since when)
        internal Task<byte[]>? Work { get; set; }
        internal string Look { get; set; } = string.Empty; internal byte[] Ending { get; set; } = [];
        internal Retry Retry { get; } = new();
    }
    private const double Pause = .15;                      // (seconds)
    private readonly Dictionary<long, One> known = new();  // (by the prop's number)

    /// <summary>(The UI, every frame it's to be seen) what's been painted for it is on it. True: that one isn't, nor on its way (Paint).</summary>
    /// <param name="which">Another number, another picture.</param>
    internal bool Step(RpItem item, int which) {
        if(!known.TryGetValue(item.P.Id, out var one)) known[item.P.Id] = one = new();
        if(one.Look != item.Look) (one.Look, one.Ending) = (item.Look, PaintedLooks.Ending(item.Look));
        // (no model yet: nothing to put it on)
        if(one.Ending.Length == 0 || modelOf((nint)item.P.Owner, item.Slot) is var model && model == 0) return false;
        var now = clock();
        if(one.Work is { IsCompleted: true } done) {
            one.Work = null;
            if(done.IsCompletedSuccessfully && Make(done.Result) is var made && made != null) { Free(one); one.Picture = made; one.Is = one.Makes; }
            else Log.Warning($"[props] a picture on a prop couldn't be made: tried again in {one.Retry.Failed(now)} s");
        }
        if(one.Picture != null) PutOn(model, one);
        // (while somebody types or goes through colours it's another one each frame: painted once they pause)
        if(one.Asked != which) (one.Asked, one.AskedAt) = (which, now);
        return one.Is != which && !Paints() && (one.Is < 0 || now - one.AskedAt > Pause) && !one.Retry.Rests(now);
    }
    // (one at a time of all there are: however often somebody has theirs painted anew, it's never more than that)
    private bool Paints() { foreach(var one in known.Values) if(one.Work != null) return true; return false; }
    /// <summary>...painted then. Another one wanted meanwhile comes after it.</summary>
    /// <param name="paint">All of it, every smaller one after it (Bc1). Off the game's thread.</param>
    internal void Paint(RpItem item, int which, Func<CancellationToken, byte[]> paint) { if(known.TryGetValue(item.P.Id, out var one)) { one.Makes = which; one.Work = Background.Run("a prop's picture", paint); } }

    /// <summary>It's gone.</summary>
    internal void Forget(long id) { if(known.Remove(id, out var one)) Free(one); }
    internal void Off() { foreach(var one in known.Values) Free(one); known.Clear(); }

    private Texture* Make(byte[] points) {
        var made = Texture.CreateTexture2D(size, size, (byte)mips, TextureFormat.BC1_UNORM, TextureFlags.TextureType2D | TextureFlags.Managed | TextureFlags.Immutable, 7);
        if(made == null) return null;
        bool filled; fixed(byte* from = points) filled = made->InitializeContents(from);
        if(filled) return made;
        made->DecRef();
        return null;
    }
    private static void Free(One one) { if(one.Picture != null) one.Picture->DecRef(); one.Picture = null; }

    // (looked for anew each time: its model may be another one since)
    private static void PutOn(nint model, One one) {
        var body = new Posable(model).Body;
        if(body == null || body->Materials == null) return;
        foreach(var pointer in body->MaterialsSpan) {
            var material = pointer.Value;
            if(material == null || material->Textures == null || material->Strings == null) continue;
            foreach(ref var its in material->TexturesSpan) {
                var there = its.TextureResourceHandle;
                if(there == null || there->Texture == null || there->Texture == one.Picture || !MemoryMarshal.CreateReadOnlySpanFromNullTerminated(material->Strings + its.PathOffset).EndsWith(one.Ending)) continue;
                var had = there->Texture;
                one.Picture->IncRef();
                there->Texture = one.Picture;
                had->DecRef();
            }
        }
    }
}
