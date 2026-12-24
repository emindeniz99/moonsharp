# compare.py <base> <other>...: the first lines in which a result file differs from the base, and how many. Lines with
# "!" are forms of a snippet that gave something else than its first form; every one of the base file is printed.
import re, sys
# Messages that depend on earlier calls: the first failing call of an overloaded method says less than later ones, and an extension
# method is a member only after its first use.
LOOSE = re.compile(r"^E:(function call doesn't match any overload|cannot convert a \w+ to a clr type [^|]*?|cannot access field \S+ of [^|]*?|userdata member \S+ cannot be assigned to\.|attempt to access instance member \S+ from a static userdata)(?= \|)")
def load(f): return dict(l.rstrip('\n').split(' ', 1) for l in open(f, encoding='utf-8', errors='replace'))
def norm(v, loose):
    v = re.sub(r', [\w.]+, Version=[^\]]*?PublicKeyToken=\w+', '', v)
    # Each runtime words its own exceptions.
    return LOOSE.sub('E:mismatch', re.sub(r'(X:\w+):[^|]*\|', r'\1 |', v)) if loose else v
def show(k, a, b):
    # From a little before the first difference; the script of calls.txt and shapes.lua is at the end.
    code = a.rpartition('   <- ')[2] if '   <- ' in a else ''
    i = next((i for i, (x, y) in enumerate(zip(a, b)) if x != y), min(len(a), len(b)))
    i = 0 if i < 200 else i - 100
    print('   ', k, a[i:i + 330], '\n       ', b[i:i + 330], '\n       <- ' + code[:600] if code else '')
base = load(sys.argv[1])
bad = 0
for f in sys.argv[2:]:
    other = load(f)
    loose = '.shuffle' in f or '.threads' in f or f.split('/')[-1].split('.')[0] != sys.argv[1].split('/')[-1].split('.')[0]
    d = [k for k in base if '!' not in k and norm(base[k], loose) != norm(other.get(k, 'MISSING'), loose)]
    d += [k for k in other if '!' in k and k not in base]
    print('## %s: %d of %d' % (f, len(d), len(base)))
    bad += len(d)
    # A wrong value stays in the state that later lines print: one line per snippet is enough.
    first = {}
    for k in d: first.setdefault(k.split('.')[0], k)
    for k in list(first.values())[:8]: show(k, base.get(k, base[k.split('!')[0]]), other.get(k, 'MISSING'))
forms = [k for k in base if '!' in k]
print('## forms that differ in %s: %d' % (sys.argv[1], len(forms)))
for k in forms[:10]: show(k, base[k.split('!')[0]], base[k])
sys.exit(1 if bad or forms else 0)
