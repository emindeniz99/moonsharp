#!/usr/bin/env python3
"""compare.py [--rounds N] [--only TEXT] [--cores 1,2,3] [--out FILE.tsv] NAME=COMMAND...: every program of setup.sh in every engine, each in a process of its own on one core, in a new
order each round, and a table with the ratio to the last engine named. COMMAND gets the .list file of a program as its last argument. compare.py --table FILE.tsv NAME...: the table again.

The time is that of a program's rounds behind the first, or of its only one. Every round does the same in each process, so the shortest of N processes counts for each round, and the sum of
those: a shared machine only ever adds, for seconds at a time. To load is the time until the first
round ends, with the compiling. Garbage is what a round allocates, where the engine can say it. The peak is that of the process, runtime and all."""
import argparse, collections, math, os, random, resource, subprocess, sys, threading, queue
a = argparse.ArgumentParser(); a.add_argument('--rounds', type=int, default=1); a.add_argument('--only', default=''); a.add_argument('--cores', default='1,2,3'); a.add_argument('--out'); a.add_argument('--table')
a.add_argument('--limit', type=int, default=150); a.add_argument('engines', nargs='+'); o = a.parse_args()
work = os.environ.get('JS_BENCHMARKS', os.path.expanduser('~/.cache/javascript-benchmarks')); R = collections.defaultdict(list)
names = [n for n in open(work + '/names.txt').read().split() if any(t in n for t in o.only.split(','))]
engines = [e.split('=')[0] for e in o.engines]

def one(name, command, core):
    env = dict(os.environ, DOTNET_TieredCompilation='0', DOTNET_gcConcurrent='0')
    try:
        p = subprocess.run(['taskset', '-c', core, *command.split(), f'{work}/programs/{name}.list'], capture_output=True, text=True, errors='replace', env=env, timeout=o.limit, preexec_fn=lambda: resource.setrlimit(resource.RLIMIT_STACK, (resource.RLIM_INFINITY, resource.RLIM_INFINITY)))
    except subprocess.TimeoutExpired: return 'more than %d s' % o.limit
    v = {l.split(' ', 1)[0]: l.split(' ', 1)[1] for l in p.stdout.split('\n') if l.split(' ', 1)[0] in ('LOAD', 'TIMES', 'GARBAGE', 'PEAK', 'FAILED') and ' ' in l}
    if 'FAILED' in v or 'TIMES' not in v: return (v.get('FAILED') or (p.stderr.strip().split('\n') or ['?'])[0] or 'ended with %d' % p.returncode)[:200]
    t = [float(x) for x in v['TIMES'].split()]
    return v['TIMES'], float(v['LOAD']) + t[0], float(v.get('GARBAGE') or 0), float(v.get('PEAK') or 0)

if o.table:
    for l in open(o.table):
        f = l.rstrip('\n').split('\t')
        if f[0] in names: R[f[0], f[1]].append(f[2] if len(f) == 3 else (f[2], *map(float, f[3:])))
else:
    todo = queue.Queue(); out = open(o.out, 'a') if o.out else None; lock = threading.Lock()
    for _ in range(o.rounds):
        jobs = [(n, *e.split('=', 1)) for n in names for e in o.engines]; random.shuffle(jobs)
        for j in jobs: todo.put(j)
    def work_on(core):
        while True:
            try: n, e, c = todo.get_nowait()
            except queue.Empty: return
            r = one(n, c, core)
            with lock:
                R[n, e].append(r)
                if out: print(n, e, *([r] if isinstance(r, str) else r), sep='\t', file=out, flush=True)
    threads = [threading.Thread(target=work_on, args=(c,)) for c in o.cores.split(',')]; [t.start() for t in threads]; [t.join() for t in threads]

def best(n, e, k):
    good = [r[k] for r in R[n, e] if not isinstance(r, str)]
    if not good: return None
    if k: return min(good)
    rounds = [min(x) for x in zip(*[[float(y) for y in g.split()] for g in good])]; return sum(rounds[1:]) if len(rounds) > 1 else rounds[0]
short = lambda x, d=0: '-' if x is None else f'{x:,.{d}f}'
last = engines[-1]; mean = lambda l: math.exp(sum(map(math.log, l)) / len(l)) if l else 0
print('| Program | ' + ' | '.join(f'{e}, ms' for e in engines) + ' | ' + ' | '.join(f'{e} / {last}' for e in engines[:-1]) + ' | Load: ' + ' / '.join(engines) + ' | Garbage, MB | Peak, MB: ' + ' / '.join(engines) + ' |')
print('|---|' + '---:|' * (2 * len(engines) + 2)); ratios = {(e, s): [] for e in engines for s in ('octane', 'jetstream')}
for n in names:
    t = {e: best(n, e, 0) for e in engines}; cells = []
    for e in engines[:-1]:
        x = t[e] / t[last] if t[e] and t[last] else None; cells.append('-' if x is None else f'**{x:.2f}**' if x > 1.2 and e == engines[0] else f'{x:.2f}')
        if x: ratios[e, 'octane' if n.startswith('octane') else 'jetstream'].append(x)
    garbage = [short((best(n, e, 2) or 0) / 1e6, 1) if best(n, e, 2) else '-' for e in engines]
    print(f'| {n} | ' + ' | '.join(short(t[e], 0 if (t[e] or 0) >= 100 else 1) for e in engines) + ' | ' + ' | '.join(cells) + ' | ' + ' / '.join(short(best(n, e, 1)) for e in engines) + ' | ' + ' / '.join(garbage) + ' | ' + ' / '.join(short(best(n, e, 3)) for e in engines) + ' |')
for s in ('octane', 'jetstream'): print(f'| **{s}, geometric mean** | ' + ' | '.join('' for _ in engines) + ' | ' + ' | '.join(f'**{mean(ratios[e, s]):.2f}** ({len(ratios[e, s])})' for e in engines[:-1]) + ' | | | |')
print('| **all** | ' + ' | '.join('' for _ in engines) + ' | ' + ' | '.join(f"**{mean(ratios[e, 'octane'] + ratios[e, 'jetstream']):.2f}**" for e in engines[:-1]) + ' | | | |')
for (n, e), l in sorted(R.items()):
    for r in sorted({r for r in l if isinstance(r, str)}): print(f'\n{n}, {e}: {r}')
