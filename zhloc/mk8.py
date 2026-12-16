#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""第七批：`/slappy` 帮助长串与零散冒号。

`Plugin.cs:970` 是插件唯一的完整命令帮助，整段英文、约 2.2 KB，之前因为
`[Slappy & Grabby]` 前缀被整类跳过。原文从 say_candidates.json 取，不手写。

    python mk8.py      # 生成 zh_map8.tsv
"""
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
SRC_JSON = os.path.join(HERE, 'say_candidates.json')
OUT = os.path.join(HERE, 'zh_map8.tsv')

HELP = (
    "[Slappy & Grabby] /slappy —— 设置窗口。"
    "/slappy leash [类型] —— 手里拿一条锁链。"
    "/slappy leashes —— 谁正被牵着。"
    "/slappy phone —— 手机。"
    "/slappy cpose —— 锁链姿势，或（牵手 / 抱起时）换下一种方式。"
    "/slappy carry —— 抱起你的目标（配对对象或 NPC；最多 4 个），再点他一次：放下。"
    "/slappy carries —— 你正抱着谁。"
    "/slappy kiss 目标 —— 在目标脸上轻轻一吻（会先征求配对对象同意）。"
    "/slappy hug —— 用双臂抱住目标（再次输入：松开）。"
    "/slappy sync（或 animsync）—— 让你周围 DPS 里的所有人动画一起重新开始。"
    "/slappy intro —— 再次播放介绍。"
    "/slappy gpose —— GPose 窗口（你的 GPose 目标会抓取并亲吻；可把姿势导出给 Brio）。"
    "/slappy handhold（或 hold）—— 等同牵手键的开关模式：牵住目标的手，再点他一次：松开。"
    "/slappy yank —— 拽一下你的锁链。"
    "/slappy stop（或 letgo）—— 松开一切。"
    "/slappy unleash —— 从配对对象的锁链上滑脱。"
    "/slappy redress —— 把脱衣键脱下的穿回去。"
    "/slappy dangle —— 让自己四肢松垮。"
    "/slappy dress 目标 —— 请求你的目标（配对对象）重新穿好。"
    "/slappy top <pussy | butthole | mouth> —— DPS：你的进入目标的（需为配对对象）；"
    "/slappy bot <...> —— 对方的进入你的。"
    "/slappy dps —— DPS 的设置（在 GPose 里还能设置谁给谁）。"
    "/slappy fight —— 邀请你的目标（配对对象）对打；/slappy fight leave —— 退出对打。"
    "/slappy on / off / toggle —— 整个插件的开关。"
    "/slappy toys on / off —— 你的玩具（Intiface Central —— 设置的玩具标签页）；"
    "/slappy toys stop —— 所有玩具立刻停下并关闭。"
    "/slappy debug —— 记录日志以便反馈 bug。"
)

# (文件, 行号, 行内序号) -> 译文
T = {
    ('Plugin.cs', 970, 0): HELP,
    ('Carry.cs', 264, 0): '[Slappy & Grabby] {one.Name}：{why}',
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
    print('zh_map8.tsv: %d 条（缺失 %d）' % (len(rows), len(lost)))
    for x in lost:
        print('  缺失', x)


if __name__ == '__main__':
    main()
