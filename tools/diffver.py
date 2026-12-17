import os, sys, difflib
a, b = sys.argv[1], sys.argv[2]
def files(root):
    out = {}
    for dp, dn, fn in os.walk(root):
        for f in fn:
            if f.endswith('.cs'):
                p = os.path.join(dp, f)
                out[os.path.relpath(p, root).replace('\\','/')] = open(p, encoding='utf-8-sig', errors='replace').read().splitlines()
    return out
A, B = files(a), files(b)
added = sorted(set(B) - set(A)); removed = sorted(set(A) - set(B)); common = sorted(set(A) & set(B))
print('=== added files ==='); [print('+', f, len(B[f])) for f in added]
print('=== removed files ==='); [print('-', f, len(A[f])) for f in removed]
print('=== changed files (added/removed lines) ===')
tot = 0
for f in common:
    if A[f] != B[f]:
        sm = difflib.SequenceMatcher(None, A[f], B[f], autojunk=False)
        add = rem = 0
        for tag, i1, i2, j1, j2 in sm.get_opcodes():
            if tag in ('replace','insert'): add += j2 - j1
            if tag in ('replace','delete'): rem += i2 - i1
        tot += add + rem
        print(f'{f}: +{add} -{rem}  ({len(A[f])} -> {len(B[f])})')
print('TOTAL changed lines:', tot)
