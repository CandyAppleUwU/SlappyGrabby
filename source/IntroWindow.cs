using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using T = GrabbySlappy.Plugin.SettingsWindow;

namespace GrabbySlappy;

// The first time the main window opens: a short introduction, page by page - what it is, consent, keybinds, the
// commands, the Discord. Skip (after a few seconds) or Done: never shown again.
public sealed partial class Plugin {
    internal Window introWindow = null!;

    private sealed class IntroWindow : Window {
        private readonly Plugin plugin;
        private int page;
        private double openedAt = -1;
        private const int Pages = 6;
        private const double SkipAfter = 5.0;

        public IntroWindow(Plugin plugin) : base("欢迎使用 Slappy & Grabby###GrabbySlappyIntro", ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse) {
            this.plugin = plugin;
            Size = new Vector2(600, 540);
            SizeCondition = ImGuiCond.FirstUseEver;
            SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(460, 400), MaximumSize = new Vector2(4000, 4000) };
        }

        public override void OnOpen() { page = 0; openedAt = -1; }

        private void Finish() {
            plugin.config.IntroSeen = true;
            plugin.Save();
            IsOpen = false;
        }

        public override void Draw() {
            var s = T.Scale;
            var now = plugin.clock.Elapsed.TotalSeconds;
            if(openedAt < 0) openedAt = now;
            var draw = ImGui.GetWindowDrawList();
            var width = ImGui.GetContentRegionAvail().X;
            var footer = 40 * s;

            // ---- the page's title, which page, a line under it
            var top = ImGui.GetCursorScreenPos();
            T.BigText(draw, top, Titles[page], T.Coral, 1.35f);
            var count = $"{page + 1} / {Pages}";
            draw.AddText(top + new Vector2(width - ImGui.CalcTextSize(count).X, 4 * s), ImGui.GetColorU32(T.Muted), count);
            var lineY = top.Y + ImGui.GetFontSize() * 1.35f + 8 * s;
            draw.AddRectFilledMultiColor(new Vector2(top.X, lineY), new Vector2(top.X + width, lineY + 2 * s),
                ImGui.GetColorU32(T.Coral), ImGui.GetColorU32(T.Amber), ImGui.GetColorU32(T.Amber), ImGui.GetColorU32(T.Coral));
            ImGui.SetCursorScreenPos(new Vector2(top.X, lineY + 12 * s));

            // ---- the page (scrolls when the window's small)
            var changed = false;
            if(ImGui.BeginChild("##intropage", new Vector2(0, ImGui.GetContentRegionAvail().Y - footer), false)) {
                switch(page) {
                    case 0: About(); break;
                    case 1: changed |= Consent(); break;
                    case 2: changed |= Keys(); break;
                    case 3: changed |= Sounds(); break;
                    case 4: Commands(); break;
                    default: Discord(); break;
                }
            }
            ImGui.EndChild();
            if(changed) plugin.Save();

            // ---- the footer: back / next in the middle, skip at the right
            var footTop = ImGui.GetCursorScreenPos() + new Vector2(0, 6 * s);
            var button = new Vector2(110 * s, 30 * s);
            var gap = 10 * s;
            var middle = top.X + width / 2;
            ImGui.SetCursorScreenPos(new Vector2(middle - button.X - gap / 2, footTop.Y));
            if(page > 0) { if(T.TextTile("introback", "上一页", button.X, button.Y, false, T.CoralLit)) page--; }
            else ImGui.Dummy(button);
            ImGui.SetCursorScreenPos(new Vector2(middle + gap / 2, footTop.Y));
            var last = page == Pages - 1;
            if(T.TextTile("intronext", last ? "完成" : "下一页", button.X, button.Y, true, last ? T.TealLit : T.CoralLit)) {
                if(last) Finish(); else page++;
            }
            var left = SkipAfter - (now - openedAt);
            var skipText = left > 0 ? $"跳过 ({Math.Ceiling(left):0})" : "跳过";
            var skipSize = ImGui.CalcTextSize(skipText) + new Vector2(20 * s, 0);
            ImGui.SetCursorScreenPos(new Vector2(top.X + width - skipSize.X, footTop.Y + (button.Y - ImGui.GetFrameHeight()) / 2));
            if(left > 0) ImGui.BeginDisabled();
            if(ImGui.Button(skipText, new Vector2(skipSize.X, 0))) Finish();
            if(left > 0) ImGui.EndDisabled();
        }

        private static readonly string[] Titles = { "Slappy & Grabby 是什么？", "同意优先", "按键", "声音设置", "命令", "加入 Discord" };

        private static void Heading(string text, Vector4 colour) {
            ImGui.Spacing();
            ImGui.TextColored(colour, text);
        }

        private static void Body(string text) {
            ImGui.PushStyleColor(ImGuiCol.Text, T.Soft);
            ImGui.TextWrapped(text);
            ImGui.PopStyleColor();
        }

        private static void About() {
            Body("一个实时驱动角色骨骼的 SFW / NSFW 插件 —— 能玩出不少搞笑效果。");
            Heading("SFW", T.Teal);
            Body("抓取、拍打、牵手、抱起别人 —— 还能亲吻！");
            Heading("NSFW（18+）", T.Amber);
            Body("抓取和拍打对 NSFW 部位同样生效。18+ 的 DPS 系统让已有的 NSFW 动画更到位：东西会进入正确的孔位，并带晃动、音效、表情和隆起。");
        }

        private bool Consent() {
            var config = plugin.config;
            var s = T.Scale;
            var changed = false;
            Body("先过一遍设置。你在这里勾选的任何一项，你的配对对象都可以不问就对你做。");
            Heading("跟随中", T.Coral);
            ImGui.TextColored(T.Muted, "除非你想让每个配对对象都能这么做，否则请保持关闭。");
            changed |= Row("牵手", ref config.DefHandsOk, ref config.AutoDenyHands, "别人牵起你的手，你跟着他们走");
            changed |= Row("锁链", ref config.DefLeashOk, ref config.AutoDenyLeash, "像牵手一样 —— 只是用锁链");
            changed |= Row("抱起", ref config.DefCarryOk, ref config.AutoDenyCarry, "别人可以抱起并带着你走");
            Heading("亲吻与触摸", T.Teal);
            changed |= Row("亲吻", ref config.DefKissOk, ref config.AutoDenyKiss, "别人可以亲吻你");
            var noDeny = false;
            changed |= Row("触碰", ref config.DefTouchOk, ref noDeny, "别人可以用手触摸你", false);
            Heading("18+", T.Amber);
            changed |= Row("脱衣", ref config.DefUndressOk, ref config.AutoDenyUndress, "触摸你的人可以脱掉你的衣服");
            changed |= Row("DPS", ref config.DefDpsOk, ref config.AutoDenyDps, "动态互动系统");
            ImGui.Spacing();
            ImGui.TextColored(T.Muted, "自动拒绝：他们的请求会直接得到拒绝，不再询问你。");
            ImGui.TextColored(T.Muted, "你随时可以在「设置」的「许可」标签页里修改这些。");
            return changed;

            // (ticked: allowed; unticked: asked first - or, auto deny, refused at once)
            bool Row(string label, ref bool on, ref bool deny, string what, bool denies = true) {
                var result = ImGui.Checkbox($"{label}##introconsent", ref on);
                if(denies && !on) {
                    ImGui.SameLine(115 * s);
                    result |= ImGui.Checkbox($"自动拒绝##introdeny{label}", ref deny);
                }
                ImGui.SameLine(225 * s);
                ImGui.TextColored(T.Muted, what);
                return result;
            }
        }

        private bool Keys() {
            Body("大部分功能都可以绑定按键。");
            ImGui.Spacing();
            return plugin.settingsWindow.DrawKeys(plugin.config);
        }

        private bool Sounds() {
            Body("Slappy 会为拍打、亲吻、锁链晃动和 18+ 功能播放音效 —— 可以随意配置：");
            return OptionsWindow.Sound(plugin.config);
        }

        private static readonly (string Command, string What)[] CommandList = {
            ("/slappy", "打开此菜单"),
            ("/slappy settings", "打开设置"),
            ("/slappy dps", "18+ DPS 设置"),
            ("/slappy carry", "搬运你的目标"),
            ("/slappy handhold", "牵住目标的手"),
            ("/slappy leash", "把锁链接到手上"),
            ("/slappy fight", "与目标对打"),
            ("/slappy gpose", "Slappy 在拍照模式下的控制"),
            ("/slappy phone", "掏出一个傻气的手机"),
            ("/slappy cpose", "切换牵手与搬运时使用的姿势"),
            ("/slappy kiss", "亲吻模式 —— 手抓到哪里就亲哪里"),
            ("/slappy kiss target", "亲吻目标嘴唇几秒钟"),
            ("/slappy hug", "双臂抱住目标 —— 再按一次松开"),
            ("/slappy animsync", "同步 DPS 中所有人的动画"),
            ("/slappy stop", "松开一切"),
        };

        private static void Commands() {
            Body("Slappy 还有很多命令：");
            ImGui.Spacing();
            if(!ImGui.BeginTable("##introcommands", 2, ImGuiTableFlags.SizingFixedFit)) return;
            foreach(var (command, what) in CommandList) {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextColored(T.Teal, command);
                ImGui.TableNextColumn();
                ImGui.TextColored(T.Soft, what);
            }
            ImGui.EndTable();
        }

        private static void Discord() {
            var s = T.Scale;
            var width = ImGui.GetContentRegionAvail().X;
            ImGui.Dummy(new Vector2(1, 30 * s));
            Centred("加入 Discord 反馈问题、报告 bug 或提建议！", T.Soft);
            Centred("欢迎所有人", T.Soft);
            var draw = ImGui.GetWindowDrawList();
            var at = ImGui.GetCursorScreenPos();
            T.IconText(draw, new Vector2(at.X + width / 2, at.Y + 14 * s), FontAwesomeIcon.Heart, T.Coral, 1.4f);
            ImGui.Dummy(new Vector2(1, 34 * s));
            var size = ImGui.CalcTextSize("Discord") + new Vector2(16 * s, 0);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (width - size.X) / 2);
            if(T.Pill("Discord", T.White, T.DiscordBlue, 32 * s)) Dalamud.Utility.Util.OpenLink(T.DiscordInvite);
            // (and the Ko-Fi, under it)
            ImGui.Dummy(new Vector2(1, 22 * s));
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
            var note = T.KofiTip;
            var lines = ImGui.CalcTextSize(note, false, width * 0.8f);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (width - lines.X) / 2);
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + lines.X + 1);
            ImGui.TextColored(T.Muted, note);
            ImGui.PopTextWrapPos();
            ImGui.PopTextWrapPos();
            ImGui.Dummy(new Vector2(1, 8 * s));
            var kofi = ImGui.CalcTextSize("Ko-Fi") + new Vector2(16 * s, 0);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (width - kofi.X) / 2);
            if(T.Pill("Ko-Fi", T.White, T.KofiOrange, 32 * s)) Dalamud.Utility.Util.OpenLink(T.KofiLink);

            void Centred(string text, Vector4 colour) {
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0, (width - ImGui.CalcTextSize(text).X) / 2));
                ImGui.TextColored(colour, text);
            }
        }
    }
}
