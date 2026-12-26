#!/usr/bin/env python3
"""load-times.py ROUNDS TEXTS BUILD BUILD_AGAIN [BUILD ...]: times of the first load, of programs that unity-il2cpp.sh built from il2cpp/Load.cs.

TEXTS: files with a comma between them. BUILD: a folder with app; the first one is the base. BUILD_AGAIN: a copy of it, which shows the noise: a
ratio inside its range says nothing. Each round starts every program once for each text, with nothing and with 64 MB in the heap, in a random order.
Prints the lower quarter of the times, the ratio to the base and its 95% range (2,000 resamples), at the end over all texts and heaps."""
import math, os, random, subprocess, sys

if len(sys.argv) < 5:
    sys.exit(__doc__)
rounds, texts, builds = int(sys.argv[1]), [os.path.abspath(t) for t in sys.argv[2].split(',')], [os.path.abspath(b) for b in sys.argv[3:]]
cells = [(mb, t) for mb in ('0', '64') for t in texts]
times = {(c, b): [] for c in cells for b in builds}
for _ in range(rounds):
    for (mb, text), build in random.sample(list(times), len(times)):
        out = subprocess.run(['./app', text, 'first'], cwd=build, env=dict(os.environ, BALLAST=mb), stdout=subprocess.PIPE, text=True, check=True).stdout
        times[(mb, text), build].append(float(out.split()[-1]) / 1000)


def quarter(v):
    return sorted(v)[len(v) // 4]


def ratio(some, build, pick):
    return math.exp(sum(math.log(quarter(pick(times[c, build])) / quarter(pick(times[c, builds[0]]))) for c in some) / len(some))


def show(some, build):
    many = sorted(ratio(some, build, lambda v: random.choices(v, k=len(v))) for _ in range(2000))
    return '%.3f [%.3f to %.3f]' % (ratio(some, build, list), many[50], many[1949])


for c in cells:
    print('%s MB, %s: %.2f ms' % (c[0], os.path.basename(c[1]), quarter(times[c, builds[0]])))
    for b in builds[1:]:
        print('    %.2f ms  %s  %s' % (quarter(times[c, b]), show([c], b), b))
print('all:')
for b in builds[1:]:
    print('    %s  %s' % (show(cells, b), b))
