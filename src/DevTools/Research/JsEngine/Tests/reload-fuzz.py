"""reload-fuzz.py COUNT SEED: pairs of texts of a module, the second one changed as somebody would who writes a game; what makes objects; what is asked of them. For the host: reload FILE."""
import random, re, sys
R = random.Random(int(sys.argv[2])); P = R.choice; N = [0]
def fresh(p): N[0] += 1; return p + str(N[0])
def num(): return str(R.randrange(1, 30))
class Ctx:
    def __init__(s, names, this=(), priv=(), methods=()): s.names, s.this, s.priv, s.methods = list(names), list(this), list(priv), list(methods)
def expr(c, d=0):
    k = R.random()
    if d > 2 or k < .16: return num()
    if k < .45 and c.names: return P(c.names)
    if k < .55 and c.this: return 'this.' + P(c.this)
    if k < .62 and c.priv: return 'this.' + P(c.priv)
    if k < .66 and c.methods: return 'this.%s(1)' % P(c.methods) if d == 0 and R.random() < .0 else num()
    if k < .78: return '(%s %s %s)' % (expr(c, d + 1), P(['+', '-', '*', '===', '<']), expr(c, d + 1))
    if k < .86: v = fresh('x'); return '[1, 2].map(%s => %s).join("%s")' % (v, expr(Ctx(c.names + [v], c.this, c.priv), d + 1), P(['-', '  ', ' ']))
    if k < .9: return '/%s/.test(%s)' % (P(['a b', 'a  b', '[/*]a', '[//]', "'"]), P(['"a  b"', '"a b"', '"/a"']))
    if k < .95: return '`%s${%s}%s`' % (P(['', 'a ', '  b']), expr(c, d + 1), P(['', '//x', '/* */']))
    return '(() => { const q = %s; return q; })()' % expr(c, d + 1)
# a module: list of items; each knows how to print itself and how to change
class Func:
    def __init__(s, names): s.name = fresh('f'); s.names = names; s.new()
    def new(s): s.body = expr(Ctx(s.names + ['a'])); s.kind = P(['decl', 'decl', 'arrow'])
    def change(s): s.body = expr(Ctx(s.names + ['a']))
    def text(s): return 'export function %s(a) { return %s; }' % (s.name, s.body) if s.kind == 'decl' else 'export const %s = a => %s;' % (s.name, s.body)
    def make(s): return ['h.%s = m.%s; h.b%s = m.%s.bind(null, 3);' % (s.name, s.name, s.name, s.name)]
    def ask(s): return ['h.%s(2)' % s.name, 'h.b%s()' % s.name, 'm.%s(4)' % s.name]
class Const:
    def __init__(s, names): s.name = fresh('C'); s.names = [n for n in names if n[0] == 'C']; s.change()
    def change(s):
        k = R.random()
        s.value = num() if k < .5 or not s.names else P(s.names) + ' * ' + num() if k < .75 else '[1, %s].map(x => x + %s).join()' % (P(s.names), num())
        if R.random() < .15: s.value = '`v  ${%s}`' % num()
    def text(s): return 'export const %s = %s;' % (s.name, s.value)
    def make(s): return []
    def ask(s): return ['m.' + s.name]
class Maker:
    def __init__(s, names): s.name = fresh('mk'); s.names = names; s.state = 'const s1 = p + %s, s2 = [p];' % num(); s.fs = [fresh('g') for _ in range(R.randrange(1, 4))]; s.bodies = {f: expr(Ctx(names + ['a', 'p', 's1'])) for f in s.fs}; s.kl = R.random() < .3; s.kb = expr(Ctx(names + ['p']))
    def change(s):
        k = R.random(); c = Ctx(s.names + ['a', 'p', 's1'])
        if k < .5: s.bodies[P(s.fs)] = expr(c)
        elif k < .6 and len(s.fs) > 1: R.shuffle(s.fs)
        elif k < .75: f = fresh('g'); s.fs.insert(R.randrange(len(s.fs) + 1), f); s.bodies[f] = expr(c)
        elif k < .85 and len(s.fs) > 1: s.fs.remove(P(s.fs))
        else: s.kb = expr(Ctx(s.names + ['p']))
    def text(s): return 'export function %s(p) { %s return { %s%s }; }' % (s.name, s.state, ', '.join('%s: a => %s' % (f, s.bodies[f]) if len(f) % 2 else '%s(a) { return %s; }' % (f, s.bodies[f]) for f in s.fs), ', K: class { v() { return %s; } }' % s.kb if s.kl else '')
    def make(s): return ['h.%s = m.%s(5);' % (s.name, s.name)] + (['h.k%s = new h.%s.K();' % (s.name, s.name)] if s.kl else [])
    def ask(s): return ['h.%s.%s(2)' % (s.name, f) for f in s.fs] + (['h.k%s.v()' % s.name] if s.kl else [])
class Klass:
    def __init__(s, names, parents):
        s.name = fresh('A'); s.names = names; s.parent = P(parents) if parents and R.random() < .5 else None; s.fields = {fresh('u'): num() for _ in range(R.randrange(3))}; s.priv = {fresh('#p'): num() for _ in range(R.randrange(2))}
        s.methods = {}; s.expression = R.random() < .3; s.statics = {fresh('S'): num() for _ in range(R.randrange(2))}; s.arrow = fresh('w') if R.random() < .3 else None; s.arrowbody = None
        for _ in range(R.randrange(1, 4)): s.add()
        if s.arrow: s.arrowbody = expr(s.ctx())
    def ctx(s): return Ctx(s.names + ['a'], list(s.fields) , [p for p in s.priv])
    def add(s): s.methods[fresh(P(['v', 'v', 'g', '#q', 's']))] = expr(s.ctx() if True else None)
    def change(s):
        k = R.random()
        if k < .45: n = P(list(s.methods)); s.methods[n] = expr(Ctx(s.names + ['a']) if n[0] == 's' else s.ctx())
        elif k < .6: s.add()
        elif k < .7 and len(s.methods) > 1: del s.methods[P(list(s.methods))]
        elif k < .78: i = list(s.methods.items()); R.shuffle(i); s.methods = dict(i)
        elif k < .84 and s.fields: s.fields[P(list(s.fields))] = num()
        elif k < .9: s.statics[fresh('S')] = num()
        elif s.arrow: s.arrowbody = expr(s.ctx())
    def text(s):
        out = []
        for f, v in s.fields.items(): out.append('%s = %s;' % (f, v))
        for f, v in s.priv.items(): out.append('%s = %s;' % (f, v))
        for f, v in s.statics.items(): out.append('static %s = %s;' % (f, v))
        if s.arrow: out.append('%s = a => %s;' % (s.arrow, s.arrowbody))
        for n, b in s.methods.items():
            if n[0] == 's': b = re.sub(r'this\.#?\w+', '7', b)
            out.append(('get %s() { const a = 1; return %s; }' if n[0] == 'g' else 'static %s(a) { return %s; }' if n[0] == 's' else '%s(a) { return %s; }') % (n, b))
            if n[0] == '#': out.append('via%s(a) { return this.%s(a); }' % (n[1:], n))
            if n[0] == 'v' and s.parent and len(n) % 2: out.append('sup%s(a) { return typeof super.%s; }' % (n, n))
        body = 'class %s%s { %s }' % ('' if s.expression else s.name, ' extends ' + s.parent if s.parent else '', ' '.join(out))
        return 'export const %s = %s;' % (s.name, body) if s.expression else 'export ' + body
    def make(s): return ['h.%s = new m.%s(); h.c%s = m.%s;' % (s.name, s.name, s.name, s.name)] + (['h.w%s = h.%s.%s;' % (s.name, s.name, s.arrow)] if s.arrow else [])
    def ask(s):
        out = ['h.%s instanceof m.%s' % (s.name, s.name), 'Object.getOwnPropertyNames(m.%s.prototype).sort().join()' % s.name, 'Object.keys(h.%s).join()' % s.name]
        for n in s.methods: out.append('h.%s.%s' % (s.name, n) if n[0] == 'g' else 'h.c%s.%s(2)' % (s.name, n) if n[0] == 's' else 'h.%s.via%s(2)' % (s.name, n[1:]) if n[0] == '#' else 'h.%s.%s(2)' % (s.name, n))
        return out + ['m.%s.%s' % (s.name, f) for f in s.statics] + (['h.w%s(2)' % s.name] if s.arrow else [])
class Table:
    def __init__(s, names): s.name = fresh('T'); s.names = names; s.fs = {fresh('t'): expr(Ctx(names + ['a'])) for _ in range(R.randrange(1, 4))}
    def change(s):
        k = R.random()
        if k < .6: s.fs[P(list(s.fs))] = expr(Ctx(s.names + ['a']))
        elif k < .8: s.fs[fresh('t')] = expr(Ctx(s.names + ['a']))
        elif len(s.fs) > 1: del s.fs[P(list(s.fs))]
    def text(s): return 'export const %s = { %s };' % (s.name, ', '.join('%s: a => %s' % i if len(i[0]) % 2 else '%s(a) { return %s; }' % i for i in s.fs.items()))
    def make(s): return ['h.%s = m.%s.%s;' % (s.name, s.name, list(s.fs)[0])] if R.random() < .4 else []
    def ask(s): return ['m.%s.%s(2)' % (s.name, f) for f in s.fs]
class Say:
    def __init__(s, names): s.names = names; s.body = expr(Ctx(names + ['a']))
    def change(s): s.body = expr(Ctx(s.names + ['a']))
    def text(s): return P(['reg', 'reg']) + '(a => %s);' % s.body
    def make(s): return []
    def ask(s): return ['m.all(3)']
def names(items): return [i.name for i in items if isinstance(i, (Const,))]
for _ in range(int(sys.argv[1])):
    items = []
    for _ in range(R.randrange(3, 9)):
        t = P([Func, Func, Const, Const, Maker, Klass, Klass, Table, Say]); items.append(t(names(items), [i.name for i in items if isinstance(i, Klass)]) if t is Klass else t(names(items)))
    head = 'const l = []; const reg = f => { l.push(f); }; export const all = a => l.map(f => f(a)).join();\n'
    show = lambda its, sep: head + sep.join(i.text() for i in its) + '\n'
    v1 = show(items, '\n'); make = [x for i in items for x in i.make()]; kept = list(items)
    for _ in range(R.randrange(1, 4)):
        k = R.random()
        if k < .85: P(items).change()
        elif k < .93: items.insert(R.randrange(len(items) + 1), Func([])) if R.random() < .5 else items.append(Const(names(items)))
        elif k < .97: R.shuffle(items) if all(not isinstance(i, (Const, Klass)) for i in items) else None
    v2 = show(items, P(['\n', '\n\n// more\n', '\n/* it\'s */ ']))
    ask = [x for i in items for x in i.ask()]
    # An object that a function made with {} does not get a function that is new in it: README of the Unity package.
    ask = [x for x in ask if not x.startswith('h.mk') or re.split(r'[.(]', x)[2] in v1]
    print('\n//--- part\n'.join([v1, v2, '\n'.join(make) or '0', '\n'.join(ask) or '0']) + '\n//--- next')
