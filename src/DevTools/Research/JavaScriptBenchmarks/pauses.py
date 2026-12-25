#!/usr/bin/env python3
"""pauses.py [--times N] [--core C] INCREMENTAL WHOLE: how long the collector stops a game, as tables. Both are the build/app of ../JsEngine/Tests/il2cpp.sh, the first built with
INCREMENTAL=3. Each row is N processes, one at a time in a random order. The machine is shared, so the median of them counts, and the row "no collector" says what the machine does by itself."""
import argparse, collections, os, random, re, statistics, subprocess
a = argparse.ArgumentParser(); a.add_argument('--times', type=int, default=7); a.add_argument('--core', default='1'); a.add_argument('on'); a.add_argument('off'); o = a.parse_args()
js = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'pauses.js'); R = collections.defaultdict(list)
rows = [(m, 200, 1000) for m in (5, 20, 60)] + [(20, w, g) for w, g in ((0, 1000), (2000, 1000), (200, 100), (200, 5000))] + [(60, 10000, 1000)]
kinds = re.findall(r'"([^"]+)": (?:\w+|\(\)) =>', open(js).read())
jobs = [(w, row) for row in rows for w in ('on', 'off')] + [('none', row) for row in rows[:3]] + [(w, ('kind', k, *mixed)) for k in kinds for w, mixed in (('off', []), ('off', ['mixed']), ('on', ['mixed']))]
for turn in range(o.times):
    random.shuffle(jobs)
    for which, row in jobs:
        program = o.on if which == 'on' else o.off; args = row if row[0] == 'kind' else ['frames', *map(str, row), *(['off'] if which == 'none' else [])]
        p = subprocess.run(['taskset', '-c', o.core, program, 'pauses', js, *args], capture_output=True, text=True)
        assert p.returncode == 0, p.stderr
        for l in p.stdout.splitlines():
            f = l.split('\t')
            if f[0] == 'FRAMES': R[which, row].append([float(x) if x not in ('True', 'False') else x == 'True' for x in f[1:]])
            if f[0] == 'KIND': R[which, row].append([float(x) for x in f[1:]])
m = lambda l, k: statistics.median(x[k] for x in l)
print('| Living, MB | Moves a frame | Dead objects a frame | Setting | Longest stop, ms: median (from, to) | Frames of 3,000 over 1 ms | Collections | GC.Collect(), ms | Usual frame, ms | Memory at the end, MB |\n|---:|---:|---:|---|---:|---:|---:|---:|---:|---:|')
for row in rows:
    for w, name in (('on', 'incremental'), ('off', 'whole'), ('none', 'no collector')):
        l = R[w, row]
        if l: print(f'| {m(l, 1):.0f} | {row[1]:,} | {row[2]:,} | {name} | {m(l, 7):.1f} ({min(x[7] for x in l):.1f}, {max(x[7] for x in l):.1f}) | {m(l, 9):.0f} | {m(l, 4):.0f} | {m(l, 3):.1f} | {m(l, 5):.2f} | {m(l, 10):.0f} |')
print('\n| 10,000 of | Bytes each | Whole, in the order of the memory, ms | Whole, mixed, ms | GC.Collect() in the incremental build, mixed, ms |\n|---|---:|---:|---:|---:|')
for k in kinds:
    order, mixed, on = R['off', ('kind', k)], R['off', ('kind', k, 'mixed')], R['on', ('kind', k, 'mixed')]
    print(f"| {k} | {m(mixed, 1):,.0f} | {m(order, 0) / 10:.3f} | {m(mixed, 0) / 10:.3f} | {m(on, 0) / 10:.3f} |")
