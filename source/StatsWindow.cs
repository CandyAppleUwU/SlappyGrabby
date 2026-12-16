using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using T = GrabbySlappy.Plugin.SettingsWindow;

namespace GrabbySlappy;

// Your stats: counted on your own game only, never sent anywhere - a card each, given and taken side by side.
public sealed partial class Plugin {
    internal Window statsWindow = null!;

    private sealed class StatsWindow : ZoomWindow {

        public StatsWindow(Plugin plugin) : base(plugin, "Slappy & Grabby - 统计###GrabbySlappyStats", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse) {
        }

        private static readonly Vector4 HeartRed = new(0.92f, 0.16f, 0.2f, 1f);
        private static readonly Vector4 FlameOrange = new(1f, 0.6f, 0.12f, 1f);

        protected override void DrawBody() {
            var config = plugin.config;
            var s = T.Scale;
            // (two tabs: the SFW ones, the NSFW ones)
            var sfw = new (FontAwesomeIcon Icon, string What, Vector4 Colour, int Given, string GivenLabel, int Taken, string TakenLabel)[] {
                (FontAwesomeIcon.HandPaper, "拍打", T.Coral, config.StatSlapsGiven, "施予", config.StatSlapsTaken, "承受"),
                (FontAwesomeIcon.HandHoldingHeart, "牵手", T.Coral, config.StatHandsHeld, "次", -1, string.Empty),
                (FontAwesomeIcon.Link, "锁链", T.Teal, config.StatLeashesClipped, "挂上", config.StatTimesLeashed, "牵行次数"),
                (FontAwesomeIcon.Heart, "亲吻", T.Teal, config.StatKissesGiven, "施予", config.StatKissesTaken, "接受"),
                (FontAwesomeIcon.Users, "拥抱", T.Coral, config.StatHugsGiven, "施予", config.StatHugsTaken, "接受"),
                (FontAwesomeIcon.FistRaised, "战斗", T.Teal, config.StatKills, "击杀", config.StatDeaths, "死亡"),
            };
            var nsfw = new (FontAwesomeIcon Icon, string What, Vector4 Colour, int Given, string GivenLabel, int Taken, string TakenLabel)[] {
                (FontAwesomeIcon.Fire, "撞击", T.Amber, config.StatImpactsGiven, "施予", config.StatImpactsTaken, "承受"),
                (FontAwesomeIcon.Kiss, "吮吸", T.Amber, config.StatSucksGiven, "施予", config.StatSucksTaken, "承受"),
                (FontAwesomeIcon.HandRock, "抚摸", T.Amber, config.StatStrokesGiven, "施予", config.StatStrokesTaken, "接受"),
                (FontAwesomeIcon.Tshirt, "脱衣", T.Coral, config.StatUndressed, "次", -1, string.Empty),
                (FontAwesomeIcon.Tint, "射精", T.White, config.StatFilled, "中出", config.StatCame, "射出"),
                (FontAwesomeIcon.Heart, "高潮", HeartRed, config.StatClimaxes, "次", -1, string.Empty),
            };
            var rows = sfw;
            if(ImGui.BeginTabBar("##statstabs")) {
                if(ImGui.BeginTabItem("全年龄##statssfw")) { rows = sfw; ImGui.EndTabItem(); }
                if(ImGui.BeginTabItem("成人##statsnsfw")) { rows = nsfw; ImGui.EndTabItem(); }
                ImGui.EndTabBar();
            }
            var width = 380 * s;
            var height = 58 * s;
            var draw = ImGui.GetWindowDrawList();
            foreach(var row in rows) {
                var at = ImGui.GetCursorScreenPos();
                draw.AddRectFilled(at, at + new Vector2(width, height), ImGui.GetColorU32(T.CardBg), 10 * s);
                draw.AddRectFilled(at, at + new Vector2(3 * s, height), ImGui.GetColorU32(row.Colour), 10 * s, ImDrawFlags.RoundCornersLeft);
                T.IconText(draw, at + new Vector2(28 * s, height / 2), row.Icon, row.Colour, 1.4f);
                // (the climax: a heart on fire - a flame over its top corner)
                if(row.What == "高潮") T.IconText(draw, at + new Vector2(36 * s, height / 2 - 9 * s), FontAwesomeIcon.Fire, FlameOrange, 0.8f);
                T.BigText(draw, at + new Vector2(52 * s, (height - ImGui.GetFontSize() * 1.1f) / 2), row.What, T.Soft, 1.1f);
                void Number(float x, int value, string label) {
                    var text = value.ToString("N0");
                    var size = ImGui.CalcTextSize(text) * 1.5f;
                    T.BigText(draw, at + new Vector2(x - size.X / 2, 8 * s), text, T.White, 1.5f);
                    var labelSize = ImGui.CalcTextSize(label);
                    draw.AddText(at + new Vector2(x - labelSize.X / 2, height - labelSize.Y - 7 * s), ImGui.GetColorU32(T.Muted), label);
                }
                if(row.Taken >= 0) {
                    Number(width - 150 * s, row.Given, row.GivenLabel);
                    Number(width - 55 * s, row.Taken, row.TakenLabel);
                } else Number(width - 100 * s, row.Given, row.GivenLabel);
                ImGui.Dummy(new Vector2(width, height));
                ImGui.Dummy(new Vector2(1, 2 * s));
            }
            ImGui.TextColored(T.Muted, "仅在你自己的游戏中统计 —— 不会发送到任何地方。");
        }
    }
}
