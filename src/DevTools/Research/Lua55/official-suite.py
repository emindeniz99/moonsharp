#!/usr/bin/env python3
"""Runs the official test suite of Lua 5.5.1 and compares, file by file, with official-suite.txt.

    python3 official-suite.py             # exit code 1 when a file passes, stops or stops elsewhere than listed
    python3 official-suite.py --update    # writes official-suite.txt anew
    python3 official-suite.py math goto   # only these files, compared with their lines

A file of the suite passes or stops at its first failed check; official-suite.txt has which, and the line of the stop
in the file. The reasons are in official-suite.md. REGISTER_VM=0 runs the stack engine, as in the other runners.

The suite is downloaded once (MOONSHARP_LUA_TESTS_CACHE, default ~/.cache/moonsharp-lua-tests) and checked against
its SHA-256. It is data: its files are read by the interpreter of this repository and nothing of it is built or run
by the machine. Needs the .NET SDK on the PATH.
"""
import hashlib, os, re, subprocess, sys, tarfile, urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..', '..', '..'))
CACHE = os.environ.get('MOONSHARP_LUA_TESTS_CACHE') or os.path.expanduser('~/.cache/moonsharp-lua-tests')
URL = 'https://www.lua.org/tests/lua-5.5.1-tests.tar.gz'
SHA = 'da07b543872dc0bb2ff12aabd0c248578d78df3eb6b67efdc537a46d455c7f31'
EXPECTED = os.path.join(HERE, 'official-suite.txt')
# The flags of the suite's portable run (all.lua), in front of the first line so that line numbers stay.
PORTABLE = '_port = true _soft = true _nomsg = true '
SECONDS = 60


def suite():
    archive = os.path.join(CACHE, 'lua-5.5.1-tests.tar.gz')
    if not os.path.exists(archive):
        os.makedirs(CACHE, exist_ok=True)
        with urllib.request.urlopen(urllib.request.Request(URL, headers={'User-Agent': 'curl/8'}), timeout=120) as r:
            data = r.read()
        with open(archive, 'wb') as f:
            f.write(data)
    if hashlib.sha256(open(archive, 'rb').read()).hexdigest() != SHA:
        sys.exit('%s: the SHA-256 is not the pinned one' % archive)
    folder = os.path.join(CACHE, 'lua-5.5.1-tests')
    if not os.path.isdir(folder):
        with tarfile.open(archive) as t:
            t.extractall(CACHE, filter='data')
    return folder


def runner():
    out = os.path.join(CACHE, 'msrun')
    build = subprocess.run(['dotnet', 'build', '-c', 'Release', '-nologo', '-v', 'quiet', '-o', out,
                            os.path.join(ROOT, 'src', 'DevTools', 'Research', 'Lua52', 'msrun')],
                           stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
    if build.returncode != 0:
        sys.exit(build.stdout)
    return os.path.join(out, 'msrun.dll')


def run(dll, folder, name):
    """'passes', or 'stops N' with the line of the file where the check that failed was called."""
    temp = os.path.join(CACHE, 'run-' + name)
    with open(os.path.join(folder, name), 'rb') as f:
        source = f.read()
    with open(temp, 'wb') as f:
        f.write(PORTABLE.encode() + source)
    env = dict(os.environ, MS_BYTES='1', MS_STACK='1', MS_DUMPS='1', LUA_LOCATIONS='1', LUA_VERSION='5.5')
    try:
        done = subprocess.run(['dotnet', dll, temp], cwd=folder, env=env, timeout=SECONDS,
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    except subprocess.TimeoutExpired:
        return 'does not end in %d seconds' % SECONDS
    if done.returncode == 0:
        return 'passes'
    lines = re.findall(re.escape('run-' + name) + r':(\d+)', done.stdout.decode('latin-1'))
    return 'stops ' + (lines[-1] if lines else '?')


def main():
    update = '--update' in sys.argv
    only = [a if a.endswith('.lua') else a + '.lua' for a in sys.argv[1:] if not a.startswith('--')]
    expected, skipped = {}, {}
    for line in open(EXPECTED, encoding='utf-8'):
        if line.strip() and not line.startswith('#'):
            name, result = line.rstrip('\n').split(' ', 1)
            (skipped if result.startswith('not run') else expected)[name] = result
    folder, dll = suite(), runner()
    names = sorted(n for n in os.listdir(folder) if n.endswith('.lua') and n not in skipped and (not only or n in only))
    got, wrong = {}, 0
    for name in names:
        got[name] = run(dll, folder, name)
        if got[name] != expected.get(name):
            wrong += 1
            print('%-14s %s, and official-suite.txt says: %s' % (name, got[name], expected.get(name, 'nothing')))
    print('%d of %d files pass, %d stop; %d not as official-suite.txt says'
          % (sum(r == 'passes' for r in got.values()), len(got), sum(r != 'passes' for r in got.values()), wrong))
    if update and not only:
        head = [l for l in open(EXPECTED, encoding='utf-8') if l.startswith('#')]
        rows = dict(got, **skipped)
        with open(EXPECTED, 'w', encoding='utf-8', newline='\n') as f:
            f.writelines(head)
            f.writelines('%s %s\n' % (n, rows[n]) for n in sorted(rows))
        return 0
    return 1 if wrong else 0


if __name__ == '__main__':
    sys.exit(main())
