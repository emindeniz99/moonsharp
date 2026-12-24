# What a debugger costs a script that runs: the same three workloads without a debug server, with one and no client,
# with a client of the Debug Adapter Protocol and no breakpoint, with breakpoints that are never hit, and under a step
# over the call. Prints the time of each and the ratio to the first. See README.md.
#   python3 cost.py [rounds]        DBG_HOST, MONO and REGVM choose the host, as for dap.py
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dap import *

HOT = '''local M = {}
function M.loop(n)
  local s = 0
  for i = 1, n do
    s = s + i % 7
    if s > 1000000 then s = s - 1000000 end
  end
  return s
end
local function fib(n)
  if n < 2 then return n end
  return fib(n - 1) + fib(n - 2)
end
function M.calls(n)
  return fib(n)
end
function M.tables(n)
  local t = {}
  for i = 1, n do
    t[i] = { x = i, name = "n" .. (i % 10) }
  end
  local s = 0
  for i = 1, n do
    local e = t[i]
    s = s + e.x + #e.name
  end
  return s
end
function M.unused(x)
  local y = x + 1
  return y
end
return M'''
OTHER = '''function never(x)
  local y = x + 1
  return y
end'''
MAIN = '''local w, n = ...
local f = hot[w]
local t = os.clock()
local r = f(n)
return os.clock() - t'''
WORK = [('loop', 3000000), ('calls', 27), ('tables', 300000)]

def measure(name, attach, client, rounds):
    h = Host(); h.server(); h.script(attach=attach)
    if client is not None and client.get('off'): h.cmd('enable 1 0')
    d = None
    times = []
    try:
        # The files load with the debugger there, as in a game: their breakpoints exist before the first call.
        if client is not None:
            d = Dap(h.port)
        job = h.run(HOT.replace('return M', 'hot = M'), '/work/hot.lua')
        if client is not None: d.attach(client.get('bps') or {})
        h.result(job); h.result(h.run(OTHER, '/work/other.lua'))
        if client is not None and client.get('bps'):
            for path, lines in client['bps'].items(): d.bp(path, lines)
        for w, n in WORK:
            best = None
            for _ in range(rounds):
                if client is not None and client.get('step'):
                    d.bp('/work/main.lua', [3])
                    job = h.run(MAIN.replace('...', '"%s", %d' % (w, n)), '/work/main.lua')
                    d.stopped(); d.go('next'); d.stopped(); d.go('next'); d.stopped()
                    d.bp('/work/main.lua', []); d.go()
                else:
                    job = h.run(MAIN.replace('...', '"%s", %d' % (w, n)), '/work/main.lua')
                r = h.result(job, 600)
                if not r.startswith('OK '): raise Exception(name + ' ' + w + ': ' + r)
                t = float(r[3:]); best = t if best is None or t < best else best
            times.append(best)
    finally:
        if d: d.close()
        h.close()
    return times

SCENARIOS = [
    ('no debug server', False, None),
    ('attached, no client', True, None),
    ('client, no breakpoint', True, {}),
    ('breakpoint in another file', True, {'bps': {'/work/other.lua': [2]}}),
    ('breakpoint in the hot file, a line that does not run', True, {'bps': {'/work/hot.lua': [30]}}),
    ('conditional breakpoint in each hot loop, never true', True, {'bps': {'/work/hot.lua': [dict(line=l, condition='n == -1') for l in (5, 12, 24)]}}),
    ('step over the call', True, {'step': True}),
    # What a run between two stops would cost if nothing looked at each instruction: the debugger is there and off.
    ('client, Script.DebuggerEnabled false', True, {'off': True}),
]

if __name__ == '__main__':
    rounds = int(sys.argv[1]) if len(sys.argv) > 1 else 3
    only = sys.argv[2:]   # parts of the names of the scenarios to run, all without
    base = None
    print('%-56s %s  geomean' % ('', '  '.join('%-16s' % w for w, _ in WORK)))
    for name, attach, client in SCENARIOS:
        if only and base and not any(o in name for o in only): continue
        t = measure(name, attach, client, rounds)
        base = base or t
        ratios = [a / b for a, b in zip(t, base)]
        geo = 1.0
        for r in ratios: geo *= r
        geo **= 1.0 / len(ratios)
        print('%-56s %s  %6.2f' % (name, '  '.join('%7.3f s %6.2f' % (a, r) for a, r in zip(t, ratios)), geo), flush=True)
