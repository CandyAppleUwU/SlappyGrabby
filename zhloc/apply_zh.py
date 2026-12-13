# -*- coding: utf-8 -*-
"""把 zh_map.tsv 词表套用到任意一份反编译源码（原位替换字面量）。

用法:
    python apply_zh.py <目标.cs> <zh_map.tsv> [zh_fix.tsv] [--dry]

替换是「带引号的完整字面量 -> 带引号的完整字面量」精确替换，不会碰标识符。
运行后会打印: 命中条数、未命中条数、仍含英文的 UI 字面量残留（前 40 条）。
"""
import re
import sys

LIT = re.compile(r'"(?:[^"\\\n]|\\.)*"')
CJK = re.compile(r'[\u4e00-\u9fff]')
# 只把这些当「需要人看的 UI 文案」：含空格或句末标点、且不是路径/宏/占位符
SKIP = re.compile(r'^(/|##|https?:|\[Slappy & Grabby\])')
# 噪声：格式串、插值、路径、GUID、纯符号
NOISE = re.compile(r'[{}%\\]|^[0-9A-Fa-f]{8}-|^\d+$|^#')
# 至少要有一个「英文短语」的样子
WORDY = re.compile(r'[A-Za-z]{2,}')


def read_map(path):
    out = []
    with open(path, encoding='utf-8') as f:
        for line in f:
            line = line.rstrip('\n')
            if not line or '\t' not in line:
                continue
            old, new = line.split('\t', 1)
            if old and new and old != new:
                out.append((old, new))
    return out


def main():
    target, map_path = sys.argv[1], sys.argv[2]
    fix_path = sys.argv[3] if len(sys.argv) > 3 and not sys.argv[3].startswith('--') else None
    dry = '--dry' in sys.argv

    with open(target, encoding='utf-8') as f:
        text = f.read()

    overrides = dict(read_map(fix_path)) if fix_path else {}
    pairs = read_map(map_path)
    applied, missing = 0, []
    for old, new in pairs:
        new = overrides.get(old, new)
        if old in text:
            text = text.replace(old, new)
            applied += 1
        else:
            missing.append(old)

    if not dry:
        with open(target, 'w', encoding='utf-8', newline='\n') as f:
            f.write(text)

    # 残留：仍含大量英文的 UI 文案
    residual = []
    for lit in LIT.findall(text):
        body = lit[1:-1]
        if not body or CJK.search(body) or SKIP.search(body) or NOISE.search(body):
            continue
        if len(body) < 8 or ' ' not in body or not WORDY.search(body):
            continue
        residual.append(lit)
    residual = sorted(set(residual))

    print('applied=%d missing=%d residual=%d%s'
          % (applied, len(missing), len(residual), ' (dry)' if dry else ''))
    if residual:
        print('--- residual (first 40) ---')
        for r in residual[:40]:
            print(r)


if __name__ == '__main__':
    main()
