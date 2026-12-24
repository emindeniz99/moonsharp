# steps.py <folder of steps.sh> <case> [least]: where the instructions of one operation go, as a tree of calls. Each line:
# with the functions below it, by itself, name. A function that the compiler put into another one counts there.
import array, bisect, collections, os, re, subprocess, sys

folder, case, least = sys.argv[1], sys.argv[2], float(sys.argv[3]) if len(sys.argv) > 3 else 8
number, n = next((l.split()[0], float(l.split()[2])) for l in open(folder + '/labels') if l.split()[1] == case)
symbols = []

def short(name):
    name = re.sub(r'\[OptimizedTier1\]$|\[Optimized\]$', '', name)
    name = re.sub(r'(_m[0-9A-F]{20,}\w*|\(.*\))', '', name)
    name = re.sub(r'\[[\w. ]*\]', '', name).strip().split(' ')[-1] if '(wrapper' not in name else name
    return name.replace('MoonSharp.Interpreter.', '').replace('Execution.VM.', '')

if os.path.exists(folder + '/map'):
    for l in open(folder + '/map'):
        p = l.rstrip().split(' ', 2)
        if len(p) == 3: symbols.append((int(p[0], 16), int(p[1], 16), short(p[2])))
regions, seen = [], set()
for l in open(folder + '/maps'):
    p = l.split()
    start, end = (int(x, 16) for x in p[0].split('-'))
    regions.append((start, end, p[-1].split('/')[-1]))
    if len(p) < 6 or p[5] in seen or not re.search(r'\.so|/app$|/mono', p[5]) or not os.path.exists(p[5]): continue
    seen.add(p[5])
    base = 0 if open(p[5], 'rb').read(18)[16:18] == b'\x02\0' else start - int(p[2], 16)
    for flag in ('-S', '-DS'):
        for q in subprocess.run(['nm', flag, p[5]], stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, universal_newlines=True).stdout.split('\n'):
            q = q.split(' ', 3)
            if len(q) == 4 and q[0] and q[2] in 'tTwWiu': symbols.append((base + int(q[0], 16), int(q[1], 16), short(q[3])))
symbols.sort()
starts = [s[0] for s in symbols]

def name(address):
    i = bisect.bisect_right(starts, address) - 1
    if i >= 0 and address < starts[i] + symbols[i][1]: return symbols[i][2]
    return next(('in ' + r[2] for r in regions if r[0] <= address < r[1]), '?')

trace = array.array('Q')
trace.frombytes(open(folder + '/' + number, 'rb').read())
names = {a: name(a) for a in set(trace[::2])}
own, total, stack, path = collections.Counter(), collections.Counter(), [], ()
for address, sp in zip(trace[::2], trace[1::2]):
    f = names[address]
    if not path or path[-1] != f:
        # A call starts below its caller; after a return the stack pointer is above the start of the function that ended.
        while stack and stack[-1][1] < sp: stack.pop()
        if not stack or stack[-1][0] != f: stack.append((f, sp))
        path = tuple(x[0] for x in stack)
    own[path] += 1
for path, k in own.items():
    for i in range(1, len(path) + 1): total[path[:i]] += k
print('%s: %.0f instructions' % (case, len(trace) / 2 / n))

def show(path):
    for p, k in sorted(((p, k) for p, k in total.items() if len(p) == len(path) + 1 and p[:-1] == path), key=lambda x: -x[1]):
        if k / n >= least:
            print('%7.0f %6.0f %s%s' % (k / n, own[p] / n, '  ' * len(path), p[-1][:110]))
            show(p)

show(())
