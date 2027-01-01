namespace GrabbySlappy;

/// <summary>Your hands that are round somebody's throat: they take nothing else meanwhile.</summary>
internal sealed class ThroatArms {
    private int arms;   // (1 the left, 2 the right)

    internal bool Has(int side) => (arms >> side & 1) != 0;
    internal void Are(int these) => arms = these;
}
