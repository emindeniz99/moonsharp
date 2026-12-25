#!/usr/bin/env python3
"""run.py [NAME]... -- PROGRAM...: libraries of npm in this engine against Node. packages.txt has name, version, file and hash of each; they are downloaded once into
JS_PACKAGES (~/.cache/js-packages) and never run a script of their own to install. NAME.js here uses the library as `lib` and says what it finds with log(name, f).
Both engines get the same clock, timers and random numbers. TIMES=1 prints how long each takes."""
import base64, hashlib, io, json, os, re, subprocess, sys, tarfile, time, urllib.request
here = os.path.dirname(os.path.abspath(__file__)); cache = os.environ.get('JS_PACKAGES', os.path.expanduser('~/.cache/js-packages'))
names, program = sys.argv[1:sys.argv.index('--')], sys.argv[sys.argv.index('--') + 1:]

def fetch(name, version, digest):
    folder = os.path.join(cache, name + '-' + version)
    if not os.path.isdir(folder):
        data = urllib.request.urlopen('https://registry.npmjs.org/%s/-/%s-%s.tgz' % (name, name, version)).read(); kind, want = digest.split('-', 1)
        if base64.b64encode(hashlib.new(kind, data).digest()).decode() != want: sys.exit(name + ': the hash is another')
        tarfile.open(fileobj=io.BytesIO(data)).extractall(folder, filter='data')
    return os.path.join(folder, 'package')

NODE = '''const real = setTimeout, print = console.log, v = require('vm').runInThisContext(require('fs').readFileSync(process.argv[1], 'utf8'), { filename: 'package.js' }); real(() => print(v()), 1);'''
bad = 0
for line in open(os.path.join(here, 'packages.txt')):
    name, version, path, digest = line.split()
    script = os.path.join(here, name + '.js')
    if names and name not in names or not os.path.exists(script): continue
    source = open(os.path.join(fetch(name, version, digest), path), encoding='utf-8-sig').read(); file = os.path.join(cache, name + '.run.js')
    source = re.sub(r'export\s*\{([^{}]*)\};?\s*$', lambda m: 'Object.assign(module.exports, { ' + ', '.join(re.sub(r'(\S+) as (\S+)', r'\2: \1', x) for x in m[1].split(',')) + ' });', source) # a module with all in one file
    with open(file, 'w', encoding='utf-8') as f: f.write(open(os.path.join(here, 'common.js')).read().replace('/*LIBRARY*/', source).replace('/*SCRIPT*/', open(script).read()))
    texts, times = [], []
    for command in (['node', '--no-warnings', '-e', NODE, file], program + ['run', file, '60000', '4000000000']):
        start = time.time()
        try: got = subprocess.run(command, capture_output=True, timeout=120, env=dict(os.environ, TZ='UTC')); texts.append((got.stdout + got.stderr).decode('utf-8', 'replace').rstrip().split('\n'))
        except subprocess.TimeoutExpired: texts.append(['it takes more than two minutes'])
        times.append(time.time() - start)
    other = [k for k in range(max(map(len, texts))) if [t[k] if k < len(t) else None for t in texts][0] != [t[k] if k < len(t) else None for t in texts][1]]
    print('%s %s: %d lines, %s%s' % (name, version, len(texts[0]), 'the same' if not other else '%d differ' % len(other), ' (%.2f and %.2f s)' % tuple(times) if os.environ.get('TIMES') else ''))
    for k in other[:int(os.environ.get('SHOW', 4))]:
        a, b = (t[k] if k < len(t) else '(nothing)' for t in texts); at = max(0, next((i for i in range(min(len(a), len(b))) if a[i] != b[i]), min(len(a), len(b))) - 60)
        print('  %s\n   < %s\n   > %s' % (a[:60], a[at:at + 200], b[at:at + 200]))
    bad |= bool(other)
sys.exit(bad)
