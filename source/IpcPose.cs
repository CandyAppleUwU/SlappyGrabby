using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Ipc;
using Joint = (int Partial, int Bone, System.Numerics.Quaternion Turn);

namespace GrabbySlappy;

/// <summary>Accepts temporary animation turns from subscribers during the bone update only.</summary>
internal sealed class IpcPose(ActorSettings settings, AnimationSync animations) {
    private ICallGateProvider<object>? update;
    private bool accepting;
    private readonly AnimationTurns pose = new();

    internal void Register(IpcGates gates) {
        update = IpcGates.Event("Anim.PoseFrame");
        gates.Add<int, ulong, Joint[], int, bool>("Anim.Rotate", Rotate, false);
    }

    private bool Ready => settings.Yours().Enabled && !Client.IsGPosing &&
        Objects.LocalPlayer is { } me && (me.StatusFlags & StatusFlags.InCombat) == 0;

    internal void Frame() {
        pose.Restore();
        if(update is not { SubscriptionCount: > 0 } || !Ready) return;
        accepting = true;
        try { update.SendMessage(); }
        finally {
            accepting = false;
            pose.Left();
        }
    }

    internal void Drawn() => pose.Drawn();

    internal void Stop() {
        accepting = false;
        update = null;
        pose.Restore();
    }

    // Only the player's own pose or someone held in the shared animation. An index alone may have a new occupant.
    private bool Rotate(int index, ulong gameObjectId, Joint[] turns, int count) {
        if(!accepting || !OnBoneThread || !Ready || index < 0 || index >= Objects.Length || gameObjectId == 0 ||
           Objects[index] is not IPlayerCharacter player || player.ObjectIndex != index || player.Address == 0 ||
           player.GameObjectId != gameObjectId || (player.StatusFlags & StatusFlags.InCombat) != 0 ||
           index != 0 && !animations.AnimHeld(player.Address)) return false;
        return pose.Rotate(player, turns, count);
    }
}
