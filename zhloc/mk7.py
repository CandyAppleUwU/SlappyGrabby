#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""第六批：聊天消息（`[Slappy & Grabby] ...` 形式的 Say / Chat.Print）。

这批之前被 zh.py 的 SKIP_HEAD 整类跳过（`^\[`），所以从未进过词库。
原文同样不手写 —— 从 say_candidates.json 按 (文件, 行号, 行内序号) 取。

字面量内部还含 `"` 的（三元分支、string.Join 分隔符、跨行拼接）无法用
`"原文"` 形式匹配，那几条直接改源码，不在这里。

    python mk7.py      # 生成 zh_map7.tsv
"""
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
SRC_JSON = os.path.join(HERE, 'say_candidates.json')
OUT = os.path.join(HERE, 'zh_map7.tsv')

# (文件, 行号, 行内序号) -> 译文；`{}`、`/slappy xxx` 原样保留
T = {
    # ---- Carry ----
    ('Carry.cs', 218, 0): '[Slappy & Grabby] 你已经抱着 {CarryMost} 了 —— 先放下一个（/slappy carries）。',
    ('Carry.cs', 228, 0): '[Slappy & Grabby] 正抱着你的复制体：{CarryData.Names[copy.Kind]}。/slappy cpose：换一种抱法。/slappy carry 再点他一次：放下。',
    ('Carry.cs', 236, 0): '[Slappy & Grabby] 正抱着 {npc.Name}：{CarryData.Names[npc.Kind]}。/slappy cpose：换一种抱法。/slappy carry 再点他一次：放下。',
    ('Carry.cs', 241, 0): '[Slappy & Grabby] 抱不起 {NameOf(who)}：{why}',
    ('Carry.cs', 245, 0): '[Slappy & Grabby] {NameOf(who)} 在请求抱你 —— 先回应那个。',
    ('Carry.cs', 247, 0): '[Slappy & Grabby] 已向 {asked.Name} 发出请求 —— 对方同意后你就能抱他。/slappy carry 再点他一次：取消。',
    ('Carry.cs', 271, 0): '[Slappy & Grabby] 抱起：{why}',
    ('Carry.cs', 464, 0): '[Slappy & Grabby] {one.Name} 同意了 —— 你抱起了他：{CarryData.Names[one.Kind]}。/slappy cpose（选中他）或在 /slappy carries 里点他的名字：换一种抱法。',
    ('Carry.cs', 494, 0): '[Slappy & Grabby] {NameOf(remote.Owner)} 抱着你。/slappy carry 能让你下来。',

    # ---- ClimaxCapture ----
    ('ClimaxCapture.cs', 36, 0): '[Slappy & Grabby] 开始取样（最多一分钟）—— 再输入 /slappy capture 停止。',

    # ---- Dps ----
    ('Dps.cs', 248, 0): "[Slappy & Grabby] {NameOf(who)} 的身体没有可弯曲的柱体骨骼 —— /slappy top 是你的进入他的。",
    ('Dps.cs', 257, 0): "[Slappy & Grabby] 无法和 {NameOf(who)} 进行：{why}",
    ('Dps.cs', 261, 0): "[Slappy & Grabby] {NameOf(who)} 关掉了 DPS —— 或者不在这个版本上。",
    ('Dps.cs', 285, 0): "[Slappy & Grabby] DPS：{what} —— 会先征求对方同意，除非对方已经为你勾选了 DPS。/slappy stop 结束。",
    ('Dps.cs', 302, 0): "[Slappy & Grabby] {NameOf(m.Target)} 没有为 DPS 设置 {DpsNames[hole]}。",
    ('Dps.cs', 309, 0): "[Slappy & Grabby] 你的身体没有露出来的阴茎可以放进去。",
    ('Dps.cs', 309, 1): "[Slappy & Grabby] {NameOf(giver)} 的身体没有露出来的阴茎可以放进去。",
    ('Dps.cs', 452, 0): "[Slappy & Grabby] DPS：{NameOf(remote.Owner)} 正用 {DpsNames[hole]} 指着你。/slappy stop 结束。",
    ('Dps.cs', 453, 0): "[Slappy & Grabby] DPS：你正用 {DpsNames[hole]} 指着 {NameOf(remote.Owner)}。/slappy stop 结束。",
    ('Dps.cs', 454, 0): "[Slappy & Grabby] DPS：{NameOf(remote.Owner)} 让你的进入他的 {DpsNames[hole]}。/slappy stop 结束。",
    ('Dps.cs', 455, 0): "[Slappy & Grabby] DPS：{NameOf(remote.Owner)} 的进入你的 {DpsNames[hole]}。/slappy stop 结束。",
    ('Dps.cs', 1112, 0): "[Slappy & Grabby] DPS：已录制（{text.Length / 1024} KB）—— 已复制到剪贴板，并保存到 {path}",
    ('Dps.cs', 1113, 0): "[Slappy & Grabby] DPS：录制保存失败 —— {ex.Message}",
    ('Dps.cs', 1216, 0): "[Slappy & Grabby] 你的 {DpsNames[which]} 已设置好。",

    # ---- DpsDev ----
    ('DpsDev.cs', 35, 0): "[Slappy & Grabby] 请先设置小穴的洞（Configure Holes）",
    ('DpsDev.cs', 37, 0): "[Slappy & Grabby] 请先设置肛门的洞（Configure Holes）",

    # ---- DpsPresets ----
    ('DpsPresets.cs', 72, 0): "[Slappy & Grabby] 预设 \\\"{preset.Name}\\\"：其中有 {missing} 个配对对象（按名字）不在场。",
    ('DpsPresets.cs', 75, 0): "[Slappy & Grabby] DPS 预设 \\\"{preset.Name}\\\" 已载入。",
    ('DpsPresets.cs', 125, 0): "[Slappy & Grabby] DPS 预设 \\\"{name}\\\" 已保存。",
    ('DpsPresets.cs', 147, 0): "[Slappy & Grabby] DPS 预设 \\\"{gone}\\\" 已删除。",

    # ---- FaceRecord ----
    ('FaceRecord.cs', 29, 0): "[Slappy & Grabby] 表情记录：打不开文件 —— {e.Message}",
    ('FaceRecord.cs', 45, 0): "[Slappy & Grabby] 表情记录已关闭：{what}",

    # ---- Fight ----
    ('Fight.cs', 158, 0): "[Slappy & Grabby] 无法邀请 {NameOf(who)}：{why}",
    ('Fight.cs', 161, 0): "[Slappy & Grabby] {NameOf(who)} 已经在你的对打里了。",
    ('Fight.cs', 352, 0): "[Slappy & Grabby] {NameOf(left.Owner)} 退出了对打。",
    ('Fight.cs', 610, 0): "[Slappy & Grabby] {NameOf(remote.Owner)} 被击倒了！",

    # ---- FightDraw ----
    ('FightDraw.cs', 216, 0): "[Slappy & Grabby] 你正在和 {name} 对打！按键 1-5 和 F，或用对打条。/slappy fight leave 让你退出。",

    # ---- FloorDebug ----
    ('FloorDebug.cs', 20, 0): "[Slappy & Grabby] 地面调试已开启 —— 绿色：游戏认为你站的位置，蓝色：世界的真实地面，粉色：精液落点。/slappy test floor 再次输入：关闭",
    ('FloorDebug.cs', 20, 1): "[Slappy & Grabby] 地面调试已关闭",

    # ---- FreezeTest ----
    ('FreezeTest.cs', 33, 0): "[Slappy & Grabby] 冻结测试：请先选中另一名玩家",
    ('FreezeTest.cs', 41, 0): "[Slappy & Grabby] 冻结测试：找不到游戏的设置位置/朝向函数",
    ('FreezeTest.cs', 60, 0): "[Slappy & Grabby] 冻结测试：{frozenName} 已冻结 —— 让他走动看看（再输入 /slappy freeze 停止）",
    ('FreezeTest.cs', 71, 0): "[Slappy & Grabby] 冻结测试 {why}：共拦下 {blockedMovesAll} 次位置、{blockedTurnsAll} 次朝向更新",

    # ---- GposeProfiles ----
    ('GposeProfiles.cs', 92, 0): "[Slappy & Grabby] 当前不在 GPose 中",

    # ---- HandConsent / HoldHands ----
    ('HandConsent.cs', 108, 0): "[Slappy & Grabby] {NameOf(real)} 拒绝牵手。",
    ('HoldHandsKey.cs', 117, 0): "[Slappy & Grabby] 已向 {NameOf(pick)} 请求牵手 —— 等待对方同意。",
    ('HoldHandsWindow.cs', 167, 0): "[Slappy & Grabby] 已向 {NameOf(who)} 请求牵手 —— 等待对方同意。",

    # ---- HoldPoses ----
    ('HoldPoses.cs', 114, 0): "[Slappy & Grabby] 牵手：{HoldName(SideKinds[0], false).ToLowerInvariant()}。",
    ('HoldPoses.cs', 121, 0): "[Slappy & Grabby] 牵手：{name}。",

    # ---- Kiss ----
    ('Kiss.cs', 127, 0): "[Slappy & Grabby] 正在向 {NameOf(kissTimedOn)} 请求亲吻……",
    ('Kiss.cs', 301, 0): "[Slappy & Grabby] {NameOf(mineNow.Actor)} 拒绝亲吻。",

    # ---- Leash 家族 ----
    ('Leash.cs', 633, 0): "[Slappy & Grabby] 靠近 {NameOf(who)} 才能把锁链扣上。",
    ('Leash.cs', 930, 0): "[Slappy & Grabby] {NameOf(who)} 刚刚拒绝了 —— 等一会儿再说。",
    ('LeashConsent.cs', 122, 0): "[Slappy & Grabby] {NameOf(line.Actor)} 接受了你的锁链。",
    ('LeashConsent.cs', 131, 0): "[Slappy & Grabby] {NameOf(line.Actor)} 拒绝了你的锁链。",
    ('LeashConsent.cs', 212, 0): "[Slappy & Grabby] 已向 {NameOf(who)} 请求 —— 等待对方接受你的锁链。",
    ('LeashWindow.cs', 168, 0): "[Slappy & Grabby] {NameOf(line.Actor)} 已从你的锁链上脱离。",

    # ---- LineUp ----
    ('LineUp.cs', 77, 0): "[Slappy & Grabby] 已同步：DPS 中的 {who.Count} 人一起重新开始。",
    ('LineUp.cs', 136, 0): "[Slappy & Grabby] 正在把你和 {NameOf(who)} 对齐……",
    ('LineUp.cs', 325, 0): "[Slappy & Grabby] 对齐失败：{why} DPS 就按你现在的位置开始。",

    # ---- MountRelease ----
    ('MountRelease.cs', 45, 0): "[Slappy & Grabby] 你骑上了坐骑 —— 松开了 {names}。",
    ('MountRelease.cs', 46, 0): "[Slappy & Grabby] {names} 骑上了坐骑 —— 松开了。",

    # ---- PartialUndress ----
    ('PartialUndress.cs', 531, 0): "[Slappy & Grabby] 你的角色现在不在 —— 什么都没脱下来。",
    ('PartialUndress.cs', 537, 0): "[Slappy & Grabby] 那个 mod 在此期间变了 —— 什么都没脱下来。",
    ('PartialUndress.cs', 543, 0): "[Slappy & Grabby] 你的 {UndressName(part.Slot)} 那一部分已经脱掉了。",
    ('PartialUndress.cs', 552, 0): "[Slappy & Grabby] 另一个插件正在设置那个 mod —— 什么都没脱下来。",
    ('PartialUndress.cs', 564, 0): "[Slappy & Grabby] 你的 Penumbra 版本太旧，无法只切换那个 mod 的那一个选项 —— 什么都没脱下来。",
    ('PartialUndress.cs', 585, 0): "[Slappy & Grabby] Penumbra 无法切换那个 mod 选项（代码 {result}）—— 什么都没脱下来。",
    ('PartialUndress.cs', 598, 0): "[Slappy & Grabby] Penumbra 没有切换那个 mod 选项 —— 什么都没脱下来。",
    ('PartialUndress.cs', 607, 0): "[Slappy & Grabby] 你的 {UndressName(part.Slot)} 有一部分脱掉了（{by}）—— /slappy redress 可以把全部穿回去。",
    ('PartialUndress.cs', 610, 0): "[Slappy & Grabby] 部分脱衣需要 Penumbra —— 它不在（或版本太旧）。",

    # ---- PenisTipPick ----
    ('PenisTipPick.cs', 92, 0): "[Slappy & Grabby] 你的阴茎顶端已设置好 —— 滴落会从那里出来。",

    # ---- Plugin ----
    ('Plugin.cs', 871, 0): "[Slappy & Grabby] 现在不行",
    ('Plugin.cs', 876, 0): "[Slappy & Grabby] \\\"肚子会装满\\\" 已关闭（DPS 窗口 → 肛门）",
    ('Plugin.cs', 880, 0): "[Slappy & Grabby] 你的肚子满了 —— /slappy test pushout（或爱心上的 Push out）可以放出来",
    ('Plugin.cs', 884, 0): "[Slappy & Grabby] 现在挤不出来 —— 肛门设置好了吗（Configure Holes）？",
    ('Plugin.cs', 896, 0): "[Slappy & Grabby] 全部清理干净了",
    ('Plugin.cs', 900, 0): "[Slappy & Grabby] 没有启用阴茎",
    ('Plugin.cs', 901, 0): "[Slappy & Grabby] 那个是软垂的模型 —— 只对勃起的模型有效",
    ('Plugin.cs', 903, 0): "[Slappy & Grabby] /slappy penis 0-100（0 软，100 硬）",
    ('Plugin.cs', 904, 0): "[Slappy & Grabby] 阴茎硬度 {hard:0}%",
    ('Plugin.cs', 909, 0): "[Slappy & Grabby] 软的 —— 摸一下它（或 /slappy hard）会让它变硬",
    ('Plugin.cs', 910, 0): "[Slappy & Grabby] 硬",
    ('Plugin.cs', 914, 0): "[Slappy & Grabby] 已把你清理干净 —— /slappy clean 清理周围的一切",
    ('Plugin.cs', 924, 0): "[Slappy & Grabby] 开发者工具已开启（/slappy dev）。",

    # ---- RemoteHands ----
    ('RemoteHands.cs', 491, 0): "[Slappy & Grabby] {NameOf(line.Actor)} 松开了所有 —— 从你的锁链上脱离。",

    # ---- SkeletonFinder ----
    ('SkeletonFinder.cs', 15, 0): "[Slappy & Grabby] 正在统计每种怪物骨架的骨骼数 —— 稍等……",
    ('SkeletonFinder.cs', 39, 0): "[Slappy & Grabby] 统计失败：{ex.Message}",

    # ---- TimelineRec ----
    ('TimelineRec.cs', 222, 0): "[Slappy & Grabby] 没有正在播放的内容可录。",
    ('TimelineRec.cs', 223, 0): "[Slappy & Grabby] 读不到那个动画的帧。",
    ('TimelineRec.cs', 253, 0): "[Slappy & Grabby] 正在录制你们两人（一起重新开始）：让它完整播一遍。",
    ('TimelineRec.cs', 254, 0): "[Slappy & Grabby] 录制中：让它完整播一遍。",
    ('TimelineRec.cs', 272, 0): "[Slappy & Grabby] 已录制 {rec.SeenCount}/{rec.Frames} 帧 —— 已保存。",
    ('TimelineRec.cs', 288, 0): "[Slappy & Grabby] 已录下全部 {rec.Frames} 帧 —— 已保存。现在可以给它打关键帧了。",

    # ---- Toys ----
    ('Toys.cs', 141, 0): "[Slappy & Grabby] 玩具已停止并关闭 —— /slappy toys on 可以重新开启。",
    ('Toys.cs', 149, 0): "[Slappy & Grabby] 玩具已开启 —— 正在连接 {config.ToysUrl} 上的 Intiface Central（它必须正在运行，且服务器已启动）。",
    ('Toys.cs', 155, 0): "[Slappy & Grabby] 玩具已关闭。",

    # ---- Undress ----
    ('Undress.cs', 49, 0): "[Slappy & Grabby] 还在找你手下的那件 —— 稍等。",
    ('Undress.cs', 61, 0): "[Slappy & Grabby] 只有你自己和你的配对对象可以脱衣。",
    ('Undress.cs', 67, 0): "[Slappy & Grabby] 已请求 {NameOf(who)} 脱下 {UndressName(slot)}。",
    ('Undress.cs', 80, 0): "[Slappy & Grabby] 只有你自己和你的配对对象可以重新穿衣。",
    ('Undress.cs', 86, 0): "[Slappy & Grabby] 已请求 {NameOf(who)} 重新穿好。",
    ('Undress.cs', 177, 0): "[Slappy & Grabby] {UndressName(slot)} 没有设置任何要脱下的东西（齿轮里的脱衣标签页）。",
    ('Undress.cs', 186, 0): "[Slappy & Grabby] Glamourer 无法脱下你的 {UndressName(slot)}（代码 {result}）。",
    ('Undress.cs', 253, 0): "[Slappy & Grabby] Glamourer 无法穿回去（代码 {result}）—— 用它自己的还原就行。",
    ('Undress.cs', 268, 0): "[Slappy & Grabby] Glamourer 无法给 {NameOf(who)} 穿回去（代码 {result}）。",
}


def main():
    cands = json.load(open(SRC_JSON, encoding='utf-8'))
    idx = {(c['f'], c['l'], c['i']): c['s'] for c in cands}
    rows, lost = [], []
    for key, new in T.items():
        old = idx.get(key)
        if old is None:
            lost.append(key)
            continue
        rows.append((old, new))
    with open(OUT, 'w', encoding='utf-8', newline='\n') as fh:
        for old, new in rows:
            fh.write('"%s"\t"%s"\n' % (old, new))
    print('zh_map7.tsv: %d 条（缺失 %d）' % (len(rows), len(lost)))
    for x in lost:
        print('  缺失', x)


if __name__ == '__main__':
    main()
