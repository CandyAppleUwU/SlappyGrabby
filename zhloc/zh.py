#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Slappy & Grabby 汉化方案 · 单一入口

上游更新后只要三步:
    python zh.py merge                 # 合并词库 (fix > map4 > map3 > map2 > map) -> zh.tsv
    python zh.py scan  <上游源码目录>   # 列出还没译的英文可见串 -> untranslated.tsv
    python zh.py apply <上游源码目录>   # 把 zh.tsv 铺上去

其它:
    python zh.py stats                  # 词库统计
    python zh.py verify <a_dir> <b_dir>  # 两个目录的字符串字面量差异（确认只动了文案）
    python zh.py harvest <原版目录> <已汉化目录>  # 从两份源码捞出手工译文 -> gap.tsv

词库格式与 apply 逻辑: 每条一行 `"原文"<TAB>"译文"`，带引号替换，所以只会命中
C# 字符串字面量，不会误伤标识符、路径、注释。
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, 'zh.tsv')
CONFLICTS = os.path.join(HERE, 'conflicts.tsv')
UNTRANSLATED = os.path.join(HERE, 'untranslated.tsv')
GAP = os.path.join(HERE, 'gap.tsv')

# 优先级从高到低：人工裁决 > 补漏批次 > 最新补充 > 批量补充 > 首轮 diff
SOURCES = [
'zh_map16.tsv', 'zh_map15.tsv', 'zh_map14.tsv','zh_map13.tsv', 'zh_map12.tsv', 'zh_map11.tsv', 'zh_map10.tsv', 'zh_map9.tsv', 'zh_map8.tsv', 'zh_map7.tsv', 'zh_map6.tsv', 'zh_map5.tsv', 'zh_fix.tsv', 'zh_map4.tsv', 'zh_map3.tsv', 'zh_map2.tsv', 'zh_map.tsv']
# 裸文本替换：插值串里已经半译（三元里是中文）但外层还是英文的，没法用
# `"原文"` 形式匹配，这里按源码里的裸片段替换。格式 `裸原文<TAB>裸译文`。
RAW = 'zh_raw.tsv'

LIT = re.compile(r'"(?:[^"\\\n]|\\.)*"')
CJK = re.compile(r'[\u4e00-\u9fff]')
# 不该翻译的东西：宏命令、ImGui id 半段、URL、日志前缀、纯符号
SKIP_HEAD = re.compile(r'^(/|##|https?:|\[)')
NOISE = re.compile(r'^[0-9A-Fa-f]{8}-|^\d+$|^#|^[A-Za-z_]\w*$')
WORDY = re.compile(r'[A-Za-z]{2,}')
# 已经作为专有名词保留的
KEEP = ('Slappy', 'Grabby', 'Discord', 'Ko-Fi', 'Glamourer', 'Penumbra', 'Mare',
        'Gpose', 'gpose', 'Buttplug', 'Dalamud', 'ECommons', 'FFXIV', 'ImGui',
        'DPS', 'dps', 'XIVLauncher', 'Allagan', 'Hrothgar', 'Lalafell', 'Miqo',
        'Viera', 'Au Ra', 'Elezen', 'Roegadyn', 'Hyur', 'Kanjika', 'Caps Lock',
        'Page Down', 'Page Up', 'Numpad', 'Alt', 'Ctrl', 'Shift')


def read_tsv(path):
    """-> [(raw_old, raw_new)]，raw 含外层引号，'\t' 分隔。"""
    out = []
    if not os.path.exists(path):
        return out
    with open(path, encoding='utf-8') as f:
        for line in f:
            line = line.rstrip('\n')
            if not line or '\t' not in line:
                continue
            raw_old, raw_new = line.split('\t', 1)
            raw_old, raw_new = raw_old.strip(), raw_new.strip()
            if not raw_old or not raw_new or raw_old == raw_new:
                continue
            if not (raw_old.startswith('"') and raw_old.endswith('"')):
                raw_old = '"%s"' % raw_old
            if not (raw_new.startswith('"') and raw_new.endswith('"')):
                raw_new = '"%s"' % raw_new
            out.append((raw_old, raw_new))
    return out


def unq(raw):
    return raw[1:-1] if raw.startswith('"') and raw.endswith('"') else raw


def read_raw(path):
    """-> [(裸原文, 裸译文)]，用于含内嵌引号的插值串。"""
    out = []
    if not os.path.exists(path):
        return out
    with open(path, encoding='utf-8') as f:
        for line in f:
            line = line.rstrip('\n')
            if not line or '\t' not in line:
                continue
            old, new = line.split('\t', 1)
            if old and new and old != new:
                out.append((old, new))
    return out


def cmd_merge():
    table = {}          # raw_old -> (raw_new, source)
    order = []
    conflicts = []
    for name in SOURCES:
        added = 0
        for raw_old, raw_new in read_tsv(os.path.join(HERE, name)):
            if raw_old in table:
                prev_new, prev_src = table[raw_old]
                if prev_new != raw_new:
                    conflicts.append((name, prev_src, raw_old, prev_new, raw_new))
                continue
            table[raw_old] = (raw_new, name)
            order.append(raw_old)
            added += 1
        print('  %-16s +%d' % (name, added))

    with open(OUT, 'w', encoding='utf-8', newline='\n') as f:
        for raw_old in order:
            f.write('%s\t%s\n' % (raw_old, table[raw_old][0]))
    with open(CONFLICTS, 'w', encoding='utf-8', newline='\n') as f:
        for name, prev_src, raw_old, prev_new, new_new in conflicts:
            f.write('%s\t%s\t%s\t%s\t%s\n' % (name, prev_src, raw_old, prev_new, new_new))
    print('zh.tsv: %d 条 (冲突 %d 条已按优先级裁决，见 conflicts.tsv)' % (len(order), len(conflicts)))
    return 0


def iter_cs(src_dir):
    for root, dirs, files in os.walk(src_dir):
        dirs[:] = [d for d in dirs if d not in ('obj', 'bin', '.git')]
        for name in sorted(files):
            if name.endswith('.cs'):
                yield os.path.join(root, name), name


CHAT = re.compile(r'^\[Slappy & Grabby\]\s*')


def visible(body):
    """这条字面量是不是给人看的英文句子。"""
    if not body or CJK.search(body):
        return False
    # 聊天输出 `[Slappy & Grabby] ...` 是给人看的：剥掉前缀再判断，
    # 不能因为开头是 `[` 就把整类 Say / Chat.Print 漏掉。
    body = CHAT.sub('', body)
    if not body:
        return False
    if SKIP_HEAD.search(body) or NOISE.search(body):
        return False
    # ImGui 控件里 '##' 之后是 id，只看前半段
    head = body.split('##')[0]
    if not head.strip():
        return False
    if len(head) < 4 or not WORDY.search(head):
        return False
    # 单词也能是 UI 标签（"Fingering"），全小写的单词多半是内部 id 或日志占位
    if ' ' not in head.strip() and not (len(head.strip()) >= 6 and head[:1].isupper() and head.strip().isalpha()):
        return False
    if head.strip() in KEEP:
        return False
    # 格式化串、日志前缀、插值残片都不是给玩家看的句子：
    #   "%.1f cm" / "{family}_{rand}" / " : string.Empty)}" / "copy #3 gone"
    if '%' in head or '\\n' in head:
        return False
    plain = re.sub(r'\{[^{}]*\}', ' ', head)
    if '{' in plain or '}' in plain:
        return False
    if len(plain.split()) < 2:
        return False
    if plain.lstrip()[:1] in ':,"\')]}—–-':
        return False
    return True


def cmd_scan(src_dir):
    known = {raw_old for raw_old, _ in read_tsv(OUT)}
    known_unq = {unq(k) for k in known}
    hits = {}
    files = {}
    for path, name in iter_cs(src_dir):
        with open(path, encoding='utf-8') as f:
            text = f.read()
        for lit in LIT.findall(text):
            body = lit[1:-1]
            if not visible(body):
                continue
            if lit in known or body in known_unq:
                continue
            hits[lit] = hits.get(lit, 0) + 1
            files.setdefault(lit, set()).add(name)
    ordered = sorted(hits.items(), key=lambda kv: (-kv[1], kv[0]))
    with open(UNTRANSLATED, 'w', encoding='utf-8', newline='\n') as f:
        for lit, n in ordered:
            f.write('%d\t%s\t%s\n' % (n, lit, ','.join(sorted(files[lit])[:3])))
    print('未译可见串: %d 条 -> %s' % (len(ordered), UNTRANSLATED))
    for lit, n in ordered[:40]:
        print('  %3d  %s' % (n, lit[:110]))
    return 0


BRACE = re.compile(r'\{[^{}]*\}')


def norm(s):
    """归一化：插值 -> {}、去掉 ImGui id、压空白、小写。

    上游把 `{num}` 改成 `{near}`、`{var5}` 改成 `{left}` 时，旧条目就匹配不上了；
    归一化后仍能认出是同一条文案。
    """
    s = s.split('##')[0]
    s = BRACE.sub('{}', s)
    s = re.sub(r'\s+', ' ', s).strip().lower()
    return s


def cmd_fuzzy(src_dir):
    """上游改过变量名的旧译文：按归一化形式配对，列出可直接补进词库的新条目。"""
    pairs = read_tsv(OUT)
    pool = {}
    for raw_old, raw_new in pairs:
        pool.setdefault(norm(unq(raw_old)), (unq(raw_old), unq(raw_new)))
    known = {raw_old for raw_old, _ in pairs}
    known_unq = {unq(k) for k in known}
    found = []
    for path, name in iter_cs(src_dir):
        with open(path, encoding='utf-8') as f:
            text = f.read()
        for lit in LIT.findall(text):
            body = lit[1:-1]
            if not visible(body) or lit in known or body in known_unq:
                continue
            hit = pool.get(norm(body))
            if hit and hit[0] != body:
                found.append((lit, hit[0], hit[1], name))
    out = os.path.join(HERE, 'fuzzy.tsv')
    seen = set()
    with open(out, 'w', encoding='utf-8', newline='\n') as f:
        for lit, old, new, name in found:
            if lit in seen:
                continue
            seen.add(lit)
            f.write('%s\t%s\t%s\n' % (lit, old, new))
    print('疑似改名失配: %d 条 -> %s' % (len(seen), out))
    for lit, old, new, _ in found[:30]:
        print('  %s' % lit[:110])
        print('    旧 %s  ->  %s' % (old[:70], new[:70]))
    return 0


def cmd_apply(src_dir):
    pairs = read_tsv(OUT)
    raws = read_raw(os.path.join(HERE, RAW))
    applied = 0
    touched = 0
    raw_hit = 0
    for path, name in iter_cs(src_dir):
        with open(path, encoding='utf-8', newline='') as f:
            text = f.read()
        hit = 0
        for raw_old, raw_new in pairs:
            c = text.count(raw_old)
            if c:
                text = text.replace(raw_old, raw_new)
                hit += c
        for old, new in raws:
            c = text.count(old)
            if c:
                text = text.replace(old, new)
                hit += c
                raw_hit += c
        if hit:
            touched += 1
            applied += hit
            with open(path, 'w', encoding='utf-8', newline='\n') as f:
                f.write(text)
    print('已应用 %d 处，涉及 %d 个文件（词库 %d 条，裸替换 %d 条命中 %d 处）'
          % (applied, touched, len(pairs), len(raws), raw_hit))
    return 0


def cmd_stats():
    pairs = read_tsv(OUT)
    print('zh.tsv: %d 条' % len(pairs))
    short = sum(1 for raw_old, _ in pairs if len(unq(raw_old)) <= 6)
    print('  短片段(<=6 字符): %d 条  长句子(>6): %d 条' % (short, len(pairs) - short))
    for name in SOURCES:
        print('  %-16s %d' % (name, len(read_tsv(os.path.join(HERE, name)))))
    return 0


def cmd_verify(a_dir, b_dir):
    def lits(d):
        s = set()
        for path, _ in iter_cs(d):
            with open(path, encoding='utf-8') as f:
                s.update(LIT.findall(f.read()))
        return s
    a, b = lits(a_dir), lits(b_dir)
    print('only in A: %d   only in B: %d   shared: %d' % (len(a - b), len(b - a), len(a & b)))
    for lit in sorted(a - b)[:20]:
        print('  A-only %s' % lit[:110])
    for lit in sorted(b - a)[:20]:
        print('  B-only %s' % lit[:110])
    return 0


def cmd_harvest(plain_dir, zh_dir):
    """从「上游原版」与「已汉化」两份源码里，按行对齐捞出人工译文。"""
    pairs = {}
    for path, name in iter_cs(plain_dir):
        other = os.path.join(zh_dir, name)
        if not os.path.exists(other):
            continue
        with open(path, encoding='utf-8') as f:
            la = f.read().split('\n')
        with open(other, encoding='utf-8') as f:
            lb = f.read().split('\n')
        for i in range(min(len(la), len(lb))):
            xa, xb = LIT.findall(la[i]), LIT.findall(lb[i])
            if len(xa) != len(xb):
                continue
            for u, v in zip(xa, xb):
                if u != v and CJK.search(v) and not CJK.search(u):
                    pairs.setdefault(u, v)
    with open(GAP, 'w', encoding='utf-8', newline='\n') as f:
        for u, v in pairs.items():
            f.write('%s\t%s\n' % (u, v))
    print('捞到 %d 条 -> %s（用词库相减后即缺口）' % (len(pairs), GAP))
    return 0


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    cmd = sys.argv[1]
    if cmd == 'merge':
        return cmd_merge()
    if cmd == 'scan':
        return cmd_scan(sys.argv[2])
    if cmd == 'fuzzy':
        return cmd_fuzzy(sys.argv[2])
    if cmd == 'apply':
        return cmd_apply(sys.argv[2])
    if cmd == 'stats':
        return cmd_stats()
    if cmd == 'verify':
        return cmd_verify(sys.argv[2], sys.argv[3])
    if cmd == 'harvest':
        return cmd_harvest(sys.argv[2], sys.argv[3])
    print(__doc__)
    return 2


if __name__ == '__main__':
    sys.exit(main())
