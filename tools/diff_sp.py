#!/usr/bin/env python3
"""对比 1190 官方源码与 1190 SP 工程：忽略纯汉化差异（字符串正文与注释），列出 SP 的代码改动。"""
import os
import re
import sys
import difflib

plain = r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\_src1190_plain"
sp = r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\GrabbySlappy\GrabbySlappy"


def norm(line: str) -> str:
    """代码骨架：字符串正文 -> #，插值 {..} 保留，行内注释丢弃。"""
    out = []
    i = 0
    n = len(line)
    in_str = False
    interp = 0
    esc = False
    while i < n:
        ch = line[i]
        if in_str:
            if esc:
                esc = False
                out.append('#' if interp == 0 else ch)
            elif ch == '\\':
                esc = True
                out.append('#')
            elif interp == 0 and ch == '"':
                in_str = False
                out.append(ch)
            elif ch == '{':
                if i + 1 < n and line[i + 1] == '{' and interp == 0:
                    i += 1
                    out.append('#')
                elif interp == 0:
                    interp += 1
                    out.append('{')
                else:
                    interp += 1
                    out.append(ch)
            elif ch == '}' and interp > 0:
                interp -= 1
                out.append('}')
            elif interp > 0:
                out.append(ch)
            else:
                out.append('#')
        else:
            if ch == '/' and i + 1 < n and line[i + 1] == '/':
                break  # 行内注释丢弃
            if ch == '"':
                in_str = True
            out.append(ch)
        i += 1
    return ''.join(out).rstrip()


def main():
    only = sys.argv[1] if len(sys.argv) > 1 else None
    files = sorted(f for f in os.listdir(plain) if f.endswith(".cs"))
    tot = 0
    summary = []
    for f in files:
        a = open(os.path.join(plain, f), encoding="utf-8-sig").read().splitlines()
        bpath = os.path.join(sp, f)
        if not os.path.exists(bpath):
            continue
        b = open(bpath, encoding="utf-8-sig").read().splitlines()
        na = [norm(x) for x in a]
        nb = [norm(x) for x in b]
        if na == nb:
            continue
        changes = []
        for tag, i1, i2, j1, j2 in difflib.SequenceMatcher(None, na, nb, autojunk=False).get_opcodes():
            if tag == "equal":
                continue
            changes.append((tag, i1, i2, j1, j2))
        if not changes:
            continue
        summary.append((f, len(changes)))
        if only and only.lower() not in f.lower():
            continue
        print(f"===== {f} : {len(changes)} 处代码级差异 =====")
        for tag, i1, i2, j1, j2 in changes:
            print(f"  @@ {tag} 原 {i1+1}-{i2} -> SP {j1+1}-{j2}")
            for x in a[i1:i2]:
                print(f"    - {x.strip()[:220]}")
            for x in b[j1:j2]:
                print(f"    + {x.strip()[:220]}")
        tot += len(changes)
    print("\n--- 汇总 ---")
    for f, c in summary:
        print(f"{c:4d}  {f}")
    print(f"TOTAL code-level changes: {tot}")


if __name__ == "__main__":
    main()
