using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace GrabbySlappy;

/// <summary>The dial beside a hand that does more than rest, and the one of whoever it's done to, with the way out.</summary>
/// <param name="id">The window's.</param>
internal abstract class HandDial(AskedHands hands, Settings config, string id) {
    protected const float Round = 27, Thick = 5;
    protected static readonly Vector4 Light = new(1, .74f, .86f, 1), Night = new(.07f, .06f, .09f, 1), Grey = new(.72f, .70f, .75f, 1);

    private float theirs, yours;   // (how much of each is there: gone over to)
    private Vector2 at;

    /// <summary>How the ring's drawn, and what's in the middle of it.</summary>
    /// <param name="ring">0 to 1.</param>
    /// <param name="fill">How full the middle is, 0 to 1.</param>
    /// <param name="there">How much of it all is there.</param>
    protected abstract void Dial(ImDrawListPtr draw, Vector2 middle, float k, float ring, float fill, float there, bool waits, float dt);
    /// <summary>How far beside the middle of the screen yours is, in half dials.</summary>
    protected virtual float Aside => 0;
    /// <summary>How full the middle is of yours.</summary>
    protected abstract float Fill(float ring);
    /// <summary>How the wheel's told of, as long as it hasn't been turned.</summary>
    protected abstract string Hint { get; }

    /// <summary>(The UI, every frame.)</summary>
    internal void Draw() {
        var dt = Math.Clamp(ImGui.GetIO().DeltaTime, .0001f, .1f);
        var held = config.Enabled ? hands.Yours() : null;
        theirs += ((held != null ? 1 : 0) - theirs) * (1 - MathF.Exp(-dt * 10));
        if(held is { } on) Theirs(on, dt);
        yours += ((config.Enabled && (hands.OnYou || hands.Lasts) ? 1 : 0) - yours) * (1 - MathF.Exp(-dt * 8));
        if(yours > .02f) Yours(dt);
    }

    private void Theirs(AskedHands.Held held, float dt) {
        if(!GameGui.WorldToScreen(held.Hand.Arm.IntendedPalm is var palm && palm != Vector3.Zero ? palm : held.Hand.Part.SurfaceWorld, out var hand)) return;
        var k = UiScale;
        var to = hand + new Vector2(held.Hand.Side == 0 ? -78 : 78, -34) * k;
        at = theirs < .1f || Vector2.Distance(at, to) > 300 * k ? to : at + (to - at) * (1 - MathF.Exp(-dt * 14));
        Dial(ImGui.GetForegroundDrawList(), at, k, held.Ring, held.Refused ? 0 : held.Hard, theirs, held.Waits && !held.Refused, dt);
        var said = held.Refused ? "They said no" : held.Waits ? "Asking..." : held.Hard <= 0 ? Hint : string.Empty;
        if(said.Length > 0) BubbleWords(said, at + new Vector2(0, (Round + 16) * k), 13 * k, .95f, theirs);
    }

    private void Yours(float dt) {
        var view = ImGui.GetMainViewport();
        var k = UiScale * 1.35f;
        var middle = view.Pos + view.Size * new Vector2(.5f, .72f) + new Vector2(Aside * (Round + Thick) * k, 0);
        var room = new Vector2(Round + 14) * k;
        var over = hands.OnYou && Vector2.Distance(ImGui.GetMousePos(), middle) < (Round + Thick) * k;
        ImGui.SetNextWindowPos(middle - room, ImGuiCond.Always);
        ImGui.SetNextWindowSize(room * 2, ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoScrollWithMouse;
        if(!over) flags |= ImGuiWindowFlags.NoInputs;
        if(ImGui.Begin(id, flags)) {
            Dial(ImGui.GetWindowDrawList(), middle, k, hands.Ring, over ? 0 : Fill(hands.Ring), yours, false, dt);
            // (the way out is always in reach, and said: STOP ALL and the let go key do it too)
            if(hands.OnYou) BubbleWords(over ? "Click: no more" : "Click to get free", middle + new Vector2(0, (Round + 16) * k), 13 * UiScale, over ? 1 : .85f, yours);
            if(over && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) hands.GetFree();
        }
        ImGui.End();
        ImGui.PopStyleVar(2);
    }

    protected static uint C(Vector4 colour, float much) => ImGui.GetColorU32(colour with { W = much });

    /// <summary>The night behind it, and the ring as full as that.</summary>
    protected static void Ring(ImDrawListPtr draw, Vector2 middle, float k, float full, Vector4 tint, float there) {
        for(var i = 4; i >= 0; i--) draw.AddCircleFilled(middle, (Round + 4 + i * 2.5f) * k, C(Night, (i == 0 ? .5f : .06f) * there), 64);
        draw.AddCircle(middle, Round * k, C(Light, .16f * there), 64, Thick * k);
        if(full <= .005f) return;
        draw.PathArcTo(middle, Round * k, -MathF.PI / 2, -MathF.PI / 2 + MathF.Tau * MathF.Min(full, .9999f), 64);
        draw.PathStroke(C(tint, there), ImDrawFlags.None, Thick * k);
    }
}
