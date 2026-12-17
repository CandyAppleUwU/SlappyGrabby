import os, re, sys
proj = r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\GrabbySlappy\GrabbySlappy"
un = r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\zhloc\untranslated.tsv"
rows = []
for line in open(un, encoding='utf-8'):
    p = line.rstrip('\n').split('\t')
    if len(p) >= 3: rows.append((int(p[0]), p[1], p[2]))
files = {}
for p, f in (lambda: [(os.path.join(proj, x), os.path.join(proj, x)) for x in os.listdir(proj) if x.endswith('.cs')])():
    files[os.path.basename(f)] = open(p, encoding='utf-8').read().split('\n')
out = []
for n, lit, fs in rows:
    f = fs.split(',')[0]
    lines = files.get(f, [])
    hits = [i for i,l in enumerate(lines) if lit in l]
    # also check other files listed
    others = []
    for f2 in fs.split(',')[1:]:
        if f2 in files:
            for i,l in enumerate(files[f2]):
                if lit in l: others.append(f"{f2}:{i+1}")
    ctx = ''
    if hits:
        i = hits[0]
        ctx = lines[i].strip()[:220]
    out.append(f"### [{n}] {lit}\n  @ {f}:{hits[0]+1 if hits else '?'} {('| ' + ','.join(others)) if others else ''}\n  {ctx}")
open(r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\_tools\ctx1434.txt",'w',encoding='utf-8').write('\n'.join(out))
print('written', len(out))
