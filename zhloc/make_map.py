# -*- coding: utf-8 -*-
"""从「原版源码」与「已汉化源码」导出 zh_map.tsv 词表（行级对齐 + 行内字面量配对）。

用法:
    python make_map.py <原版.cs> <已汉化.cs> <输出.tsv> [报告.txt]
词表每行: <带引号的原文>\t<带引号的译文>

行级对齐比全局字面量对齐稳：汉化只改字面量、不改结构，因此被改动的行一定能
一对一配上，不会像全局对齐那样在常量数组里整体错位一格。
"""
import difflib
import re
import sys

LIT = re.compile(r'"(?:[^"\\\n]|\\.)*"')
CJK = re.compile(r'[\u4e00-\u9fff]')


def lines_of(path):
    with open(path, encoding='utf-8') as f:
        return f.read().split('\n')


def lits(line):
    return LIT.findall(line)


def main():
    src_old, src_new, out_tsv = sys.argv[1], sys.argv[2], sys.argv[3]
    report = sys.argv[4] if len(sys.argv) > 4 else None
    old = lines_of(src_old)
    new = lines_of(src_new)
    sm = difflib.SequenceMatcher(None, old, new, autojunk=False)
    pairs, problems = [], []
    for tag, i1, i2, j1, j2 in sm.get_opcodes():
        if tag == 'equal':
            continue
        a, b = old[i1:i2], new[j1:j2]
        if tag == 'replace' and len(a) == len(b):
            for la, lb in zip(a, b):
                if la == lb:
                    continue
                xa, xb = lits(la), lits(lb)
                if len(xa) == len(xb):
                    for x, y in zip(xa, xb):
                        if x != y:
                            pairs.append((x, y))
                else:
                    problems.append(('lit-count %d->%d' % (len(xa), len(xb)), la.strip()))
        else:
            for la in a:
                problems.append((tag + '-old', la.strip()))
            for lb in b:
                problems.append((tag + '-new', lb.strip()))

    seen, conflict, ordered = {}, [], []
    for x, y in pairs:
        if x in seen:
            if seen[x] != y:
                conflict.append((x, seen[x], y))
            continue
        seen[x] = y
        ordered.append((x, y))

    with open(out_tsv, 'w', encoding='utf-8', newline='\n') as f:
        for x, y in ordered:
            f.write(x + '\t' + y + '\n')

    print('lines old=%d new=%d pairs=%d conflict=%d problem=%d'
          % (len(old), len(new), len(ordered), len(conflict), len(problems)))
    if report:
        with open(report, 'w', encoding='utf-8', newline='\n') as f:
            for x, y1, y2 in conflict:
                f.write('CONFLICT\t%s\t%s\t%s\n' % (x, y1, y2))
            for kind, v in problems:
                f.write('%s\t%s\n' % (kind, v))


if __name__ == '__main__':
    main()
