import io
I = r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\GrabbySlappy\GrabbySlappy"
OUT = r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\zhloc\zh_map9.tsv"
T = [
 ("SettingsWindow.cs", '"SYNC ({near})"', '"同步 ({near})"'),
 ("SettingsWindow.cs", '"Connected  \u00b7  {plugin.onlineText}"', '"已连接  \u00b7  {plugin.onlineText}"'),
 ("IntroWindow.cs", '"Skip ({Math.Ceiling(left):0})"', '"跳过 ({Math.Ceiling(left):0})"'),
]
with io.open(OUT, "w", encoding="utf-8", newline="\n") as f:
    for fn, old, new in T:
        if old not in io.open(I + "\\" + fn, encoding="utf-8").read():
            raise SystemExit("missing " + fn + " " + old)
        f.write("%s\t%s\n" % (old, new))
print("zh_map9.tsv 已重写", len(T), "条（两列）")
