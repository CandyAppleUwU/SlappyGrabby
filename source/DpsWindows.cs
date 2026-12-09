using System;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace GrabbySlappy;

// The DPS window: up for both of you whenever a DPS starts (and on /slappy dps) - who with, the sound, the jiggle, the
// dangling limbs. Its "DPS configurations" (top right): DPS itself, your spots, the test prop.
public sealed partial class Plugin {
    internal Window dpsWindow = null!, dpsConfigWindow = null!;
    private bool dpsWindowWasIn;

    private sealed class DpsWindow : Window {
        private readonly Plugin plugin;

        public DpsWindow(Plugin plugin) : base("DPS###GrabbySlappyDpsWindow", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse) {
            this.plugin = plugin;
        }

        public override void Draw() {
            if(plugin.optionsWindow.Dps(plugin.config)) plugin.Save();
        }
    }

    private sealed class DpsConfigWindow : Window {
        private readonly Plugin plugin;

        public DpsConfigWindow(Plugin plugin) : base("DPS configurations###GrabbySlappyDpsConfig", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse) {
            this.plugin = plugin;
        }

        public override void OnOpen() { plugin.optionsWindow.collapseSpots = true; }

        public override void Draw() {
            if(plugin.optionsWindow.DpsConfig(plugin.config)) plugin.Save();
        }
    }

    /// <summary>Every frame (after the DPS list's made): a DPS you're in just started - the window up.</summary>
    private void DpsWindowFollow(nint self) {
        var inIt = false;
        foreach(var (from, on, _, _) in dpsNow) if(from == self || on == self) { inIt = true; break; }
        if(inIt && !dpsWindowWasIn) dpsWindow.IsOpen = true;
        dpsWindowWasIn = inIt;
    }
}
