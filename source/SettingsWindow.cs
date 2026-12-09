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
            // (the cog in the title bar: undress and sound settings)
            TitleBarButtons.Add(new TitleBarButton {
                Icon = Dalamud.Interface.FontAwesomeIcon.Cog,
                IconOffset = new Vector2(2, 1),
                Click = _ => plugin.optionsWindow.Toggle(),
                ShowTooltip = () => ImGui.SetTooltip("Settings: undress, sound"),
            });
        }

        public override void Draw() {
            var config = plugin.config;
            var changed = false;
            if(!string.IsNullOrEmpty(plugin.hookProblem)) {
                ImGui.TextColored(new Vector4(1f, 0.4f, 0.4f, 1f), plugin.hookProblem);
                ImGui.Spacing();
            }
            // the width everything's laid out to - worked out from what's in it (not the window's own width: lined up
            // to that, the auto-size could never shrink back)
            var left = ImGui.GetCursorPosX();
            var layout = LayoutWidth(config);
            plugin.layoutLeft = left;
            plugin.layoutWidth = layout;

            // the top line: it's an early beta (in the middle) - the Discord button over at the right
            ImGui.Spacing();
            ImGui.AlignTextToFramePadding();
            {
                const string beta = "EARLY BETA";
                var betaWidth = ImGui.CalcTextSize(beta).X;
                ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), left + (layout - betaWidth) / 2));
                ImGui.TextColored(new Vector4(1f, 0.25f, 0.25f, 1f), beta);
            }
            {
                const string label = "Discord";
                var buttonWidth = ImGui.CalcTextSize(label).X + ImGui.GetStyle().FramePadding.X * 2;
                // (the dev window's button - only with the dev key: just left of it)
                var devWidth = plugin.IsDev() ? ImGui.CalcTextSize("Dev").X + ImGui.GetStyle().FramePadding.X * 2 + ImGui.GetStyle().ItemSpacing.X : 0f;
                ImGui.SameLine();
                ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX() + 12 * Scale, left + layout - buttonWidth - devWidth));
                if(plugin.IsDev()) {
                    if(ImGui.Button("Dev")) plugin.devWindow.Toggle();
                    ImGui.SameLine();
                }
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
            if(ImGui.Button("Keybind configurations", new Vector2(plugin.layoutWidth > 0 ? plugin.layoutWidth : 400 * Scale, 30 * Scale))) plugin.optionsWindow.ShowKeys();

            if(ImGui.CollapsingHeader("Stats##stats")) {
                ImGui.TextUnformatted($"Slaps given: {config.StatSlapsGiven}    Slaps taken: {config.StatSlapsTaken}");
                ImGui.TextUnformatted($"Hands held: {config.StatHandsHeld}");
                ImGui.TextUnformatted($"Leashes clipped on: {config.StatLeashesClipped}    Times leashed: {config.StatTimesLeashed}");
                ImGui.TextUnformatted($"Kisses given: {config.StatKissesGiven}    Kisses received: {config.StatKissesTaken}");
                ImGui.TextUnformatted($"Dick impacts given: {config.StatImpactsGiven}    Dick impacts taken: {config.StatImpactsTaken}");
                ImGui.TextDisabled("Counted on your own game only - never sent anywhere.");
                // (asked first: one stray click lost them all)
                if(ImGui.SmallButton("Reset##stats")) ImGui.OpenPopup("##statsreset");
                if(ImGui.BeginPopup("##statsreset")) {
                    ImGui.TextUnformatted("Reset all your stats to 0? This can't be undone.");
                    ImGui.Spacing();
                    if(ImGui.Button("Reset##statsyes", new Vector2(90 * Scale, 0))) {
                        config.StatSlapsGiven = config.StatSlapsTaken = config.StatHandsHeld = config.StatLeashesClipped = config.StatTimesLeashed = config.StatKissesGiven = config.StatKissesTaken = config.StatImpactsGiven = config.StatImpactsTaken = 0;
                        changed = true;
                        ImGui.CloseCurrentPopup();
                    }
                    ImGui.SameLine();
                    if(ImGui.Button("Cancel##statsno", new Vector2(90 * Scale, 0))) ImGui.CloseCurrentPopup();
                    ImGui.EndPopup();
                }
            }

            Section("Sync");
            changed |= plugin.DrawSyncSettings();

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            // (the leash - same as /slappy leash: a leash in your hands, to clip on someone)
            if(ImGui.Button("Leash", new Vector2(80 * Scale, 0))) plugin.LeashCommand(null);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("Same as /slappy leash: pick a leash and take it in your hands, then hold Ctrl or Alt and click someone close to you to clip it on.");
            ImGui.SameLine();
            // (carrying - same as /slappy carry)
            if(ImGui.Button("Carry", new Vector2(80 * Scale, 0))) plugin.CarryCommand();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("Same as /slappy carry: pick up your target (stand right by them) - a pair, who's asked first, or an NPC. Up to four at once.\nOn someone you carry: puts them down. Nobody targeted: the list of who you carry (a name clicked: another way of carrying them).\nCarried yourself: it gets you down.");
            ImGui.SameLine();
            // (the selfie phone - same as /slappy phone)
            if(ImGui.Button("Phone", new Vector2(80 * Scale, 0))) plugin.PhoneCommand();
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("Same as /slappy phone: a phone in your hand - selfies, the back camera, or watch yourself hold it. Very unfinished!");
            ImGui.SameLine();
            if(ImGui.Button("Let go of all", new Vector2(100 * Scale, 0))) plugin.LetGoOfEverything("settings button");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("Same as the let go of all key (and /slappy stop): every hand lets go, your leashes come back into your hands,\nnobody walks with you - and you slip off a pair's leash.");
            // (bottom right: how many are connected to sync)
            if(config.SyncEnabled) {
                plugin.KeepOnlineCount();
                var online = plugin.onlineText;
                ImGui.SameLine();
                var width = ImGui.CalcTextSize(online).X;
                var right = left + layout - width;
                ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX() + 12 * Scale, right));
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(online.EndsWith("online", StringComparison.Ordinal) ? new Vector4(0.5f, 1f, 0.5f, 1f) : new Vector4(1f, 0.8f, 0.4f, 1f), online);
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("People connected to the sync server right now.");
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
            width = MathF.Max(width, Text("General") + Text("EARLY BETA") + Button("Discord") + 48 * Scale + (plugin.IsDev() ? Button("Dev") + style.ItemSpacing.X : 0));
            // the General row
            width = MathF.Max(width, ImGui.GetFrameHeight() * 3 + Text("On") + Text("In GPose") + Text("In Duty") + style.ItemInnerSpacing.X * 3 + 32 * Scale);
            // the keys table
            width = MathF.Max(width, KeyLabelWidth + (170 + 60) * Scale + Button("Clear") + style.CellPadding.X * 8);
            // sync: its rows and the pairs table
            width = MathF.Max(width, plugin.SyncLayoutWidth());
            // the bottom row: the buttons, the online count
            var bottom = (80 + 80 + 80 + 100) * Scale + style.ItemSpacing.X * 3;   // (Leash, Carry, Phone, Let go of all)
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

        /// <summary>(The options window's Keybinds tab:) when the keys work, and the keys - in groups.</summary>
        internal bool DrawKeys(Settings config) {
            var changed = false;
            plugin.CaptureGuardTick();
            if(plugin.CapturingKey != 0) CaptureKey(config);
            changed |= plugin.DrawKeyConditions(Scale);
            var none = false;
            bool Group(string title, string id) {
                ImGui.Spacing();
                ImGui.TextColored(new Vector4(0.95f, 0.55f, 0.85f, 1f), title);
                ImGui.Separator();
                if(!ImGui.BeginTable(id, 4, ImGuiTableFlags.SizingFixedFit)) return false;
                ImGui.TableSetupColumn("what", ImGuiTableColumnFlags.WidthFixed, KeyLabelWidth);
                ImGui.TableSetupColumn("key", ImGuiTableColumnFlags.WidthFixed, 170 * Scale);
                ImGui.TableSetupColumn("mode", ImGuiTableColumnFlags.WidthFixed, 70 * Scale);
                ImGui.TableSetupColumn("clear", ImGuiTableColumnFlags.WidthFixed);
                return true;
            }
            if(Group("Hands", "##keyshands")) {
                    changed |= KeyRow(10, "Left Hand (Grab/Slap)", ref config.LeftHandKey, false, false, ref none, "With the grab key held: your left hand.");
                    changed |= KeyRow(11, "Right Hand (Grab/Slap)", ref config.RightHandKey, false, false, ref none, "With the grab key held: your right hand.");
                    changed |= KeyRow(12, "Slide (Hands/Mouth)", ref config.SlideKey, false, false, ref none, "Held: the hand on a body - or your mouth - follows the mouse over the skin.");
                    changed |= KeyRow(1, "Grab / slap", ref config.Key, false, false, ref none, "Hold it and click a body: a quick click slaps, holding grabs and pulls.\nHolding: middle mouse slides the hand, the wheel turns your elbow.");
                    changed |= KeyRow(2, "Group grab", ref config.GroupKey, false, false, ref none, "Hold it instead of the grab key: both sides at once (both cheeks, both breasts).");
                    changed |= KeyRow(3, "Hand lock", ref config.HandLockKey, true, false, ref none, "Press: your hands keep holding after you let go of the mouse.\nPress again: the grabs let go (hand holding and leashes stay - \"Let go of all\" ends those).");
                    changed |= HideNoteTick(3, ref config.HideLockNote);
                    changed |= KeyRow(4, "Up / down mirror", ref config.UpDownMirrorKey, true, false, ref none, "Group grabs move one side up and the other down.");
                    changed |= HideNoteTick(4, ref config.HideMirrorNote);
                    changed |= KeyRow(6, "Let go of all", ref config.LetGoKey, true, false, ref none, "Everything lets go: your hands, your leashes (back in your hands), walking with anyone -\nand you slip off a pair's leash. Also: /slappy stop");
                ImGui.EndTable();
            }
            if(Group("Body", "##keysbody")) {
                    changed |= KeyRow(8, "Kiss", ref config.KissKey, true, false, ref none, "Hold it and hold the left mouse button on someone's skin: your lips go there (on their mouth: a kiss on the lips).\nThe middle button slides them; the hand lock keeps them there. Kissing mode on or not.");
                    changed |= KeyRow(15, "Target lip kiss", ref config.LipKissKey, true, false, ref none, "Hold it: you kiss your target on the lips - no click (nobody targeted: whoever's nearest). Let go: the kiss ends.\nKissing mode on or not.");
                    changed |= KeyRow(9, "Crouch", ref config.CrouchKey, true, false, ref none, "Hold it and turn the mouse wheel: down you go, a notch at a time - and back up.");
                    changed |= KeyRow(7, "Undress", ref config.UndressKey, true, false, ref none, "With a hand on someone: what they wear where your last-placed hand is comes off\n(head, top, gloves, legs, shoes) - through Glamourer; what it becomes is in the cog's Undress tab. A pair is asked first, and it's their game that does it.\nYourself: at once. /slappy redress puts everything back.");
                ImGui.EndTable();
            }
            if(Group("Together", "##keystogether")) {
                    changed |= KeyRow(5, "Hold hands", ref config.HoldHandsKey, true, true, ref config.HoldHandsToggle, "Hold hands with your target, or the nearest pair who allows it, within 5 m.\nCarrying a leash: clips it on them instead.");
                    changed |= KeyRow(13, "Carry", ref config.CarryKey, true, false, ref none, "Your target: picked up - or put down.");
                    changed |= KeyRow(14, "Leash", ref config.LeashKey, true, false, ref none, "The leash menu.");
                ImGui.EndTable();
            }
            return changed;
        }

        private static int KeyDefault(int which) => which switch {
            1 => (int)Dalamud.Game.ClientState.Keys.VirtualKey.MENU, 2 => (int)Dalamud.Game.ClientState.Keys.VirtualKey.CONTROL,
            10 => 0x01, 11 => 0x02, 12 => 0x04, _ => 0,
        };

        private bool KeyRow(int which, string label, ref int key, bool clearable, bool hasMode, ref bool toggle, string tip) {
            var changed = false;
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(label);
            if(ImGui.IsItemHovered()) ImGui.SetTooltip(tip);
            ImGui.TableNextColumn();
            var capturing = plugin.CapturingKey == which;
            var shown = capturing ? (capturingSoFar != 0 ? Plugin.ComboLabel(capturingSoFar) + " + ..." : "Press keys... (Esc: cancel)") : Plugin.ComboLabel(key);
            // (the crouch key, the kiss key: only half of it - the other half's what goes with it, greyed out: the wheel,
            // the left hand's button)
            var withWheel = which is 9 or 8;
            var keyWidth = withWheel ? (ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize("+").X - ImGui.GetStyle().ItemSpacing.X * 2) / 2 : -1;
            // (the undress key, the carry key: the other way round - what goes with it first, greyed out: the grab key held
            // on someone; your target)
            if(which is 7 or 13) {
                var half = (ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize("+").X - ImGui.GetStyle().ItemSpacing.X * 2) / 2;
                ImGui.BeginDisabled();
                ImGui.Button((which == 7 ? "Grab" : "Target") + $"###with{which}", new Vector2(half, 0));
                ImGui.EndDisabled();
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted("+");
                ImGui.SameLine();
                keyWidth = -1;
            }
            if(ImGui.Button(shown + $"###Key{which}", new Vector2(keyWidth, 0)) && plugin.CaptureMouseGuard <= 0)
                plugin.CapturingKey = capturing ? 0 : which;
            if(withWheel) {
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted("+");
                ImGui.SameLine();
                ImGui.BeginDisabled();
                ImGui.Button((which == 9 ? "Scroll Wheel" : Plugin.ComboLabel(plugin.config.LeftHandKey)) + $"###with{which}", new Vector2(-1, 0));
                ImGui.EndDisabled();
            }
            ImGui.TableNextColumn();
            // held down only while held, or pressed once on / once off
            if(hasMode && ImGui.Button((toggle ? "Toggle" : "Hold") + $"###Mode{which}", new Vector2(-1, 0))) { toggle = !toggle; changed = true; }
            if(hasMode && ImGui.IsItemHovered()) ImGui.SetTooltip("Hold: on while the key's held. Toggle: press once on, once off. Click to switch.");
            ImGui.TableNextColumn();
            if(clearable && key != 0 && ImGui.SmallButton($"Clear##clear{which}")) { key = 0; changed = true; }
            // (the ones that can't be unset: back to what they start as)
            if(!clearable && KeyDefault(which) is var start and not 0 && key != start && ImGui.SmallButton($"Reset##reset{which}")) { key = start; changed = true; }
            return changed;
        }

        /// <summary>The row just drawn: its note at the top left ticked away, in the column beside the key.</summary>
        private static bool HideNoteTick(int which, ref bool hide) {
            ImGui.TableSetColumnIndex(2);
            return ImGui.Checkbox($"Hide UI##hidenote{which}", ref hide);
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
            else if(which == 7) config.UndressKey = combo;
            else if(which == 8) config.KissKey = combo;
            else if(which == 15) config.LipKissKey = combo;
            else if(which == 9) config.CrouchKey = combo;
            else if(which == 10) config.LeftHandKey = combo;
            else if(which == 11) config.RightHandKey = combo;
            else if(which == 12) config.SlideKey = combo;
            else if(which == 13) config.CarryKey = combo;
            else if(which == 14) config.LeashKey = combo;
            else config.Key = combo;
            plugin.Save();
        }

        private int capturingSoFar;

    }
}
