# -*- coding: utf-8 -*-
import io, sys

rows = []
for line in io.open('untranslated.tsv', encoding='utf-8'):
    p = line.rstrip('\n').split('\t')
    if len(p) < 3:
        continue
    rows.append((int(p[0]), p[1], p[2]))

targets = sys.argv[1:] or ['SettingsWindow.cs', 'Toys.cs', 'CarryData.cs']
for f in targets:
    sub = [r for r in rows if f in r[2].split(',')]
    print('== %s : %d' % (f, len(sub)))
    for r in sub:
        print('  %d\t%s' % (r[0], r[1]))
