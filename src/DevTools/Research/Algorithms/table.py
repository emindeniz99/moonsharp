#!/usr/bin/env python3
"""table.py <lua.tsv> <engine.tsv>...: the results of cases.lua side by side, worst exponent difference first.

Per engine: the fitted exponent, and the time per element at the largest n both the engine and Lua ran
(ns), with its ratio to Lua. The last columns are the longest stretch without a call of the interrupt
handler at the largest n (ms) and its exponent."""
import sys, collections

def read(path):
    rows = collections.OrderedDict()
    for line in open(path):
        p = line.rstrip('\n').split('\t')
        if len(p) < 9 or p[1] == 'case':
            continue
        n = int(p[2])
        times = [float(x) for x in p[3:7] if x != '-']
        rows[p[1]] = dict(points={n << i: t for i, t in enumerate(times)}, exp=None if p[7] == '-' else float(p[7]),
                          gap=None if p[8] == '-' else float(p[8]), gapexp=None if p[9] == '-' else float(p[9]),
                          note=p[10] if len(p) > 10 else '')
    return rows

lua = read(sys.argv[1])
engines = [(path.split('/')[-1].split('.')[0], read(path)) for path in sys.argv[2:]]
names = list(collections.OrderedDict((k, 1) for _, e in engines for k in e))
out = []
for name in names:
    l = lua.get(name)
    cells, worst = [], -9.0
    for label, e in engines:
        r = e.get(name)
        if not r:
            cells += ['-', '-', '-', '-']
            continue
        ratio = '-'
        if l:
            common = sorted(set(l['points']) & set(r['points']))
            if common:
                ratio = '%.1f' % (r['points'][common[-1]] / max(l['points'][common[-1]], 1e-4))
        if r['exp'] is not None:
            worst = max(worst, r['exp'] - (l['exp'] if l and l['exp'] is not None else 1.0))
        cells += ['%.2f' % r['exp'] if r['exp'] is not None else '-', ratio,
                  '%.1f' % r['gap'] if r['gap'] is not None else '-', '%.2f' % r['gapexp'] if r['gapexp'] is not None else '-']
    note = '; '.join(x for x in [l['note'] if l else ''] + [e[name]['note'] for _, e in engines if name in e] if x)
    out.append((worst, [name, '%.2f' % l['exp'] if l and l['exp'] is not None else '-'] + cells + [note]))
out.sort(key=lambda x: -x[0])
head = ['case', 'lua exp']
for label, _ in engines:
    head += [label + ' exp', label + ' /lua', label + ' gap ms', label + ' gap exp']
print('\t'.join(head + ['note']))
for _, row in out:
    print('\t'.join(row))
