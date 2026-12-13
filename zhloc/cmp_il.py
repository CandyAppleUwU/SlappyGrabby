# -*- coding: utf-8 -*-
"""比较两段 IL 文本的指令序列相似度（忽略偏移、token、局部变量槽差异）。

用法: python cmp_il.py a.txt b.txt
"""
import difflib
import re
import sys

OFFSET = re.compile(r'^\s*IL_[0-9A-Fa-f]{4}: ')
TARGET = re.compile(r'\bIL_[0-9A-Fa-f]{4}\b')


def norm(path):
    out = []
    with open(path, encoding='utf-8') as f:
        for line in f:
            line = line.rstrip()
            if not line or line.lstrip().startswith('//'):
                continue
            line = OFFSET.sub('', line)
            if not line.strip():
                continue
            line = TARGET.sub('IL_x', line)
            line = re.sub(r'\s+', ' ', line).strip()
            out.append(line)
    return out


def main():
    a, b = norm(sys.argv[1]), norm(sys.argv[2])
    sm = difflib.SequenceMatcher(None, a, b, autojunk=False)
    same = sum(k for t, i1, i2, j1, j2 in sm.get_opcodes() if t == 'equal'
               for k in [i2 - i1])
    print('A=%d B=%d equal=%d ratio=%.4f' % (len(a), len(b), same, sm.ratio()))
    shown = 0
    for tag, i1, i2, j1, j2 in sm.get_opcodes():
        if tag == 'equal' or shown >= 40:
            continue
        print('--- %s A[%d:%d] B[%d:%d]' % (tag, i1, i2, j1, j2))
        for x in a[i1:i2][:6]:
            print('  - ' + x)
        for y in b[j1:j2][:6]:
            print('  + ' + y)
        shown += 1


if __name__ == '__main__':
    main()
