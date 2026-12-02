using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface.Windowing;

namespace GrabbySlappy;

public sealed partial class Plugin {
    private sealed class SettingsWindow : Window {
        private readonly Plugin plugin;

        public SettingsWindow(Plugin plugin) : base($"Slappy & Grabby (Early Beta Build {BuildVersion})###GrabbySlappy") {
            this.plugin = plugin;
            // (as big as what's in it - no empty space under it)
            Flags = ImGuiWindowFlags.AlwaysAutoResize;
        }

        public override void Draw() {
            var config = plugin.config;
            var changed = false;
            if(!string.IsNullOrEmpty(plugin.hookProblem)) {
                ImGui.TextColored(new Vector4(1f, 0.4f, 0.4f, 1f), plugin.hookProblem);
                ImGui.Spacing();
            }
            if(plugin.CapturingKey != 0) CaptureKey(config);
            // the width everything's laid out to - worked out from what's in it (not the window's own width: lined up
            // to that, the auto-size could never shrink back)
            var left = ImGui.GetCursorPosX();
            var layout = LayoutWidth(config);
            plugin.layoutLeft = left;
            plugin.layoutWidth = layout;

            // the General heading - with the Discord button over at the top right
            ImGui.Spacing();
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(new Vector4(1f, 0.6f, 0.85f, 1f), "General");
            // (the same line, in the middle: it's an early beta)
            {
                const string beta = "EARLY BETA";
                var betaWidth = ImGui.CalcTextSize(beta).X;
                ImGui.SameLine();
                ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX() + 12 * Scale, left + (layout - betaWidth) / 2));
                ImGui.TextColored(new Vector4(1f, 0.25f, 0.25f, 1f), beta);
            }
            {
                const string label = "Discord";
                var buttonWidth = ImGui.CalcTextSize(label).X + ImGui.GetStyle().FramePadding.X * 2;
                ImGui.SameLine();
                ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX() + 12 * Scale, left + layout - buttonWidth));
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.345f, 0.396f, 0.949f, 1f));          // (Discord's blurple)
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.45f, 0.5f, 1f, 1f));
                ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.28f, 0.32f, 0.82f, 1f));
                ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(1f, 1f, 1f, 1f));
                if(ImGui.Button(label)) Dalamud.Utility.Util.OpenLink(DiscordInvite);
                ImGui.PopStyleColor(4);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("Join the Discord (opens in your browser)");
            }
            ImGui.Separator();
            ImGui.Spacing();
            changed |= ImGui.Checkbox("On", ref config.Enabled);
            ImGui.SameLine(0, 16 * Scale);
            changed |= ImGui.Checkbox("In GPose", ref config.InGpose);
            ImGui.SameLine(0, 16 * Scale);
            changed |= ImGui.Checkbox("In Duty", ref config.InDuty);

            Section("Sounds");
            changed |= ImGui.Checkbox("Sounds##snd", ref config.Sounds);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("Slaps, the leash's chain rattles, clicks and pops.");
            ImGui.SameLine(0, 16 * Scale);
            var slidersX = ImGui.GetCursorPosX();   // (the distance one under it, lined up)
            ImGui.SetNextItemWidth(200 * Scale);
            if(!config.Sounds) ImGui.BeginDisabled();
            var percent = (int)MathF.Round(config.SoundVolume * 100);
            if(ImGui.SliderInt("Volume##snd", ref percent, 0, 200, "%d%%")) { config.SoundVolume = percent / 100f; changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("On top of the game's own sound effects volume.");
            ImGui.SetCursorPosX(slidersX);
            ImGui.SetNextItemWidth(200 * Scale);
            var meters = (int)MathF.Round(config.SoundDistance);
            if(ImGui.SliderInt("Distance##snd", ref meters, 5, 35, "%d m")) { config.SoundDistance = meters; changed = true; }
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("How far from your camera sounds can still be heard. They fade out on the way, full loudness within the nearest tenth.");
            ImGui.SetCursorPosX(slidersX);
            changed |= ImGui.Checkbox("Mute while tabbed out##snd", ref config.SoundsMutedTabbedOut);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("No sounds while the game isn't the window in front.");
            if(!config.Sounds) ImGui.EndDisabled();

            Section("Keys");
            if(ImGui.BeginTable("##keys", 4, ImGuiTableFlags.SizingFixedFit)) {
                ImGui.TableSetupColumn("what", ImGuiTableColumnFlags.WidthFixed, KeyLabelWidth);
                ImGui.TableSetupColumn("key", ImGuiTableColumnFlags.WidthFixed, 170 * Scale);
                ImGui.TableSetupColumn("mode", ImGuiTableColumnFlags.WidthFixed, 60 * Scale);
                ImGui.TableSetupColumn("clear", ImGuiTableColumnFlags.WidthFixed);
                var none = false;
                // (the mouse buttons: which hand - fixed, shown greyed out)
                MouseRow("Left Hand (Grab/Slap)", "Left Click");
                MouseRow("Right Hand (Grab/Slap)", "Right Click");
                changed |= KeyRow(1, "Grab / slap", ref config.Key, false, false, ref none);
                changed |= KeyRow(2, "Group grab", ref config.GroupKey, false, false, ref none);
                changed |= KeyRow(3, "Hand lock", ref config.HandLockKey, true, false, ref none);
                changed |= KeyRow(4, "Up / down mirror", ref config.UpDownMirrorKey, true, false, ref none);
                changed |= KeyRow(5, "Hold hands", ref config.HoldHandsKey, true, true, ref config.HoldHandsToggle);
                changed |= KeyRow(6, "Let go of all", ref config.LetGoKey, true, false, ref none);
                ImGui.EndTable();
            }
            changed |= ImGui.Checkbox("Walk over to grab someone out of reach", ref config.GrabApproach);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("Grabbing someone too far for your hands (button held): you walk over to them and your hand takes hold.\nAny movement key of yours stops it.");

            Section("Sync");
            changed |= plugin.DrawSyncSettings();

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            // (the leash - same as /slappy leash: a leash in your hands, to clip on someone)
            if(ImGui.Button("Leash", new Vector2(80 * Scale, 0))) plugin.LeashCommand(null);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("Same as /slappy leash: pick a leash and take it in your hands, then Ctrl + click someone to clip it on.");
            ImGui.SameLine();
            // (the selfie phone - same as /slappy phone)
            if(ImGui.Button("Phone", new Vector2(80 * Scale, 0))) plugin.PhoneCommand();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("Same as /slappy phone: a phone in your hand - selfies, the back camera, or watch yourself hold it. Very unfinished!");
            ImGui.SameLine();
            if(ImGui.Button("Let go of all", new Vector2(100 * Scale, 0))) plugin.LetGoOfEverything("settings button");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("Same as the let go of all key: every hand lets go, leashes come off, nobody walks with you.");
            if(plugin.IsDev()) {
                ImGui.SameLine();
                if(ImGui.Button("Dev", new Vector2(80 * Scale, 0))) plugin.devWindow.Toggle();
            }
            // (bottom right: how many are connected to sync)
            if(config.SyncEnabled) {
                plugin.KeepOnlineCount();
                var online = plugin.onlineText;
                ImGui.SameLine();
                var width = ImGui.CalcTextSize(online).X;
                var right = left + layout - width;
                ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX() + 12 * Scale, right));
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(new Vector4(0.5f, 1f, 0.5f, 1f), online);
            }

            if(changed) plugin.Save();
        }

        /// <summary>This build's version (x.x.xxx).</summary>
        private static string BuildVersion => typeof(Plugin).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "?";

        private const string DiscordInvite = "https://discord.gg/bKswgraKvh";

        /// <summary>How wide the window's contents are: the widest of its rows at their natural size.</summary>
        private float LayoutWidth(Settings config) {
            var style = ImGui.GetStyle();
            float Text(string s) => ImGui.CalcTextSize(s).X;
            float Button(string s) => Text(s) + style.FramePadding.X * 2;
            var width = 0f;
            // the top line: General, EARLY BETA, Discord
            width = MathF.Max(width, Text("General") + Text("EARLY BETA") + Button("Discord") + 48 * Scale);
            // the General / Sounds rows
            width = MathF.Max(width, ImGui.GetFrameHeight() * 3 + Text("On") + Text("In GPose") + Text("In Duty") + style.ItemInnerSpacing.X * 3 + 32 * Scale);
            width = MathF.Max(width, ImGui.GetFrameHeight() + Text("Sounds") + 16 * Scale + 200 * Scale + Text("Volume") + style.ItemSpacing.X * 3);
            // the keys table
            width = MathF.Max(width, KeyLabelWidth + (170 + 60) * Scale + Button("Clear") + style.CellPadding.X * 8);
            // sync: its rows and the pairs table
            width = MathF.Max(width, plugin.SyncLayoutWidth());
            // the bottom row: the buttons, the online count
            var bottom = (80 + 80 + 100) * Scale + style.ItemSpacing.X * 3 + (plugin.IsDev() ? 80 * Scale + style.ItemSpacing.X : 0);
            if(config.SyncEnabled) bottom += 12 * Scale + Text(plugin.onlineText);
            return MathF.Max(width, bottom);
        }

        private static float Scale => Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale;

        private static void Section(string title) {
            ImGui.Spacing();
            ImGui.TextColored(new Vector4(1f, 0.6f, 0.85f, 1f), title);
            ImGui.Separator();
            ImGui.Spacing();
        }

        /// <summary>The keys table's first column: wide enough for its longest label.</summary>
        private static float KeyLabelWidth => MathF.Max(120 * Scale, ImGui.CalcTextSize("Right Hand (Grab/Slap)").X + 8 * Scale);

        private static void MouseRow(string label, string button) {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(label);
            ImGui.TableNextColumn();
            ImGui.BeginDisabled();
            ImGui.Button($"{button}##mouse{label}", new Vector2(-1, 0));
            ImGui.EndDisabled();
            ImGui.TableNextColumn();
            ImGui.TableNextColumn();
        }

        private bool KeyRow(int which, string label, ref int key, bool clearable, bool hasMode, ref bool toggle) {
            var changed = false;
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(label);
            ImGui.TableNextColumn();
            var capturing = plugin.CapturingKey == which;
            var shown = capturing ? (capturingSoFar != 0 ? Plugin.ComboLabel(capturingSoFar) + " + ..." : "Press keys... (Esc)") : Plugin.ComboLabel(key);
            if(ImGui.Button(shown + $"###Key{which}", new Vector2(-1, 0)))
                plugin.CapturingKey = capturing ? 0 : which;
            ImGui.TableNextColumn();
            // held down only while held, or pressed once on / once off
            if(hasMode && ImGui.Button((toggle ? "Toggle" : "Hold") + $"###Mode{which}", new Vector2(-1, 0))) { toggle = !toggle; changed = true; }
            ImGui.TableNextColumn();
            if(clearable && key != 0 && ImGui.SmallButton($"Clear##clear{which}")) { key = 0; changed = true; }
            return changed;
        }

        private void CaptureKey(Settings config) {
            var (done, cancelled, combo) = plugin.CaptureCombo();
            capturingSoFar = combo;
            if(!done) return;
            var which = plugin.CapturingKey;
            plugin.CapturingKey = 0;
            capturingSoFar = 0;
            if(cancelled) return;
            if(which == 2) config.GroupKey = combo;
            else if(which == 3) config.HandLockKey = combo;
            else if(which == 4) config.UpDownMirrorKey = combo;
            else if(which == 5) config.HoldHandsKey = combo;
            else if(which == 6) config.LetGoKey = combo;
            else config.Key = combo;
            plugin.Save();
        }

        private int capturingSoFar;

    }
}
