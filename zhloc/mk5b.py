#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""第五批：插值串（$"..." 里带 {} 的可见文案）。

原文不手写 —— 直接从 ui_candidates.json 里按 (文件, 行号, 行内序号) 取，
避免手抄时转义/引号出错。译文里的 `{}`、`##` 后的 ImGui id 原样保留。

    python mk5b.py      # 生成 zh_map5.tsv
"""
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
SRC_JSON = os.path.join(HERE, 'ui_candidates.json')
OUT = os.path.join(HERE, 'zh_map5.tsv')

# (文件, 行号, 行内序号) -> 译文
T = {
    ('AutoPair.cs', 232, 0): "自动配对 ({plain.Count(r => r.Status == 0)})###autopairs",
    ('AutoPair.cs', 236, 0): "已配置的自动配对 ({set.Count(r => r.Status == 0)}/{set.Count})###autoconfigured",
    ('AutoPair.cs', 307, 0): "要把 {name} 恢复成你的默认同意设置吗？",

    ('Carry.cs', 348, 0): r"{CarryData.Names[Math.Clamp(one.Kind, 0, CarryData.Names.Length - 1)]}\n单击：换下一种抱法（等同于选中他们后 /slappy cpose）。",
    ('Carry.cs', 356, 0): "放下 {one.Name}",

    ('DevWindow.cs', 219, 0): "下面所有 {name} 设置都改成和 {editNames[m]} 一样。",
    ('DevWindow.cs', 250, 0): "{raceKey}：镜头向上##phrace",
    ('DevWindow.cs', 251, 0): "{raceKey}：镜头在画面里向右##phrace",
    ('DevWindow.cs', 299, 0): "{name}：手中的手机###phhand",
    ('DevWindow.cs', 307, 0): "{name}：手和手臂###pharm",
    ('DevWindow.cs', 320, 0): "{name}：手腕和扭转（手臂不动）###phwrist",
    ('DevWindow.cs', 328, 0): "{name}：头和眼睛###phlook",
    ('DevWindow.cs', 340, 0): "重置 {name}##phone",
    ('DevWindow.cs', 344, 0): "把 {name} 的所有设置恢复默认（其他模式保持不变）。",
    ('DevWindow.cs', 493, 0): "锁链长度现在是：{1.314f * config.LeashSize:0.00} m",
    ('DevWindow.cs', 568, 0): "掌心朝上##roll{hand}",
    ('DevWindow.cs', 571, 0): "手腕向上弯##up{hand}",
    ('DevWindow.cs', 573, 0): "手腕向内弯##in{hand}",
    ('DevWindow.cs', 619, 0): "手柄圈更短 / 更长（现在 {21.5f * config.LeashHandleLength:0} cm）。",
    ('DevWindow.cs', 622, 0): "手柄圈更窄 / 更宽（现在宽 {8.5f * config.LeashHandleWidth:0.0} cm）。",
    ('DevWindow.cs', 764, 0): "有些挂点比链条能够到的还远（{chain:0.00} m）—— 会被拉长。",

    ('Dps.cs', 269, 0): "{NameOf(who)} 的插进你的 {DpsNames[which]}",
    ('Dps.cs', 269, 1): "你的插进 {NameOf(who)} 的 {DpsNames[which]}",
    ('Dps.cs', 273, 0): "你用你的 {DpsNames[which]} 手指 {NameOf(who)}",
    ('Dps.cs', 273, 1): "{NameOf(who)} 用他们的 {DpsNames[which]} 手指你",
    ('Dps.cs', 283, 0): "你用你的 {DpsNames[which]} 手指自己",
    ('Dps.cs', 283, 1): "你自己的插进你的 {DpsNames[which]}",
    ('Dps.cs', 405, 0): "- {NameOf(m.Target)} 拒绝了。",
    ('Dps.cs', 406, 0): "- {NameOf(m.Target)} 没有回应。",
    ('Dps.cs', 518, 0): "想用他们的 {spotName} 手指你（DPS）。",
    ('Dps.cs', 518, 1): "想让你用你的 {spotName} 手指他们（DPS）。",
    ('Dps.cs', 519, 0): "想让你的插进他们的 {spotName}（DPS）。",
    ('Dps.cs', 519, 1): "想把他们的插进你的 {spotName}（DPS）。",
    ('Dps.cs', 1159, 0): "在自己角色身上点一下你的 {DpsNames[which]}（Esc：取消）",

    ('FightDraw.cs', 178, 0): r"治疗 [{FightKeyNames[which]}]\n+{FightHealBy} 生命 —— 每 {FightHealCooldown:0} 秒。",
    ('FightDraw.cs', 179, 0): r"格挡 [{FightKeyNames[which]}] —— 按住\n伤害大幅减少，也不会被打断。格挡时不能攻击。",
    ('FightDraw.cs', 183, 0): r"\n{move.Stagger * 100:0}% 造成硬直：{FightStaggerTime:0} 秒内不能移动或攻击。",
    ('FightDraw.cs', 242, 0): "起身（{Math.Ceiling(wait):0}）###fightrevive",

    ('GPose.cs', 174, 0): "保存失败（{ex.GetType().Name}）。",
    ('GPose.cs', 249, 0): "{plugin.GposeActorName(plugin.gposeEditing)} 自己的设置（仅 GPose）",
    ('GPose.cs', 276, 0): "以这个身份抓取和亲吻：{plugin.NameOf(me.Address)}",
    ('GPose.cs', 288, 0): "导出姿势##gposeexport{who}",
    ('GPose.cs', 290, 0): "放手##gposeletgo{who}",

    ('HandSigns.cs', 342, 0): "已载入 {count} 个手势。",
    ('Hands.cs', 525, 0): "群体抓取：上下镜像（{ComboLabel(config.UpDownMirrorKey)} 切回）",
    ('Hands.cs', 568, 0): "手已锁定（{ComboLabel(config.HandLockKey)} 放开）",
    ('Hands.cs', 3011, 1): "{measuredDepth * rootScale.Y * 100:0.0} cm 深",

    ('IntroWindow.cs', 140, 0): "自动拒绝##introdeny{label}",

    ('Leash.cs', 444, 0): "{NameOf(now.Line.Actor)} 的锁链：{now.Line.Length * 100:0}%  （Ctrl + 滚轮）",
    ('Leash.cs', 450, 0): "{NameOf(shown.Line.Actor)} 的锁链：{shown.Line.Length * 100:0}%  （Ctrl + 滚轮）",
    ('LeashActor.cs', 460, 0): "Slappy 锁链（{skin}）",
    ('LeashConsent.cs', 178, 0): "想把你挂到他们的 {what} 上 —— 挂上后他们会带着你的角色走（/slappy unleash 可以卸下）。",
    ('LeashSpot.cs', 85, 0): "{NameOf(line.Actor)} 的挂点外移：{line.SpotOut * 100:0} cm  （Ctrl + 滚轮）",
    ('LeashWindow.cs', 274, 0): "挂点收回去##poseleashclip{i}",

    ('LineUp.cs', 264, 0): "{NameOf(job.Partner)} 的身体没有柱状骨骼 —— 或者你的身体没有 {DpsNames[job.Which]} 骨骼。",
    ('LineUp.cs', 264, 1): "你的身体没有柱状骨骼 —— 或者 {NameOf(job.Partner)} 的身体没有 {DpsNames[job.Which]} 骨骼。",

    ('OptionsWindow.cs', 205, 0): "自动拒绝##autodeny{id}",
    ('OptionsWindow.cs', 651, 0): "张开##holeopens{which}",
    ('OptionsWindow.cs', 656, 0): "撑开后保持张开##holegapes{which}",
    ('OptionsWindow.cs', 697, 0): "在自己身上点它……（Esc）###dpsset{i}",
    ('OptionsWindow.cs', 697, 1): "点一下它的位置###dpsset{i}",
    ('OptionsWindow.cs', 699, 0): "然后在你自己的角色身上点一下你的 {DpsNames[i]}：起点会放在那里。",
    ('OptionsWindow.cs', 701, 0): "清除##dpsclear{i}",
    ('OptionsWindow.cs', 708, 0): "进出##dps{i}",
    ('OptionsWindow.cs', 712, 0): "左 / 右##dpsstart{i}",
    ('OptionsWindow.cs', 714, 0): "上 / 下##dpsstart{i}",
    ('OptionsWindow.cs', 716, 0): "前 / 后##dpsstart{i}",
    ('OptionsWindow.cs', 722, 0): "末端有多远##dpsmid{i}",
    ('OptionsWindow.cs', 725, 0): "左 / 右##dpsmid{i}",
    ('OptionsWindow.cs', 727, 0): "上 / 下##dpsmid{i}",
    ('OptionsWindow.cs', 729, 0): "前 / 后##dpsmid{i}",
    ('OptionsWindow.cs', 735, 0): "左 / 右##dpsin{i}",
    ('OptionsWindow.cs', 737, 0): "上 / 下##dpsin{i}",
    ('OptionsWindow.cs', 739, 0): "前 / 后##dpsin{i}",
    ('OptionsWindow.cs', 963, 0): "和 {PieceName(goesWith)} 一起脱",
    ('OptionsWindow.cs', 966, 0): "和 {pieceName} 一起脱",

    ('Plugin.cs', 1061, 0): "Slappy & Grabby：{name} 失败。",
    ('ServerInfoBar.cs', 41, 0): "Slappy & Grabby：附近有 {near} 对已配对",

    ('SettingsWindow.cs', 283, 0): "/slappy bot：你目标的插进你的 {DpsNames[which]}",
    ('SettingsWindow.cs', 283, 1): "/slappy top：你的插进你目标的 {DpsNames[which]}",
    ('SettingsWindow.cs', 381, 0): "整个插件的开关。（版本 {BuildVersion}）",
    ('SettingsWindow.cs', 625, 0): "在 {who} 的锁链上",
    ('SettingsWindow.cs', 625, 1): "牵着 {who} 的手",
    ('SettingsWindow.cs', 677, 0): "{inside * 100f:0.0} cm 深",
    ('SettingsWindow.cs', 1037, 0): "清除##clear{which}",
    ('SettingsWindow.cs', 1039, 0): "重置##reset{which}",
    ('SettingsWindow.cs', 1046, 0): "隐藏界面##hidenote{which}",
    ('SettingsWindow.cs', 1270, 0): "手指动作 {speed:0} 次/分",

    ('Sync.cs', 584, 0): "直接配对（{config.SyncPairs.Count}）###directpairs",
    ('Sync.cs', 670, 0): "要把 {(pair.Note.Length > 0 ? pair.Note : FormatUid(pair.Uid))} 从配对里移除吗？",
    ('Sync.cs', 734, 0): "同步连接中断：{job.Exception?.GetBaseException().Message}",
    ('Sync.cs', 735, 0): "同步发送停止：{job.Exception?.GetBaseException().Message}",
    ('Sync.cs', 744, 0): "同步连接：{ex.Message}",
    ('Sync.cs', 750, 0): "未连接 —— {seconds:0} 秒后重试",

    ('TimelineRec.cs', 374, 0): "帧 {frame} / {frames}   （{time:0.00} 秒 / 共 {length:0.00} 秒）",
    ('TimelineRec.cs', 441, 0): "录制中：{recording.SeenCount} / {recording.Frames} 帧 —— 让它播完。",
    ('TimelineRec.cs', 447, 0): "已录制：{rec.SeenCount} / {rec.Frames} 帧",
    ('TimelineRec.cs', 459, 0): "在第 {frame} 帧打点",

    ('Toys.cs', 178, 0): "Intiface Central 的服务器地址 —— 就是它 Server 标签页显示的那个。通常是 {DefaultToysUrl}",
    ('Toys.cs', 229, 0): "已取用##toys{id}taken",
    ('Toys.cs', 232, 0): "已给予##toys{id}given",

    ('TuningWindow.cs', 206, 0): "翻身：臀 {config.FlipHeightButt:0} cm，胸 {config.FlipHeightBreasts:0} cm，混合 {config.FlipBlend:0} cm，放手转向 {config.FaceAwayAngle:0} 度，越过手臂 {config.LetGoPast:0}%",
    ('TuningWindow.cs', 223, 0): "拇指：张开 {config.ThumbSpread:0}，抬起 {config.ThumbLift:0}，扭转 {config.ThumbTwist:0}，弯曲方向 {config.ThumbHinge:0}，",
    ('TuningWindow.cs', 224, 0): "基础弯曲 {config.ThumbBaseBend:0}",
    ('TuningWindow.cs', 245, 0): "肘部：外 {config.ElbowOut:0.##}，下 {config.ElbowDown:0.##}，后 {config.ElbowBack:0.##}，转向 {config.ElbowTurn:0}，",
    ('TuningWindow.cs', 246, 0): "避让身体 {config.AvoidBody}，手臂粗细 {config.ArmClearance:0.##}，速度 {config.ElbowEase:0}",
    ('TuningWindow.cs', 283, 0): "手：距离 {config.HandDistance * 100:0.#} cm，手指蜷曲 {config.FingerCurl:0}，拇指蜷曲 {config.ThumbCurl:0}，",
    ('TuningWindow.cs', 284, 0): "掌心转向 {config.PalmTurn:0}，肘部下垂 {config.ElbowDrop:0.##}，阴茎粗细 {config.PenisRadius * 200:0.#} cm，翻转掌心 {config.FlipPalm}",
    ('TuningWindow.cs', 307, 0): "复制数值##{name}",

    ('Undress.cs', 361, 0): "想脱掉你{UndressName(part.Slot)}的一部分（你 mod 的选项 —— /slappy redress 可以穿回去）。",
    ('Undress.cs', 362, 0): "想脱掉你的{UndressName(asking.Slot)}（Glamourer —— /slappy redress 可以穿回去）。",
}


def main():
    cands = json.load(open(SRC_JSON, encoding='utf-8'))
    # 同一 (文件, 行号) 内按出现顺序编号
    idx, seen = [], {}
    for c in cands:
        k = (c['f'], c['l'])
        i = seen.get(k, 0)
        seen[k] = i + 1
        idx.append((k, i, c['s']))

    rows, lost = [], []
    for (f, l, i), new in T.items():
        hit = [s for (k, j, s) in idx if k == (f, l) and j == i]
        if not hit:
            lost.append('%s:%d#%d' % (f, l, i))
            continue
        rows.append((hit[0], new))

    with open(OUT, 'w', encoding='utf-8', newline='\n') as fh:
        for old, new in rows:
            fh.write('"%s"\t"%s"\n' % (old, new))
    print('zh_map5.tsv: %d 条（缺失 %d）' % (len(rows), len(lost)))
    for x in lost:
        print('  缺失', x)


if __name__ == '__main__':
    main()
