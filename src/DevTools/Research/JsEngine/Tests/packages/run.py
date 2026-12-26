#!/usr/bin/env python3
"""run.py [NAME]... -- PROGRAM...: packages of npm as they come, in this engine and in Node 24: which files run is found by Modules/Packages. packages.txt has name, version and
hash of each and what it needs; they are downloaded once into JS_PACKAGES (~/.cache/js-packages) and never run a script of their own to install. NAME.js here uses the library as
`lib` and says what it finds with log(name, f). Each library comes by require() and by import, whose files are often others, ours by import once more without the condition
"node", and by import with only those files that JsPackages.Collect finds. Both engines get the same clock, timers and random numbers. TIMES=1 prints how long each takes, NODE is another node."""
import base64, hashlib, io, json, os, subprocess, sys, tarfile, time, urllib.request
from concurrent.futures import ThreadPoolExecutor
here = os.path.dirname(os.path.abspath(__file__)); cache = os.environ.get('JS_PACKAGES', os.path.expanduser('~/.cache/js-packages'))

# How many lines differ on purpose without "node": another file of the package, a module and so strict code, which throws where this one did nothing.
STRICT = {'underscore': 3}

def packages():
    """name: (version, hash, names of what it needs)"""
    lines = [l.split() for l in open(os.path.join(here, 'packages.txt')) if not l.startswith('#')]
    return {l[0]: (l[1], l[2], l[3:]) for l in lines}

ALL = packages()

# Tools whose main file is for the files of Node: which one is the library. They work on texts of ours, `texts` in their script: every kind of syntax that the tests have.
ENTRY = {'prettier': 'prettier/standalone', 'coffeescript': 'coffeescript/lib/coffeescript/coffeescript'}
TOOLS = {'@babel/standalone', 'coffeescript', 'prettier', 'terser'}
TEXTS = ['accessors', 'arguments', 'array', 'bigint', 'closures', 'collections', 'data', 'errors', 'generator-loops', 'iterators', 'kept-results', 'language', 'mixed', 'objects', 'order', 'parts', 'patterns', 'private', 'proxy', 'regexp', 'rest', 'review', 'semantics', 'string', 'syntax', 'texts', 'ticks']

def script(name): return os.path.join(here, name.replace('@', '').replace('/', '-') + '.js')

def fetch(name):
    version, digest, _ = ALL[name]
    folder = os.path.join(cache, name + '-' + version)
    if not os.path.isdir(folder):
        data = urllib.request.urlopen('https://registry.npmjs.org/%s/-/%s-%s.tgz' % (name, name.split('/')[-1], version)).read(); kind, want = digest.split('-', 1)
        if base64.b64encode(hashlib.new(kind, data).digest()).decode() != want: sys.exit(name + ': the hash is another')
        tarfile.open(fileobj=io.BytesIO(data)).extractall(folder, filter='data')
    return os.path.join(folder, next(d for d in os.listdir(folder) if os.path.isdir(os.path.join(folder, d))))

def install(names, folder):
    """The packages, with all that they need, as links in folder/node_modules."""
    open_, done = list(names), set()
    while open_:
        name = open_.pop()
        if name in done: continue
        done.add(name); open_ += ALL[name][2]; link = os.path.join(folder, 'node_modules', name); os.makedirs(os.path.dirname(link), exist_ok=True)
        if os.path.islink(link): os.remove(link)
        os.symlink(fetch(name), link)

def one(name, program):
    folder = os.path.join(cache, 'run', name); install([name], folder)
    def write(file, text):
        with open(os.path.join(folder, file), 'w', encoding='utf-8') as f: f.write(text)
    write('common.cjs', open(os.path.join(here, 'common.js'), encoding='utf-8').read())
    if name in TOOLS: write('texts.json', json.dumps({k: open(os.path.join(here, '..', k + '.js'), encoding='utf-8').read() for k in TEXTS}))
    entry = ENTRY.get(name, name)
    write('script.cjs', '(function () {\nconst { log, show, callAll, setTimeout, clearTimeout, setInterval, clearInterval, end } = common, lib = globalThis.library;\n%s\nend();\n})();\n' % open(script(name), encoding='utf-8').read())
    write('require.cjs', "require('./common.cjs'); globalThis.library = require('%s'); require('./script.cjs');\n" % entry)
    write('import.mjs', "import './common.cjs'; import * as all from '%s'; globalThis.library = all.default ?? all; globalThis.named = all; await import('./script.cjs');\n" % (entry if name != 'coffeescript' else entry + '.js'))
    env, node = dict(os.environ, TZ='UTC', NODE_ENV='development'), [os.environ.get('NODE', 'node'), '--no-warnings', '--preserve-symlinks', '--preserve-symlinks-main']
    ours = program + ['packages', folder]
    commands = {'node require': node + ['require.cjs'], 'node import': node + ['import.mjs'], 'require': ours + ['./require.cjs', 'node'], 'import': ours + ['./import.mjs', 'node'], 'import without "node"': ours + ['./import.mjs'], 'bundle': ours + ['./import.mjs', 'node']}
    texts, times = {}, {}
    for kind, command in commands.items():
        start = time.time()
        try: got = subprocess.run(command, cwd=folder, capture_output=True, timeout=120, env=dict(env, JS_BUNDLE='1') if kind == 'bundle' else env); texts[kind] = (got.stdout + got.stderr).decode('utf-8', 'replace').rstrip().split('\n')
        except subprocess.TimeoutExpired: texts[kind] = ['it takes more than two minutes']
        times[kind] = time.time() - start
    said, bad = [], False
    for kind in ('require', 'import', 'import without "node"', 'bundle'):
        theirs, mine = texts['node ' + ('require' if kind == 'require' else 'import')], texts[kind]
        other = [k for k in range(max(len(theirs), len(mine))) if (theirs[k] if k < len(theirs) else None) != (mine[k] if k < len(mine) else None)]
        if name in STRICT and len(other) == STRICT[name] and kind.endswith('"'): other = []
        bad |= bool(other); said.append('%s %d lines%s' % (kind, len(theirs), ' the same' if not other else ', %d differ' % len(other)) + (' (%.2f s)' % times[kind] if os.environ.get('TIMES') else ''))
        for k in other[:int(os.environ.get('SHOW', 3))]:
            a, b = (t[k] if k < len(t) else '(nothing)' for t in (theirs, mine)); at = max(0, next((i for i in range(min(len(a), len(b))) if a[i] != b[i]), min(len(a), len(b))) - 60)
            said.append('\n  %s\n   < %s\n   > %s\n' % (a[:60], a[at:at + 200], b[at:at + 200]))
    return bad, '%s %s: %s' % (name, ALL[name][0], ', '.join(said).replace('\n,', '\n'))

def main():
    names, program = sys.argv[1:sys.argv.index('--')], sys.argv[sys.argv.index('--') + 1:]
    names = names or [n for n in ALL if os.path.exists(script(n))]; bad = False
    for name in names: fetch(name)
    with ThreadPoolExecutor(1 if os.environ.get('TIMES') else 4) as pool:
        for wrong, text in pool.map(lambda n: one(n, program), names): print(text, flush=True); bad |= wrong
    sys.exit(bad)

if __name__ == '__main__': main()
