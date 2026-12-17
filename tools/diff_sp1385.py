import os, sys, difflib
sys.path.insert(0, r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\_tools")
from diff_sp import norm
plain = r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\_upstream1385\SlappyGrabby-main\source"
sp = r"D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\GrabbySlappy\GrabbySlappy"
for f in sorted(os.listdir(plain)):
    if not f.endswith('.cs'): continue
    bp = os.path.join(sp, f)
    if not os.path.exists(bp): print('MISSING in project:', f); continue
    a = [norm(x) for x in open(os.path.join(plain,f), encoding='utf-8-sig').read().splitlines()]
    b = [norm(x) for x in open(bp, encoding='utf-8-sig').read().splitlines()]
    if a == b: continue
    print('='*10, f, f'({len(a)} -> {len(b)})')
    for tag,i1,i2,j1,j2 in difflib.SequenceMatcher(None,a,b,autojunk=False).get_opcodes():
        if tag=='equal': continue
        print(f'  [{tag}] 1385:{i1+1}-{i2} <-> project:{j1+1}-{j2}')
        for k in range(i1,i2): print('   -', a[k][:200])
        for k in range(j1,j2): print('   +', b[k][:200])
