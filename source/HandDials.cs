namespace GrabbySlappy;

/// <summary>The dials of all that hands do to somebody who's said yes: one for each kind.</summary>
internal sealed class HandDials(HandDeeds deeds, Settings config) {
    private readonly HandDial[] dials = [new ChokeDial(deeds.Chokes, config), new TickleDial(deeds.Tickles, config)];

    /// <summary>(The UI, every frame.)</summary>
    internal void Draw() { foreach(var dial in dials) dial.Draw(); }
}
