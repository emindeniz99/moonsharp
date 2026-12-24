#!/usr/bin/env python3
"""run.py <command of the runner> <cases|monkey|dump|source> <stackKB> <limitMs> <first> <count> <file>...

Runs the hostile runner and starts it again behind a script that ended or hung the process. Prints every case
of a case file, and of the random modes only what a host should never see, then the totals.
Example: run.py "dotnet out/Hostile.dll" cases 1536 3000 1 9999 cases/recursion.txt
"""
import collections, os, shlex, signal, subprocess, sys, threading, time

command, mode, stack, limit = shlex.split(sys.argv[1]), *sys.argv[2:5]
i, end, files = int(sys.argv[5]), int(sys.argv[5]) + int(sys.argv[6]), sys.argv[7:]
hang = float(limit) / 1000 + 60
env = dict(os.environ, DOTNET_GCHeapHardLimit='80000000', MONO_GC_PARAMS='max-heap-size=2g', DOTNET_DbgEnableMiniDump='0')
totals, seen = collections.Counter(), collections.Counter()

def report(name, kind, ms, detail):
    totals[kind] += 1
    key = kind + detail[:120]
    seen[key] += 1
    if mode == 'cases' or (kind not in ('OK', 'INTERRUPTED', 'ERROR') and seen[key] <= 2):
        print('\t'.join((name, kind, ms, detail)), flush=True)

while i < end:
    p = subprocess.Popen(command + [mode, stack, limit, str(i), str(end - i)] + files, env=env, text=True, errors='replace',
                         stdout=subprocess.PIPE, stderr=subprocess.PIPE, start_new_session=True)
    errors, state = [], {'last': time.time(), 'hung': False}
    reader = threading.Thread(target=lambda: [errors.append(l.strip()) for l in p.stderr if len(errors) < 4000], daemon=True)
    reader.start()

    def watch(p=p, state=state):
        while p.poll() is None:
            if time.time() - state['last'] > hang:
                state['hung'] = True
                os.killpg(p.pid, signal.SIGKILL)
            time.sleep(1)
    threading.Thread(target=watch, daemon=True).start()

    current = None
    for line in p.stdout:
        state['last'] = time.time()
        line = line.rstrip('\n')
        if line.startswith('>'):
            current = line[1:].split(' ', 1)
        elif line.startswith('=') and '\t' in line:  # Mono's crash report has lines of '='
            report(*(line[1:].split('\t') + [''] * 4)[:4])
            current = None
        elif line.startswith('  '):
            print(line)
    p.wait()
    reader.join(5)
    if current is None:
        break
    report(current[1], 'HANG' if state['hung'] else 'CRASH', '-', ' / '.join([e for e in errors if e][:6])[:500])
    i = int(current[0]) + 1

print(dict(totals))
