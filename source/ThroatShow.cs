using System;
using Ape.Holding;

namespace GrabbySlappy;

/// <summary>What's told of a hold on a throat, by whoever holds.</summary>
/// <param name="To">Who's held: their character's hash.</param>
internal readonly record struct ThroatTold(string To, bool Two, bool Left, bool Behind, float Squeeze, float Lift);

/// <summary>One holding another by the throat as it's seen: it comes and goes smoothly, and so does each number that's told a few times a second.</summary>
internal sealed class ThroatShow {
    private const float Comes = .8f, Goes = .45f, Pants = 5;   // (seconds: the hands there, off again, the breath back in the face)
    private const float Between = .32f;                        // (a word comes a few times a second: gone towards evenly until the next one's due)

    private (float Squeeze, float Air, float Fight, float Lift) told = (0, 1, 0, 0), now = (0, 1, 0, 0);
    private float left;
    private bool two, withLeft, behind, behindTold;

    /// <summary>Said again this frame.</summary>
    internal bool On { get; private set; }
    internal float Hold { get; private set; }
    /// <summary>1 right after being let go with no breath left, 0 when all is well again.</summary>
    internal float Relief { get; private set; }

    /// <summary>The holder's arms that are in it: 1 the left, 2 the right.</summary>
    internal int Arms => two ? 3 : withLeft ? 1 : 2;

    internal Moment Now(double time) => new(Hold, now.Squeeze, now.Air, now.Fight, two, withLeft, time, behind, now.Lift);

    internal void Say(in ThroatTold said, float air, float fight) {
        (On, two, withLeft, behindTold) = (true, said.Two, said.Left, said.Behind);
        var all = (said.Squeeze, air, fight, said.Lift);
        if(all != told) (told, left) = (all, Between);
    }

    /// <summary>A frame on, after all's been said. False: nothing's left to be seen.</summary>
    internal bool Tick(float dt) {
        static float To(float from, float to, float by) => from + Math.Clamp(to - from, -by, by);
        // (front or back changes only while no hands are there)
        if(Hold <= 0) { behind = behindTold; now.Lift = 0; }
        var goes = On && behind == behindTold;
        Hold = To(Hold, goes ? 1 : 0, dt / (goes ? Comes : Goes));
        Relief = On ? Math.Max(Relief, 1 - now.Air) : Math.Max(0, Relief - dt / Pants);
        if(On) {
            var part = left > dt ? dt / left : 1;
            left = Math.Max(0, left - dt);
            now = (now.Squeeze + (told.Squeeze - now.Squeeze) * part, now.Air + (told.Air - now.Air) * part, now.Fight + (told.Fight - now.Fight) * part, now.Lift + (told.Lift - now.Lift) * part);
        } else (now.Squeeze, now.Air, now.Fight) = (To(now.Squeeze, 0, dt * 2.5f), To(now.Air, 1, dt * .35f), To(now.Fight, 0, dt * 3));
        var seen = On || Hold > 0 || Relief > 0;
        On = false;
        return seen;
    }
}
