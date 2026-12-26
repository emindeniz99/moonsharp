#!/usr/bin/env python3
"""called.py WORK: how much of the functions of a library is called when a program uses it.

Run run.py once before: this takes its cache (MOONSHARP_LIBRARIES_CACHE). For each library cases/NAME.lua, about ten lines that use it, runs on
Lua 5.5.1 with a hook that notes each function which is called. The size of a function is the number of its instructions, from
luac, which is built in the folder WORK. What a load would gain that compiles a function at its first call depends on this share
(docs/research/2026-12-25-late-compiling.md)."""
import collections, glob, os, re, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
CACHE = os.environ.get('MOONSHARP_LIBRARIES_CACHE') or os.path.expanduser('~/.cache/moonsharp-libraries')
LUA, SOURCE = os.path.join(CACHE, 'lua-5.5'), os.path.join(CACHE, 'lua-src-5.5')
WORK = os.path.abspath(sys.argv[1]) if len(sys.argv) == 2 else sys.exit(__doc__)
LUAC, HOOK, SEEN = (os.path.join(WORK, f) for f in ('luac', 'hook.lua', 'seen.txt'))
PRELUDE = '''local seen, info = {}, debug.getinfo
debug.sethook(function()
  local i = info(2, "S")
  if i.source:sub(1, 1) == "@" then seen[i.source .. "\\t" .. i.linedefined .. "\\t" .. i.lastlinedefined] = true end
end, "c")
local out = io.open(os.getenv("SEEN"), "w")
local ok, e = pcall(dofile, arg[1])
debug.sethook()
if not ok then io.stderr:write(tostring(e), "\\n") end
for k in pairs(seen) do out:write(k, "\\n") end
out:close()
'''


def functions(path):
    """(kind, first line, last line) of each function of a file, and its instructions. Two on the same lines are one."""
    listing = subprocess.run([LUAC, '-l', '-p', path], stdout=subprocess.PIPE, text=True, errors='replace').stdout
    found = collections.Counter()
    for kind, first, last, count in re.findall(r'^(main|function) <[^\n]*?:(\d+),(\d+)> \((\d+) instructions?', listing, re.M):
        found[kind, int(first), int(last)] += int(count)
    return found


def cover(case):
    """Bytes, instructions outside functions and in them, those in functions that were called, functions, called ones, and an error."""
    trees = sorted(glob.glob(os.path.join(CACHE, 'tree', '*')))
    env = dict(os.environ, SEEN=SEEN, LUA_PATH=';'.join('%s/?.lua;%s/?/init.lua' % (t, t) for t in trees) + ';;')
    done = subprocess.run([LUA, HOOK, case], cwd=HERE, env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, errors='replace', timeout=60)
    called = collections.defaultdict(set)
    for line in open(SEEN, errors='replace'):
        source, first, last = line.rstrip('\n').rsplit('\t', 2)
        called[os.path.normpath(os.path.join(HERE, source[1:]))].add((int(first), int(last)))
    sums = [0] * 6
    for path, lines in called.items():
        if path in (os.path.normpath(case), HOOK):
            continue
        sums[0] += os.path.getsize(path)
        for (kind, first, last), count in functions(path).items():
            if kind == 'main':
                sums[1] += count
                continue
            sums[2] += count
            sums[4] += 1
            if (first, last) in lines:
                sums[3] += count
                sums[5] += 1
    return sums, done.stderr.strip()[-90:]


os.makedirs(WORK, exist_ok=True)
open(HOOK, 'w').write(PRELUDE)
if not os.path.exists(LUAC):
    files = [f for f in glob.glob(SOURCE + '/*/src/*.c') if os.path.basename(f) != 'lua.c']
    subprocess.check_call([os.environ.get('CC', 'cc'), '-O1', '-std=gnu99', '-DLUA_USE_LINUX', '-o', LUAC] + files + ['-lm', '-ldl'])
rows, total = [], [0] * 6
for line in open(os.path.join(HERE, 'libraries.txt')):
    name = line.split('|')[0].strip()
    if name and name[0] != '#':
        rows.append((name,) + cover(os.path.join(HERE, 'cases', name + '.lua')))
print('| Library | Bytes | Functions | Called | Of the instructions in functions, in called ones | Outside functions |\n|---|---:|---:|---:|---:|---:|')
for name, s, error in sorted(rows, key=lambda r: -r[1][0]):
    print('| %s | %d | %d | %d | %.0f%% | %.0f%% |%s' % (name, s[0], s[4], s[5], 100 * s[3] / max(s[2], 1), 100 * s[1] / max(s[1] + s[2], 1), ' stops: ' + error if error else ''))
    total = [a + b for a, b in zip(total, s)]
print('| **All** | %d | %d | %d | **%.0f%%** | %.0f%% |' % (total[0], total[4], total[5], 100 * total[3] / total[2], 100 * total[1] / (total[1] + total[2])))
