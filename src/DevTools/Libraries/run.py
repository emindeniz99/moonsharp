#!/usr/bin/env python3
"""Runs pure-Lua libraries from LuaRocks on this interpreter and on PUC-Rio Lua, and compares what they print.

run.py [--update] [NAME ...]    all libraries of libraries.txt, or the named ones

It fails when a result is not the one in expected.txt; --update writes that file anew. SHOW=40 prints the first 40
lines of each difference.

Downloads go into a cache outside the repository (MOONSHARP_LIBRARIES_CACHE, default ~/.cache/moonsharp-libraries):
the source rocks of libraries.txt and the sources of Lua 5.2.4 and 5.5.1, each checked against its SHA-256. None of
that code is run by a build tool: the rockspec is read with an empty environment for its table of modules, and Lua
is compiled with cc from its .c files. Needs cc, python3 and the .NET SDK.

For each library and each language version: cases/NAME.lua, about ten lines that use the library, on lua and on
the fork with all modules, with the soft and with the hard sandbox; and the library's own tests where
libraries.txt names them: "tests FOLDER/FILE.lua", or "busted FOLDER/spec" for specs, which busted.lua runs; "tests@5.2 ..." runs them with that version only.
"""
import collections, hashlib, os, re, shutil, subprocess, sys, tarfile, urllib.request, zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
CACHE = os.environ.get('MOONSHARP_LIBRARIES_CACHE') or os.path.expanduser('~/.cache/moonsharp-libraries')
LUA = {
    # The last entry: what LUA_USE_LINUX is in that version, without readline.
    '5.2': ('https://www.lua.org/ftp/lua-5.2.4.tar.gz', 'b9e2e4aad6789b3b63a056d442f7b39f0ecfca3ae0f1fc0ae4e9614401b69f4b',
            ['-DLUA_USE_POSIX', '-DLUA_USE_DLOPEN', '-DLUA_USE_STRTODHEX', '-DLUA_USE_AFORMAT', '-DLUA_USE_LONGLONG']),
    '5.5': ('https://www.lua.org/ftp/lua-5.5.1.tar.gz', '1c4b4068d67061f2a2231ad2b5422e77acea1487ea9890f6320af614f4373dce',
            ['-DLUA_USE_LINUX']),
}

# Libraries whose own tests load what string.dump gave. A script may not by default (ScriptOptions.BinaryChunks), so
# their tests run with dumps allowed; the others keep the default.
DUMPS = {'binser'}


def fetch(url, sha, name):
    path = os.path.join(CACHE, 'downloads', name)
    if not os.path.exists(path):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with urllib.request.urlopen(urllib.request.Request(url, headers={'User-Agent': 'curl/8'}), timeout=120) as r:
            data = r.read()
        with open(path, 'wb') as f:
            f.write(data)
    if hashlib.sha256(open(path, 'rb').read()).hexdigest() != sha:
        sys.exit('%s: the SHA-256 is not the pinned one' % path)
    return path


def inside(base, name):
    return os.path.realpath(os.path.join(base, name)).startswith(os.path.realpath(base) + os.sep)


def unpack(archive, to):
    """Files only, and only below the folder: an archive is data."""
    if archive.endswith('.zip') or archive.endswith('.rock'):
        with zipfile.ZipFile(archive) as z:
            for m in z.infolist():
                if inside(to, m.filename) and (m.external_attr >> 16) & 0o170000 != 0o120000:
                    z.extract(m, to)
    else:
        with tarfile.open(archive) as t:
            t.extractall(to, filter='data')


def lua(version):
    exe = os.path.join(CACHE, 'lua-' + version)
    if not os.path.exists(exe):
        url, sha, flags = LUA[version]
        src = os.path.join(CACHE, 'lua-src-' + version)
        shutil.rmtree(src, ignore_errors=True)
        os.makedirs(src)
        unpack(fetch(url, sha, os.path.basename(url)), src)
        files = [os.path.join(r, f) for r, _, fs in os.walk(src) for f in fs
                 if f.endswith('.c') and f != 'luac.c' and os.path.basename(r) == 'src']
        subprocess.check_call([os.environ.get('CC', 'cc'), '-O2', '-std=gnu99', '-o', exe] + flags + files + ['-lm', '-ldl'])
    return exe


def install(name, rock, sha):
    """The modules of the rock in one folder, as luarocks lays them out. A rock without a source rock on luarocks.org
    has the address of its source archive after its name; the rockspec is in the archive then."""
    rock, _, url = rock.partition(' ')
    tree = os.path.join(CACHE, 'tree', rock)
    source = os.path.join(CACHE, 'source', rock)
    if os.path.exists(tree):
        return tree, source
    shutil.rmtree(source, ignore_errors=True)
    os.makedirs(source)
    unpack(fetch(url or 'https://luarocks.org/%s.src.rock' % rock, sha, rock + (os.path.splitext(url)[1] == '.zip' and '.zip' or '.tar.gz' if url else '.src.rock')), source)
    for root, _, files in list(os.walk(source)):
        for f in files:
            if f.endswith(('.tar.gz', '.tgz', '.zip')):
                unpack(os.path.join(root, f), root)
    spec = sorted(os.path.relpath(os.path.join(r, f), source) for r, _, fs in os.walk(source) for f in fs
                  if f == rock + '.rockspec' and r[len(source):].count(os.sep) < 2)[0]
    out = subprocess.check_output([lua('5.5'), os.path.join(HERE, 'spec.lua'), os.path.join(source, spec)], text=True)
    modules = [l.split('\t')[1:] for l in out.splitlines() if l.startswith('module\t')]
    # The folder that holds the files the rockspec names: the one below the rock, as a rule.
    bases = [source] + [os.path.join(source, d) for d in sorted(os.listdir(source)) if os.path.isdir(os.path.join(source, d))]
    base = next(b for b in bases if all(os.path.exists(os.path.join(b, f)) for _, f in modules))
    for module, f in modules:
        if not re.fullmatch(r'[\w.-]+', module):
            continue
        to = os.path.join(tree + '.part', module.replace('.', '/') + '.lua')
        os.makedirs(os.path.dirname(to), exist_ok=True)
        shutil.copyfile(os.path.join(base, f), to)
    os.rename(tree + '.part', tree)
    return tree, source


def runner():
    out = os.path.join(CACHE, 'run')
    subprocess.check_call(['dotnet', 'build', '-c', 'Release', os.path.join(HERE, 'run'), '-o', out, '-clp:ErrorsOnly', '-nologo', '-v', 'q'],
                          stdout=subprocess.DEVNULL)
    return os.path.join(out, 'run.dll')


def clean(text):
    """Without what differs by design: the position in front of a message, and addresses."""
    text = re.sub(r'(?m)^(ERROR |\S*lua-5\.\d: )', 'ERROR ', text)
    text = re.sub(r'(?s)\nstack traceback:.*', '\n', text)
    text = re.sub(r'(?s)(module \'[^\']*\' not found).*', r'\1\n', text)
    text = re.sub(r"from file '[^']*/([^/']+)'", r"from file '\1'", text)
    # Lua shortens the name of a chunk in a message ("...es/tree/x.lua:5:"); the name and the line stay.
    text = re.sub(r'[^\s\'":]*[/.]([\w-]+\.lua):(\d+):', r'\1:\2:', text)
    return re.sub(r'0x[0-9a-fA-F]{6,}|(?<=: )[0-9A-F]{8}\b', 'ADDRESS', text)


def run(command, cwd, paths, dumps=False):
    env = dict(os.environ, LUA_PATH=paths, LUA_CPATH='', LUA_INIT='', LC_ALL='C', TZ='UTC', MS_DUMPS='1' if dumps else '')
    try:
        p = subprocess.run(command, cwd=cwd, env=env, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=120)
        return clean(p.stdout.decode('latin1'))
    except subprocess.TimeoutExpired:
        return 'TIMEOUT'


NEEDS = re.compile(r"ERROR .*attempt to (?:call|index) (?:a nil value \((?:global|field|upvalue|local) '([^']+)'\)|(?:global|field|upvalue|local) '([^']+)' \(a nil value\))")


def compare(ours, real):
    if ours == real:
        return 'same'
    needs = NEEDS.search(ours)
    if needs:
        return 'needs ' + (needs.group(1) or needs.group(2))
    # Lines that only one of the two has. The order of pairs() is no difference: Lua's own changes from run to run,
    # so lines count as equal in any order, and with their characters in any order ({"a":1,"b":2}).
    a, b = (collections.Counter(''.join(sorted(l)) for l in text.split('\n')) for text in (real, ours))
    lines = max(sum((a - b).values()), sum((b - a).values()))
    return '%d lines differ' % lines if lines else 'same'


def main():
    update = '--update' in sys.argv
    wanted = [a for a in sys.argv[1:] if not a.startswith('--')]
    expected_file = os.path.join(HERE, 'expected.txt')
    expected = dict(l.rstrip('\n').split('\t', 1) for l in open(expected_file, encoding='utf-8')) if os.path.exists(expected_file) else {}
    unexpected = 0
    dll = runner()
    entries = [[x.strip() for x in l.split('|')] for l in open(os.path.join(HERE, 'libraries.txt'), encoding='utf-8') if l.strip() and not l.startswith('#')]
    # Every library is on the path of every other: luassert needs say, and the tests need luassert.
    trees = [install(e[0], e[1], e[2])[0] for e in entries]
    for name, rock, sha, licence, suite in entries:
        if wanted and name not in wanted:
            continue
        tree, source = install(name, rock, sha)
        paths = ';'.join('%s/?.lua;%s/?/init.lua' % (t, t) for t in [tree] + [t for t in trees if t != tree]) + ';./?.lua;./?/init.lua'
        cells = []
        for version in ('5.5', '5.2'):
            use = os.path.join('cases', name + '.lua')  # as lua is given it: a framework prints the name
            real = run([lua(version), use], HERE, paths)
            cell = ['Lua fails' if 'ERROR ' in real else 'Lua ok']
            for modules in ('complete', 'soft', 'hard'):
                ours = run(['dotnet', dll, version, modules, use], HERE, paths)
                cell.append(modules + ' ' + compare(ours, real))
                show(name, version, modules, real, ours)
            if suite != '-':
                kind, _, where = suite.partition(' ')
                kind, _, only = kind.partition('@')
                if only and only != version:
                    cells.append(version + ': ' + ', '.join(cell))
                    continue
                folder, _, script = where.rpartition('/')
                cwd = os.path.join(source, folder)
                command = [script]
                if kind == 'busted':
                    # A folder of specs; the working directory is the one above it, as with busted.
                    command = [os.path.join(HERE, 'busted.lua')] + sorted(os.path.join(script, f) for f in os.listdir(os.path.join(cwd, script)) if f.endswith('_spec.lua'))
                real = run([lua(version)] + command, cwd, paths)
                ours = run(['dotnet', dll, version, 'complete'] + command, cwd, paths, name in DUMPS)
                failures = len(re.findall(r'(?m)^(?:FAIL|ERROR) ', real))
                cell.append('tests %s (of %d lines%s)' % (compare(ours, real), real.count('\n'), ', %d failures in Lua' % failures if failures else ''))
                show(name, version, 'tests', real, ours)
            cells.append(version + ': ' + ', '.join(cell))
        summary = '; '.join(cells)
        if summary != expected.get(name):
            unexpected += 1
        print('%-16s %s%s' % (name, summary, '' if summary == expected.get(name) else '   <-- new'))
        expected[name] = summary
    if update:
        with open(expected_file, 'w', encoding='utf-8') as f:
            f.writelines('%s\t%s\n' % (e[0], expected[e[0]]) for e in entries if e[0] in expected)
    print('%d results are not those of expected.txt%s' % (unexpected, ' (written anew)' if update else ''))
    return 1 if unexpected and not update else 0


def show(name, version, what, real, ours):
    if ours != real and os.environ.get('SHOW'):
        import difflib
        print('--- %s %s %s' % (name, version, what))
        print('\n'.join(list(difflib.unified_diff(real.split('\n'), ours.split('\n'), 'lua', 'fork', lineterm='', n=0))[:int(os.environ['SHOW'])]))


if __name__ == '__main__':
    sys.exit(main())
