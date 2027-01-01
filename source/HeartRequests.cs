namespace GrabbySlappy;

internal sealed partial class ClimaxHearts {
    internal bool PushOut(int spot, float amount) => !Client.IsGPosing && config.Enabled && config.DynamicFilling
        && HeartGposeActor() == 0 && flood.PushOut(spot, amount);

    internal (float Amount, float Capacity, bool Draining) Fill(int spot) =>
        spot is 0 or 1 && config.Enabled && config.DynamicFilling && !Client.IsGPosing && !SelfLalafell && SelfActor() != null
            ? (flood.Levels.Amount(spot), FillLevels.Capacity(spot), flood.Levels.Active == spot) : default;

    /// <summary>The heart (0), its Cum (1), Clean up (2) or Push out (3) pressed - done as the next frame's drawn: who's in
    /// whom is looked at anew there, one of the last frame may be gone by now.</summary>
    internal bool Press(int what) {
        var can = Ask();
        if(what is < 0 or > 3 || (can & 1 << what) == 0) return false;
        return QueuePress(what);
    }

    /// <summary>The animation may switch on the next line of the caller. Start this actor now, without a group sequence.</summary>
    internal bool PlaybackClimax(nint actor, bool external) {
        if(!config.Enabled || !config.DpsOn || !AdultOptions.AdultShown(config) || SelfLalafell || SelfActor() is not { } me || sequence.SequenceOn) return false;
        var now = clock.Elapsed.TotalSeconds;
        if(actor == me.Address && (HeartCumBusy || now < sharedClimax.ReadyAt || (heartPressed & 3) != 0)) return false;
        return controls.Playback.Start(actor, external, me.Address, scene.Dps, climaxes, now);
    }

    /// <summary>As the heart's Cum with that actor targeted.</summary>
    internal bool GposeActorCum(nint actor) {
        if(actor == 0) return false;
        var me = SelfActor()?.Address ?? 0;
        var now = clock.Elapsed.TotalSeconds;
        if(actor == me && (climaxes.ClimaxOn || climaxes.SoloSeqOn)) return false;
        climaxes.HeartCumFor(actor, me, now);
        return true;
    }

    internal bool GposePushOut(nint actor) => actor != 0 && drips.GposeActorFilled(actor) && GposeActorPushOut(actor);

    internal bool GposeCleanUp(nint actor) {
        if(actor == 0) return false;
        keptFluid.AskClean(actor);
        return true;
    }

    /// <summary>As the big heart in a DPS: everyone posed in one comes together.</summary>
    internal bool StartGposeGroupClimax() {
        if(SelfActor() == null || SelfLalafell || sequence.SequenceOn || dpsSpeeds.Group().Count == 0) return false;
        HeartClimax(true, clock.Elapsed.TotalSeconds);
        return sequence.SequenceOn;
    }
}
