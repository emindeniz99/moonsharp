#!/usr/bin/env python3
"""causes.py [--rounds N] OURS QUICKJS NAME...: where the instructions of our engine go in some programs, by valgrind, against how many QuickJS-ng needs. OURS is the file build/app that
il2cpp.sh makes, not its shell script. A table row for each program, and on stderr its ten functions with the most. Fifty times slower than to run them: four at a time, few rounds."""
import argparse, collections, concurrent.futures, os, re, subprocess, sys, tempfile
a = argparse.ArgumentParser(); a.add_argument('--rounds', type=int, default=2); a.add_argument('ours'); a.add_argument('quickjs'); a.add_argument('names', nargs='+'); o = a.parse_args()
work = os.environ.get('JS_BENCHMARKS', os.path.expanduser('~/.cache/javascript-benchmarks')); tmp = tempfile.mkdtemp()
KINDS = [('collector', r'GC_|WriteBarrier|Object::New|NewSpecific|NewAllocSpecific|SZArrayNew|object_new|memset'), ('regular expressions', r'RegExp|CharSet|CaseRules|^Parser_(Term|Class)'), ('big integers', r'BigInt'),
         ('reading and compiling', r'^(Lexer|Parser|NameTable|Scope|Compiler|NameComparer|Variable)_|SourceText|EvaluateInside'), ('generators, promises', r'Suspend|Resume|StepOnce|Await|Job|Promise|Settle|Generator'),
         ('the loop', r'^Runtime_Run_'), ('calls', r'^Runtime_(Enter|CallKnown|Call|CallWith|CallLibrary|Outside|MakeClosure|Reserve|ReserveList|Return|Bind|Construct)_'),
         ('properties', r'ReadField|WriteField|^Shape|StartOf|ReadElement|WriteElement|KeyOf|^Names?_|AddProperty|GetFrom|Propert|Define|Descriptor|Proxy|^Runtime_(Put|Get|SetItem|SetElement|FindItem)_'),
         ('texts, copying', r'String|Rope|Text|Numeral|memmove|memcpy|Char|Span|Piece|Array_Copy|FastCopy|Join')]

def count(program, name, own):
    end = re.sub(r'(?m)^(\}\)\()\d+', rf'\g<1>{o.rounds}', open(f'{work}/programs/{name}.end.js').read()); end = re.sub(r'"iterationCount":\d+', f'"iterationCount":{o.rounds}', end)
    open(f'{tmp}/{name}.end.js', 'w').write(end); open(f'{tmp}/{name}.list', 'w').write(open(f'{work}/programs/{name}.list').read().replace(f'{work}/programs/{name}.end.js', f'{tmp}/{name}.end.js'))
    out = f'{tmp}/{name}.{own}'
    p = subprocess.run(['valgrind', '--tool=callgrind', f'--callgrind-out-file={out}', program, *(['program'] if own else []), f'{tmp}/{name}.list'], capture_output=True, text=True, errors='replace')
    return int(re.search(r'Collected : (\d+)', p.stderr)[1]), out

def one(name):
    total, out = count(o.ours, name, 1); other, _ = count(o.quickjs, name, 0); c = collections.Counter(); top = []
    for l in subprocess.run(['callgrind_annotate', '--auto=no', '--threshold=99.7', out], capture_output=True, text=True).stdout.split('\n'):
        m = re.match(r'\s*([\d,]+) \(\s*[\d.]+%\)\s+\S*?:(?=[A-Za-z_])(.*)', l)
        if m: n = int(m[1].replace(',', '')); f = m[2].split(' [')[0]; c[next((k for k, r in KINDS if re.search(r, f)), 'other')] += n; top.append((n, re.sub(r"(_m[0-9A-F]{40}|'\d).*", '', f)))
    print(f'{name}: ' + ', '.join(f'{f} {100 * n / total:.1f}' for n, f in top[:10]), file=sys.stderr)
    return f'| {name} | {total / 1e6:,.0f} | {total / other:.2f} | ' + ', '.join(f'{k} {100 * n / total:.0f}%' for k, n in c.most_common(5) if n > total * .04) + ' |'

print('| Program | Million instructions | / QuickJS-ng | Of these |\n|---|---:|---:|---|')
with concurrent.futures.ThreadPoolExecutor(4) as pool:
    for row in pool.map(one, o.names): print(row, flush=True)
