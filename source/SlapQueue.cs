using System;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;

namespace GrabbySlappy;

// Slap fights: each hand waits only for its own last slap to land, never the other's. A click while it's still on its way isn't
// lost: it goes the moment that one lands, from where the arm is (SlapSwing.cs). One waiting per hand, more clicks than the arm
// can keep up with are dropped.
public sealed partial class Plugin {
    private readonly record struct SlapClick(Target Target, Target? Pair, ImGuiMouseButton Button, int Vertex, double At, HandHold? HadLeft, HandHold? HadRight);
    private readonly SlapClick?[] slapsWaiting = new SlapClick?[2];
    private const double SlapWaitMost = .6;   // (longer than any swing takes to land: one waiting longer than that is dropped)
    private const double SlapRollTime = .5;   // (a press younger than this: the other hand's button is a slap of its own, not its elbow)
    private const float ClickWobble = 24;     // (pixels the mouse may wander in a click before it's a grab - held long enough, it's one anyway)

    /// <summary>The click's hand: the right button the right hand, any other the left (as HandSlap has it).</summary>
    private static int SlapSide(ImGuiMouseButton button) => button == ImGuiMouseButton.Right ? 1 : 0;

    /// <summary>That hand's last one (a group slap: either hand's) hasn't landed yet.</summary>
    private bool SlapBusy(int side, bool pair, double now) => pair ? SlapUnderWay(0, now) || SlapUnderWay(1, now) : SlapUnderWay(side, now);

    /// <summary>True: not now - kept till its hand is free (or dropped, one's waiting there already).</summary>
    private bool SlapWaits(Target t, Target? pair, ImGuiMouseButton button, int vertex, double now) {
        var side = SlapSide(button);
        if(slapsWaiting[side] == null && !SlapBusy(side, pair != null, now)) return false;
        slapsWaiting[side] ??= new SlapClick(t, pair, button, vertex, now, hands[0], hands[1]);
        return true;
    }

    /// <summary>The other hand's button just went down, this single press still young: clicks rolled one into the next.</summary>
    private bool SlapRolled(Press p, double now) =>
        p is { Approaching: false, Pair: null } && now - p.StartTime < SlapRollTime && handClicked[1 - SlapSide(p.Button)];

    /// <summary>(A grab only just begun) the other hand slaps what's under the mouse, at once - it can't start a press of its own.</summary>
    private void SlapOther(Press p, Target t, int vertex, double now) {
        var side = 1 - SlapSide(p.Button);
        var button = side == 1 ? ImGuiMouseButton.Right : ImGuiMouseButton.Left;
        if(RpFullPress(side) || TailDragClicked(t, button) || SlapWaits(t, null, button, vertex, now)) return;
        SlapNow(t, null, button, vertex, now);
    }

    /// <summary>A click: a slap - with your hand, if it reaches (the part jolts when the hand gets there), else at once.</summary>
    private void SlapNow(Target t, Target? pair, ImGuiMouseButton button, int vertex, double now) {
        // (by hand: harder - a real swing behind it)
        Action hit = pair is { } both ? () => SlapBoth(t, both, now) : () => SlapOne(t, now, vertex: vertex);
        Action handHit = pair is { } both2 ? () => SlapBoth(t, both2, now, HandSlapBoost) : () => SlapOne(t, now, HandSlapBoost, vertex);
        if(config.UseHands && config.HandSlaps && HandSlap(t, pair, button, vertex, handHit)) return;
        if(pair != null) slapNextAt[0] = slapNextAt[1] = now + SlapGap;
        else slapNextAt[SlapSide(button)] = now + SlapGap;
        hit();
    }

    /// <summary>(The UI, every frame) a waiting slap goes as soon as its hand's free.</summary>
    private void SlapsWaitingTick(double now) {
        for(var side = 0; side < 2; side++) {
            if(slapsWaiting[side] is not { } click) continue;
            var pair = click.Pair;
            // (waited too long, turned off, a fight, gone - or that hand's grabbing, or has taken hold of something since: not any more)
            if(now - click.At > SlapWaitMost || !config.Enabled || Conditions[ConditionFlag.InCombat] || InPvPMatch ||
               !ObjectAlive(click.Target.Actor) || pair is { } other && !ObjectAlive(other.Actor) ||
               SlapHandTaken(0, pair != null || side == 0, click.HadLeft) || SlapHandTaken(1, pair != null || side == 1, click.HadRight)) {
                slapsWaiting[side] = null;
                continue;
            }
            if(SlapBusy(side, pair != null, now)) continue;
            slapsWaiting[side] = null;
            SlapNow(click.Target, pair, click.Button, click.Vertex, now);
        }
    }

    /// <summary>A hand the waiting slap needs: grabbing with its button now, or holding something it wasn't at the click.</summary>
    private bool SlapHandTaken(int side, bool needed, HandHold? had) =>
        needed && (press is { Grabbing: true } p && (p.Pair != null || SlapSide(p.Button) == side) || hands[side] is { Slap: false, Releasing: false } holding && holding != had);
}
