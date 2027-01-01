using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;

namespace GrabbySlappy;

/// <summary>Taking somebody by the throat with the mouse: a ring round it while the key's held, the hands shown where they'd lie, and a press that takes hold.</summary>
/// <remarks>The left button is the left hand, the right one the right; both, or Ctrl with either, are both. It lasts as long as a button's down, or the hand
/// lock is on. The wheel squeezes, the mouse moved up lifts.</remarks>
internal sealed class ThroatReach(Chokes chokes, Pairs pairs, ThroatPoser poser, ThroatGhost ghost, Settings config, Keys keys, MouseOwner mouseOwner, Func<bool> locked, Func<bool> allowed, Func<nint, bool> localOne) {
    private const uint Faint = 0x70A068F4;
    private const float Slack = .12f;   // (of the way up: the first bit of it does nothing yet)
    private readonly HoldDial dial = new();
    private bool holding, lastLeft = true, both, kept, patient, took;   // (kept: no button down and on all the same. Patient: that since they were still being asked. Took: our own window was under the pointer last frame)
    private float pulled;

    /// <summary>(The UI, every frame, before the grab keys.)</summary>
    internal void Draw() {
        ghost.Ask(null);
        var ours = took;
        took = false;
        if(chokes.Yours is { } held) { Hold(held); return; }
        (holding, kept, patient) = (false, false, false);
        if(!allowed() || keys.Capturing != 0 || config.ChokeKey == 0 || !keys.Down(config.ChokeKey) || mouseOwner.Dragging != null) return;
        if(Under(ours) is not var (who, _, _)) return;
        Mine();
        var two = config.ChokeKey != (int)VirtualKey.CONTROL && Keys.KeyDown(VirtualKey.CONTROL);
        var (left, right) = Click();
        took = true;
        if((left || right) && chokes.Take(who, two || left && right, left)) {
            (holding, both, lastLeft, pulled) = (true, two, left, 0);
            dial.Reset();
            return;
        }
        ghost.Ask((who, two, lastLeft));
        dial.Draw(ImGui.GetForegroundDrawList(), Aside(ImGui.GetMousePos()), UiScale, new Gauge(1, 0, null), ImGui.GetTime());
    }

    /// <summary>The throat the pointer's on, of those in reach. A faint ring round each: it's small, and often under hair.</summary>
    private (nint Who, Vector2 At, float Ring)? Under(bool ours) {
        (nint Who, Vector2 At, float Ring)? best = null;
        var nearest = float.MaxValue;
        foreach(var remote in pairs.All) if(remote.Owner != 0) Look(remote.Owner, ref best, ref nearest);
        if(Targets.Target is { } target && localOne(target.Address)) Look(target.Address, ref best, ref nearest);
        // (the window that takes the click is one too: seen as somebody else's, every other frame would be lost)
        return !ours && ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow) ? null : best;
    }

    private void Look(nint who, ref (nint Who, Vector2 At, float Ring)? best, ref float nearest) {
        if(!chokes.May(who) || !Throat(who, out var throat, out var chin)) return;
        var ring = MathF.Max(26 * UiScale, Vector2.Distance(throat, chin) * 2.1f);
        ImGui.GetBackgroundDrawList().AddCircle(throat, ring, Faint, 48, 1.5f * UiScale);
        var off = Vector2.Distance(ImGui.GetMousePos(), throat);
        if(off < ring && off < nearest) (best, nearest) = ((who, throat, ring), off);
    }

    /// <summary>The middle of somebody's neck on the screen, and half the neck further up.</summary>
    private static bool Throat(nint who, out Vector2 throat, out Vector2 chin) {
        (throat, chin) = (default, default);
        if(!Spot(who, "j_kubi", out var neck) || !Spot(who, "j_kao", out var head)) return false;
        return GameGui.WorldToScreen((neck + head) / 2, out throat) && GameGui.WorldToScreen(head, out chin);
    }

    private static bool Spot(nint who, string bone, out Vector3 at) {
        if(!ModelPoint(who, BodyFor(who), bone, out at) || !Root(who, out var root, out var turn, out var size)) return false;
        at = root + Vector3.Transform(at * size, turn);
        return true;
    }

    /// <summary>A window under the pointer, over anything laid on the whole screen: the click is this one's then, and not the game's.</summary>
    private static (bool Left, bool Right) Click() {
        var half = new Vector2(90 * UiScale);
        var clicked = (false, false);
        ImGui.SetNextWindowPos(ImGui.GetMousePos() - half);
        ImGui.SetNextWindowSize(half * 2);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);
        if(ImGui.Begin("##slappy throat", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav)) {
            ImGui.InvisibleButton("##take", half * 2, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
            clicked = (ImGui.IsMouseClicked(ImGuiMouseButton.Left), ImGui.IsMouseClicked(ImGuiMouseButton.Right));
        }
        ImGui.End();
        ImGui.PopStyleVar(2);
        return clicked;
    }

    private void Mine() {
        ImGui.GetIO().WantCaptureMouse = true;   // (this frame too: nothing else of ours takes the press)
        ImGui.SetNextFrameWantCaptureMouse(true);
        mouseOwner.BlockGrab();
    }

    // ---------------------------------------------------------------- while it goes on

    private void Hold(in Chokes.Held held) {
        var (left, right) = (ImGui.IsMouseDown(ImGuiMouseButton.Left), ImGui.IsMouseDown(ImGuiMouseButton.Right));
        if(!allowed()) { chokes.LetGo(); return; }
        // (they're still being asked: their answer's waited for with no button down)
        patient |= held.Waits && !left && !right;
        if(locked() || held.Waits || patient) {
            var pressed = keys.Down(config.ChokeKey);
            var before = kept;
            kept = kept ? !(pressed && (left || right)) : !left && !right;
            // (two buttons never come up in the same frame: once both hands are on, both stay. Pressing again chooses anew)
            both = both && (kept || !before) || left && right;
            if(kept) {
                if(pressed) { Mine(); Wheel(held); Beside(held, Aside(ImGui.GetMousePos())); } else Above(held);
                return;
            }
        }
        // (unlocked again: it lets go, also when a button's down for the camera just then)
        if(kept || !left && !right || !holding) { chokes.LetGo(); return; }
        Mine();
        var two = both || left && right;
        if(two != held.Told.Two || !two && left != held.Told.Left) chokes.Change(two, left);
        if(!two) lastLeft = left;
        Wheel(held);
        Beside(held, Aside(ImGui.GetMousePos()));
    }

    private bool CanLift => poser is { TooFar: false, Room: > 0 };

    private void Wheel(in Chokes.Held held) {
        var io = ImGui.GetIO();
        if(!held.Waits && CanLift) {
            pulled = Math.Clamp(pulled - io.MouseDelta.Y / UiScale / 260, 0, 1);
            chokes.Lift((pulled - Slack) / (1 - Slack));
        } else if(!held.Waits) chokes.Lift(0);
        if(io.MouseWheel != 0) chokes.Squeeze(MathF.Round((held.Told.Squeeze + io.MouseWheel * .1f) * 10) / 10);
    }

    private void Beside(in Chokes.Held held, Vector2 at) => dial.Draw(ImGui.GetForegroundDrawList(), at, UiScale,
        new Gauge(held.Breath, held.Told.Squeeze, CanLift && !held.Waits ? held.Told.Lift : null, held.Free, false, held.Waits, poser.TooFar && !held.Waits), ImGui.GetTime());

    /// <summary>No button's down: the dial over their head, with a cross to let go.</summary>
    private void Above(in Chokes.Held held) {
        if(!Spot(held.Who, "j_kao", out var head) || !GameGui.WorldToScreen(head + new Vector3(0, .25f, 0), out var spot)) return;
        var at = spot - new Vector2(0, 60 * UiScale);
        Beside(held, at);
        if(HoldCross.Draw("##slappy let go", at + new Vector2(-42, -36) * UiScale, UiScale)) chokes.LetGo();
    }

    /// <summary>Not on their face: up and to the right of the pointer, or to the left where the screen ends.</summary>
    private static Vector2 Aside(Vector2 pointer) {
        var (k, view) = (UiScale, ImGui.GetMainViewport());
        var right = pointer.X + 150 * k < view.Pos.X + view.Size.X;
        return new(pointer.X + (right ? 78 : -98) * k, MathF.Max(pointer.Y - 46 * k, view.Pos.Y + 50 * k));
    }
}
