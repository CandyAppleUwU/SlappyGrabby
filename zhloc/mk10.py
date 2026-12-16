import io, glob, os
I = r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\GrabbySlappy\GrabbySlappy"
OUT = r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\zhloc\zh_map10.tsv"
T = [
 ('"copy #{index} made but not found"',
  '"复制体 #{index} 已创建但找不到"'),
 ('"the one you lead got stuck {StuckFar:0.#} m+ behind - let go"',
  '"你牵的人被卡在后面 {StuckFar:0.#} 米以上 —— 已松开"'),
 ('"their spot for you is {Vector3.Distance(self.Position, lead.Spot):0.0} m away (over 20)"',
  '"对方给你安排的位置距离 {Vector3.Distance(self.Position, lead.Spot):0.0} 米（超过 20）"'),
 ('"it dropped ({off:0.0} m off, you stood still)"',
  '"已移出（偏离 {off:0.0} 米，你站着没动）"'),
 ('"turned round - swapping hands (your {SideName[h.Side]} -> {SideName[mySide]}, theirs {SideName[ZoneDef.HandSideOf(h.Zone)]} -> {SideName[theirSide]})"',
  '"转过身 —— 交换手（你的 {SideName[h.Side]} -> {SideName[mySide]}，对方的 {SideName[ZoneDef.HandSideOf(h.Zone)]} -> {SideName[theirSide]}）"'),
 ('"{speed:0} / min"',
  '"{speed:0} / 分"'),
]
alltext = ""
for p in glob.glob(I + "\\*.cs"):
    alltext += io.open(p, encoding="utf-8").read()
with io.open(OUT, "w", encoding="utf-8", newline="\n") as f:
    for old, new in T:
        n = alltext.count(old)
        if not n:
            raise SystemExit("missing: " + old)
        f.write("%s\t%s\n" % (old, new))
print("zh_map10.tsv 已写入", len(T), "条")
