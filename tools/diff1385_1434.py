import os, difflib, sys
a_dir = r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\_upstream1385\SlappyGrabby-main\source"
b_dir = r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\_upstream1434_src\source"
af = set(f for f in os.listdir(a_dir) if f.endswith('.cs'))
bf = set(f for f in os.listdir(b_dir) if f.endswith('.cs'))
out = []
for f in sorted(af | bf):
    if f not in af:
        out.append(f"########## NEW {f}"); continue
    if f not in bf:
        out.append(f"########## DELETED {f}"); continue
    a = open(os.path.join(a_dir, f), encoding='utf-8-sig').read().splitlines()
    b = open(os.path.join(b_dir, f), encoding='utf-8-sig').read().splitlines()
    if a == b: continue
    out.append("=" * 20 + f" {f} ({len(a)} -> {len(b)})")
    for line in difflib.unified_diff(a, b, lineterm='', n=1):
        if line.startswith('---') or line.startswith('+++'): continue
        out.append(line)
open(r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\_tools\diff_1385_1434.txt", 'w', encoding='utf-8').write('\n'.join(out))
print('lines:', len(out))
