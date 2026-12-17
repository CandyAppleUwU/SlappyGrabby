# -*- coding: utf-8 -*-
import os, sys, re, difflib

def norm2(line):
    """把行内所有字符串字面量的正文替换成一个 §，插值 {..} 原样保留；去掉 // 注释。"""
    out = []
    i = 0; n = len(line)
    while i < n:
        ch = line[i]
        if ch == '/' and i + 1 < n and line[i+1] == '/':
            break
        # raw string """..."""
        if line.startswith('"""', i):
            j = line.find('"""', i + 3)
            if j < 0:
                out.append('§'); break
            out.append('§'); i = j + 3; continue
        # verbatim string @"..."
        if ch == '@' and i + 1 < n and line[i+1] == '"':
            j = i + 2; buf = []
            while j < n:
                if line[j] == '"':
                    if j + 1 < n and line[j+1] == '"':
                        j += 2; continue
                    break
                buf.append(line[j]); j += 1
            out.append(normstr(''.join(buf), verbatim=True)); i = j + 1; continue
        # $@"..." or @$"..." or $"..." or "..."
        m = re.match(r'\$@?"|@\$"|\$"|"', line[i:])
        if m:
            tok = m.group(0)
            interp = '$' in tok; verbatim = '@' in tok
            j = i + len(tok); buf = []
            while j < n:
                c = line[j]
                if verbatim:
                    if c == '"':
                        if j + 1 < n and line[j+1] == '"':
                            buf.append('"'); j += 2; continue
                        break
                    buf.append(c); j += 1
                else:
                    if c == '\\':
                        buf.append(line[j:j+2] if j+1 < n else c); j += 2; continue
                    if c == '"':
                        break
                    buf.append(c); j += 1
            out.append(normstr(''.join(buf), interp)); i = j + 1; continue
        # char literal
        if ch == "'":
            m2 = re.match(r"'(?:\\.|[^'\\])'", line[i:])
            if m2:
                out.append("'§'"); i += len(m2.group(0)); continue
        out.append(ch); i += 1
    return ''.join(out).rstrip()

def normstr(s, interp=False, verbatim=False):
    if not interp:
        return '§'
    # keep {…} regions; replace other text
    res = []; depth = 0; brace = []
    for c in s:
        if c == '{':
            if depth == 0 and brace and brace[-1] == '{':
                brace.append('{'); continue
            depth += 1
            res.append('{'); continue
        if c == '}':
            if depth > 0:
                depth -= 1
                res.append('}')
            continue
        if depth > 0:
            res.append(c)
        # else drop literal text
    # replace plain text: we didn't append it anyway; but need marker
    return '$§' + ''.join(res) + '§'

plain = r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\_upstream1385\SlappyGrabby-main\source"
sp = r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\GrabbySlappy\GrabbySlappy"
for f in sorted(os.listdir(plain)):
    if not f.endswith('.cs'): continue
    bp = os.path.join(sp, f)
    if not os.path.exists(bp): print('MISSING in project:', f); continue
    a = [norm2(x) for x in open(os.path.join(plain,f), encoding='utf-8-sig').read().splitlines()]
    b = [norm2(x) for x in open(bp, encoding='utf-8-sig').read().splitlines()]
    if a == b: continue
    print('='*10, f, f'({len(a)} -> {len(b)})')
    for tag,i1,i2,j1,j2 in difflib.SequenceMatcher(None,a,b,autojunk=False).get_opcodes():
        if tag=='equal': continue
        print(f'  [{tag}] 1385:{i1+1}-{i2} <-> project:{j1+1}-{j2}')
        for k in range(i1,i2): print('   -', a[k][:220])
        for k in range(j1,j2): print('   +', b[k][:220])
