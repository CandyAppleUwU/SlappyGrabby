# -*- coding: utf-8 -*-
"""把 zh_map.tsv + zh_fix.tsv 词表批量套用到一整个源码目录（原位替换字面量）。

用法:
    python apply_zh_dir.py <src_dir> <zh_map.tsv> [zh_fix.tsv] [--dry]

输出:
    applied / files touched / residual 统计，并把残留 UI 字面量写到 <src_dir>\\..\\residual1190.tsv
    （列为 文件\t行号\t字面量），供后续补译。
"""
import os
import re
import sys

LIT = re.compile(r'"(?:[^"\\\n]|\\.)*"')
CJK = re.compile(r'[\u4e00-\u9fff]')
SKIP = re.compile(r'^(/|##|https?:|\[Slappy & Grabby\])')
NOISE = re.compile(r'[{}%\\]|^[0-9A-Fa-f]{8}-|^\d+$|^#')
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
    src_dir = sys.argv[1]
    map_path = sys.argv[2]
    fix_path = sys.argv[3] if len(sys.argv) > 3 and not sys.argv[3].startswith('--') else None
    dry = '--dry' in sys.argv

    overrides = dict(read_map(fix_path)) if fix_path else {}
    pairs = [(o, overrides.get(o, n)) for o, n in read_map(map_path)]

    applied_total = 0
    files_touched = 0
    missing = {}
    residual = []

    for root, _dirs, files in os.walk(src_dir):
        for name in sorted(files):
            if not name.endswith('.cs'):
                continue
            path = os.path.join(root, name)
            with open(path, encoding='utf-8') as f:
                text = f.read()
            hit_here = 0
            for old, new in pairs:
                c = text.count(old)
                if c:
                    text = text.replace(old, new)
                    hit_here += c
                else:
                    missing[old] = missing.get(old, 0) + 1
            if hit_here:
                files_touched += 1
                applied_total += hit_here
                if not dry:
                    with open(path, 'w', encoding='utf-8', newline='\n') as f:
                        f.write(text)
            # 残留扫描（用替换后的文本）
            for i, line in enumerate(text.split('\n'), 1):
                for lit in LIT.findall(line):
                    body = lit[1:-1]
                    if not body or CJK.search(body) or SKIP.search(body) or NOISE.search(body):
                        continue
                    if len(body) < 8 or ' ' not in body or not WORDY.search(body):
                        continue
                    residual.append((name, i, lit))

    residual = sorted(set(residual))
    out = os.path.join(os.path.dirname(os.path.abspath(src_dir)), 'residual1190.tsv')
    with open(out, 'w', encoding='utf-8', newline='\n') as f:
        for name, i, lit in residual:
            f.write('%s\t%d\t%s\n' % (name, i, lit))

    absent = [o for o in missing if missing[o] >= 1]
    print('applied=%d occurrences, files_touched=%d, residual=%d lines -> %s'
          % (applied_total, files_touched, len(residual), out))
    print('map entries not found anywhere: %d' % len(absent))


if __name__ == '__main__':
    main()
