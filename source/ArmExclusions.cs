using System;
using Ape;

namespace GrabbySlappy;

/// <summary>Chooses the same obstacles for a hand on skin and its preview.</summary>
internal static class ArmExclusions {
    // Keep the posed arm first. The preview also uses the list's identity to recognise the same search.
    private static readonly Part[][] one = [[new(0, 0, 1)], [new(0, 0, 2)]];
    private static readonly Part[][] both = [[new(0, 0, 1), new(0, 0, 2)], [new(0, 0, 2), new(0, 0, 1)]];
    private static readonly Part[][] past = PastArms(one), pastBoth = PastArms(both);

    private static Part[][] PastArms(Part[][] own) => Array.ConvertAll<Part[], Part[]>(own,
        static arms => [.. arms, new(1, 0, BodyData.LeftArm), new(1, 0, BodyData.RightArm)]);

    internal static Part[] For(int side, bool otherToCome, bool pastArms) =>
        pastArms ? (otherToCome ? pastBoth : past)[side] : (otherToCome ? both : one)[side];
}
