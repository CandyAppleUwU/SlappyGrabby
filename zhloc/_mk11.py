# -*- coding: utf-8 -*-
"""生成本轮（m06672 ③）补译的统一词库 zh_map11.tsv。"""
import io

PAIRS = [
    # OptionsWindow — DPS 面板标签
    ("Climax###dpsclimax", "高潮###dpsclimax"),
    ("Cum###dpscum", "射精###dpscum"),
    ("Penis###dpspenis", "阴茎###dpspenis"),
    ("Colour##cum", "颜色##cum"),
    ("Style##cum", "样式##cum"),
    ("Thickness##cum", "浓稠度##cum"),
    ("Amount##cum", "量##cum"),
    ("Distance##cum", "距离##cum"),
    ("Spread##cum", "扩散##cum"),
    ("Toys", "玩具"),
    ("Soft:", "软："),
    ("Balls:", "睾丸："),
    ("Clear##cleartip", "清除##cleartip"),
    ("Default##cleartip", "默认##cleartip"),
    ("Reset##driptip", "重置##driptip"),
    ("Reset##cumtipf", "重置##cumtipf"),
    ("Reset##cumtip", "重置##cumtip"),
    # HandDps — 手部面板
    ("Hands##handdpshead", "手部##handdpshead"),
    ("Left##handspick", "左手##handspick"),
    ("Right##handspick", "右手##handspick"),
    ("Stroking", "抚摸"),
    # Toys
    ("Depth", "深度"),
    ("Status:", "状态："),
    ("Scan##toysscan", "扫描##toysscan"),
    ("Test##toystest", "测试##toystest"),
    # TOGETHER 状态行
    ("on {who}'s {part}", "在 {who} 的{part}上"),
    ("vagina", "阴道"),
    ("You  →  {plugin.NameOf(other)}", "你  →  {plugin.NameOf(other)}"),
    ("{plugin.NameOf(other)}  →  You", "{plugin.NameOf(other)}  →  你"),
    # Physics — 部位名
    ("Skin", "皮肤"),
    ("Hand L", "左手"),
    ("Hand R", "右手"),
    # CarryData — 抱起姿势名
    ("bridal carry", "公主抱"),
    ("piggyback", "背驮"),
    ("lifted in front, legs round the waist", "正面抱起，双腿绕腰"),
    ("over the shoulder", "扛在肩上"),
    ("right under arm", "右腋下夹抱"),
    ("by the legs, down the back", "抓腿，背在背后"),
    ("dragged by the leg", "拖腿"),
    ("on the shoulders", "扛在肩上"),
    ("left under arm", "左腋下夹抱"),
    # ClimaxHeart
    ("Cum", "射精"),
    # DpsDev
    ("Drip", "滴落"),
    ("Flood", "洪流"),
    ("Pussy##driptest", "阴道##driptest"),
    ("Anus##driptest", "后穴##driptest"),
    ("Stop##driptest", "停止##driptest"),
    ("Pussy##stringdrip", "阴道##stringdrip"),
    ("Anus##stringdrip", "后穴##stringdrip"),
    ("Stop##stringdrip", "停止##stringdrip"),
    ("Remove##cumclone", "移除##cumclone"),
    ("Lying##cumclone", "躺姿##cumclone"),
    # GposeProfiles
    ("Editing:", "正在编辑："),
    ("You", "你"),
    # TimelineRec
    ("Target's", "目标的"),
    ("Go", "跳到"),
]

seen = set()
with io.open('zh_map11.tsv', 'w', encoding='utf-8', newline='\n') as f:
    for old, new in PAIRS:
        if old in seen:
            continue
        seen.add(old)
        f.write('"%s"\t"%s"\n' % (old, new))
print('zh_map11.tsv: %d 条' % len(seen))
