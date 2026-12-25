#!/usr/bin/env python3
"""quickjs-tests.py [--write] PROGRAM...: QuickJS-ng's own tests/*.js, which setup.sh brings at its pinned commit, through our engine: quickjs-tests.py dotnet out/app.dll
A file decides itself: it throws when something is wrong. Those that need the modules of QuickJS-ng, its call sites or workers are left out. A file that fails is run in Node too,
which tells a rule of QuickJS-ng from one of the language. Ends with 1 when a file fails that is not in expected/quickjs-tests.txt, or when one ends in an exception of .NET or
hangs. --write makes that list anew."""
import collections, glob, os, re, subprocess, sys, tempfile
from concurrent.futures import ThreadPoolExecutor
here = os.path.dirname(os.path.abspath(__file__)); tests = os.path.join(os.environ.get('JS_CONFORMANCE', os.path.expanduser('~/.cache/javascript-conformance')), 'quickjs-ng/tests')
write = '--write' in sys.argv; program = [a for a in sys.argv[1:] if a != '--write']; known = os.path.join(here, 'expected/quickjs-tests.txt'); work = tempfile.mkdtemp()
NEEDS = re.compile(r'qjs:|from "(std|os)"|\b(std|os|bjson)\.|scriptArgs|prepareStackTrace|callSite')
HEAD = 'globalThis.print ??= () => {}; globalThis.gc ??= () => {};'

def run(command, name, text, suffix, *more):
    path = os.path.join(work, name + suffix)
    with open(path, 'w', encoding='utf-8') as f: f.write(text)
    try: got = subprocess.run(command + [path, *more], capture_output=True, timeout=60, cwd=tests); return got.returncode, (got.stdout + got.stderr).decode('utf-8', 'replace').strip()
    except subprocess.TimeoutExpired: return 99, 'hangs'

def one(path):
    name = os.path.basename(path); source = open(path, encoding='utf-8').read()
    if name.startswith('fixture_') or 'worker' in name or name in ('assert.js', 'microbench.js', 'test_loop.js', 'empty.js'): return name, 'is no test', ''
    if NEEDS.search(source): return name, 'left out', ''
    module = re.search(r'^\s*(import\s*[\w{*"\']|export\s)', source, re.M); load = '%s\nawait import(%s);\n' % (HEAD, ascii(path))
    code, text = run(program + ['run'], name, load if module else (HEAD if not re.match(r'\s*["\']use strict', source) else '"use strict";' + HEAD) + source, '.own.mjs' if module else '.js', '20000', '2000000000')
    broken = 'hangs' if code == 99 else 'BROKEN' if 'Unhandled exception. System' in text or code > 128 or code < 0 else ''
    if not broken and not code and not re.search(r'^(unhandled|\w*Error)\b', text, re.M): return name, 'passes', ''
    there, _ = run(['node', '--no-warnings', '--expose-gc'], name, load if module else HEAD + ' require("vm").runInThisContext(require("fs").readFileSync(%s, "utf8"));' % ascii(path), '.node.mjs' if module else '.cjs')
    return name, broken or ('fails, and in Node' if there else 'fails'), re.sub(re.escape(work) + r'/|' + re.escape(tests) + '/', '', text.split('\n')[0])[:150]

if not os.path.isdir(tests): sys.exit('setup.sh first')
with ThreadPoolExecutor(4) as pool: all = list(pool.map(one, sorted(glob.glob(tests + '/*.js'))))
print(', '.join('%d %s' % (n, k) for k, n in collections.Counter(a[1] for a in all).most_common()))
failed = ['%s | %s | %s' % a for a in all if a[1] not in ('passes', 'left out', 'is no test')]
if write: open(known, 'w', encoding='utf-8').write('\n'.join(failed) + '\n')
names = {l.split(' | ')[0] for l in open(known, encoding='utf-8')} if os.path.exists(known) else set()
new = [l for l in failed if l.split(' | ')[0] not in names or '| BROKEN |' in l or '| hangs |' in l]
print('\n'.join('NEW ' + l for l in new)); sys.exit(bool(new))
