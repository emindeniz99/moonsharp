#!/usr/bin/env python3
"""table.py CENSUS LEFT_OUT NAME=RESULTS...: the tables of README.md and tables.md, from "bench census" and "bench run --out".
A test counts as passed when it passed in each mode it ran in."""
import collections, re, sys

census_file, left_file, engines = sys.argv[1], sys.argv[2], [a.split('=', 1) for a in sys.argv[3:]]
flags, features, needs = {}, {}, {}
# Parts of the library that come as one piece of work.
TYPED = 'library ArrayBuffer and typed arrays'
SAME = {'library ' + n: TYPED for n in 'ArrayBuffer SharedArrayBuffer DataView BigInt64Array BigUint64Array Float16Array Float32Array Float64Array Int16Array Int32Array Int8Array Uint16Array Uint32Array Uint8Array Uint8ClampedArray'.split()}
SAME.update({'library ' + n: 'library error types' for n in 'Error EvalError RangeError ReferenceError SyntaxError TypeError URIError AggregateError'.split()})
SAME.update({'library ' + n: 'library URI functions, escape, unescape' for n in 'decodeURI decodeURIComponent encodeURI encodeURIComponent escape unescape'.split()})
SAME.update({'library ' + n: 'library Number and its functions' for n in 'Number isFinite isNaN parseFloat parseInt'.split()})
SAME.update({'library ' + n: 'library DisposableStack' for n in 'DisposableStack AsyncDisposableStack SuppressedError'.split()})
SAME['library BigInt'] = 'BigInt'; SAME['library RegExp'] = 'RegExp'; SAME['library Atomics'] = 'library Atomics'
def names(text): return {SAME.get(n, n) for n in text.split(';') if n}
for line in open(census_file):
    path, f, x, n = line.rstrip('\n').split('\t')
    if path == 'base': base = names(n); continue
    flags[path], features[path], needs[path] = f, [i for i in x.split(';') if i], None if n == '?' else names(n)
left = [l.split('#')[0].split() for l in open(left_file) if l.split('#')[0].strip()]
folders, dropped = [v for k, v in left if k == 'path'], {v for k, v in left if k == 'feature'}
ours = {p for p in flags if not any(p.startswith(f) for f in folders) and not dropped.intersection(features[p])}
passed = []
for name, file in engines:
    good = {}
    for line in open(file):
        path, mode, outcome, _ = line.split('\t', 3)
        good[path] = good.get(path, True) and outcome == 'Passed'
    passed.append(good)

def row(name, paths):
    cells = []
    for good in passed:
        ran = [p for p in paths if p in good]; ok = sum(good[p] for p in ran)
        cells += ['%s' % format(ok, ','), format(len(ran) - ok, ',') if len(ran) > ok else '-']
    print('| %s | %s | %s |' % (name.replace('|', '\\|'), format(len(paths), ','), ' | '.join(cells)))
def head(first):
    print('| %s | Tests | %s |' % (first, ' | '.join('%s passes | fails' % n for n, _ in engines)))
    print('|---|---:|' + '---:|---:|' * len(engines))
def group(key, least=1):
    g = collections.defaultdict(list)
    for p in flags:
        for k in key(p): g[k].append(p)
    return sorted((k, v) for k, v in g.items() if len(v) >= least)

print('# Tables\n\nMade by `table.py`. Files, not runs: a file passes when it does in each of its modes.\n\n## Whole\n')
head('Group')
row('All of test262', list(flags))
row('What `left-out/new-engine.txt` leaves', sorted(ours))
for top in ('language', 'built-ins', 'annexB', 'intl402', 'staging', 'harness'):
    row('`%s`' % top, [p for p in flags if p.split('/')[1] == top])
print('\n## By folder\n')
def folder(p):
    s = p.split('/')[1:-1]
    if s[0] == 'staging': return [s[0] + '/' + '/'.join(s[1:2])]
    return ['/'.join(s[:3 if s[:2] in (['language', 'expressions'], ['language', 'statements'], ['annexB', 'built-ins'], ['annexB', 'language']) else 2])]
head('Folder')
for k, v in group(folder): row('`%s`' % k, v)
print('\n## By feature of the front matter\n\nA test can have several. Features came with ES2015, so older things have none.\n')
head('Feature')
for k, v in group(lambda p: features[p]): row('`%s`' % k, v)
print('\n## By what the text needs\n\nFrom the syntax tree of each test and of the harness files that it includes ("bench census"), without what every test needs through\n`assert.js` and `sta.js`: ' + ', '.join(sorted(base)) + '.\n')
head('Need')
for k, v in group(lambda p: (needs[p] or set()) - base, 5): row(k, v)

# The order: what a new engine that has the base should add next. A step takes the need that most tests wait for, where a test that waits for
# n things counts 1/n^2 for each; language first, and what the harness files need for that comes along as "library".
print('\n## An order for a new engine\n')
print('Only the tests that `left-out/new-engine.txt` leaves, without the %s that have to be refused (they need the parser alone; see README.md).' % format(sum(needs[p] is None for p in ours), ','))
def order(paths, allowed, have):
    wait = {p: needs[p] - have for p in paths}
    total, done, steps = len(wait), sum(not w for w in wait.values()), []
    steps.append(('what every test needs', done, done))
    while True:
        score, gain = collections.Counter(), collections.Counter()
        for w in wait.values():
            w = {x for x in w if allowed(x)}
            for x in w:
                score[x] += 1 / len(w) ** 2
                if len(w) == 1: gain[x] += 1
        if not score: break
        best = max(score, key=lambda x: (score[x], x))
        have.add(best)
        before = done
        for w in wait.values(): w.discard(best)
        done = sum(not any(allowed(x) for x in w) for w in wait.values())
        steps.append((best, done - before, done))
    return total, steps
def show(title, paths, allowed, have, least):
    total, steps = order(paths, allowed, have)
    print('\n### %s (%s tests)\n\n| | Add | New tests that can run | All so far |\n|---:|---|---:|---:|' % (title, format(total, ',')))
    rest = []
    for i, (name, new, done) in enumerate(steps):
        print('| %d | %s | %s | %s, %.0f%% |' % (i, name.replace('|', '\\|'), format(new, ','), format(done, ','), 100 * done / total))
language = [p for p in ours if p.startswith('test/language/') and needs[p] is not None]
have = set(base)
print('\nWhat every test needs, through `assert.js` and `sta.js`: ' + ', '.join(sorted(base)) + '.')
show('Language: `test/language`', language, lambda x: not x.startswith('library ') and x != '$262', have, 1)
library = collections.Counter(n for p in language for n in needs[p] if n.startswith('library ') and n not in base)
print('\nParts of the library that these tests name too, and how many do: ' + ', '.join('%s %s' % (n[8:], format(c, ',')) for n, c in library.most_common(14)) + '.')
have = {n for v in needs.values() if v for n in v if not n.startswith('library ')} | base
show('Library: `test/built-ins`, with the language complete', [p for p in ours if p.startswith('test/built-ins/') and needs[p] is not None], lambda x: x.startswith('library '), have, 1)
first = collections.Counter(p.split('/')[2] for p in ours if p.startswith('test/built-ins/') and needs[p] is not None and not any(n.startswith('library ') and n not in base for n in needs[p]))
print('\nThe first line is the tests of what is in the base, by folder: ' + ', '.join('%s %s' % (n, format(c, ',')) for n, c in first.most_common(8)) + '.')
