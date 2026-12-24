# Writes Gen.cs (random C# types) and snippets.txt (random Lua that uses them, each snippet in several forms).
# usage: gen.py <seed> <types> <snippets> [plain]. "plain" leaves out what Hardwire is known not to do: change a struct
# in place, events and nothing else.
import random, sys
seed, NC, NS = (int(x) for x in sys.argv[1:4])
PLAIN = len(sys.argv) > 4
R = random.Random(seed)

# CLR type -> [(Lua, C#)]
V = {
 'bool': [('true', 'true'), ('false', 'false')], 'sbyte': [('-5', '(sbyte)-5')], 'byte': [('200', '(byte)200')], 'short': [('-300', '(short)-300')],
 'ushort': [('65535', '(ushort)65535')], 'int': [('7', '7'), ('-2147483648', 'int.MinValue'), ('0', '0')], 'uint': [('4294967295', 'uint.MaxValue')],
 'long': [('9007199254740992', '9007199254740992L'), ('-3', '-3L'), ("int64('9223372036854775807')", 'long.MaxValue')],
 'ulong': [('12', '12UL'), ("uint64('18446744073709551615')", 'ulong.MaxValue')], 'float': [('1.5', '1.5f'), ('-2', '-2f')],
 'double': [('2.25', '2.25'), ('1e300', '1e300'), ('4', '4.0')], 'decimal': [('3.5', '3.5m')], 'char': [("'x'", "'x'")],
 'string': [("'str'", '"str"'), ("''", '""')], 'EI': [('EI.B', 'EI.B'), ('5', 'EI.C')], 'EB': [('EB.Y', 'EB.Y'), ('1', 'EB.Y')],
 'EF': [('EF.P', 'EF.P'), ('EF.__flagsOr(EF.P, EF.Big)', 'EF.P|EF.Big')], 'SV': [('SV.__new(4)', 'new SV(4)'), ('sv', 'new SV(1)')],
 'SP': [('SP.__new(4)', 'new SP(4)'), ('sp', 'new SP(1)')], 'KA': [('ka', 'new KA()'), ('kb', 'new KB()')], 'KB': [('kb', 'new KB()')], 'IK': [('kb', 'new KB()')],
 'CMP': [('cm', 'new CMP(2)')], 'object': [('5', '5.0'), ("'s'", '"s"'), ('ka', 'new KA()'), ('true', 'true'), ('sp', 'new SP(1)'), ('EI.B', 'EI.B')],
 'StringBuilder': [("'sb'", 'new StringBuilder("sb")')], 'int[]': [('{1,2,3}', 'new[]{1,2,3}'), ('{}', 'new int[0]')],
 'string[]': [("{'a','b'}", 'new[]{"a","b"}')], 'object[]': [("{1,'b',ka}", 'new object[]{1,"b",null}')], 'SV[]': [('{sv}', 'new[]{new SV(1)}')],
 'EI[]': [('{0,EI.C}', 'new[]{EI.A,EI.C}')], 'DynValue[]': [('{1,"a"}', 'new[]{DynValue.True}')], 'KA[]': [('{ka,kb}', 'new KA[]{new KB(),null}')], 'double?[]': [('{1.5}', 'new double?[]{1.5,null}')],
 'List<int>': [('{4,5}', 'new List<int>{4,5}')], 'List<string>': [("{'q'}", 'new List<string>{"q","r"}')], 'IList<EI>': [('{1}', 'new List<EI>{EI.B}')],
 'IEnumerable<int>': [('{9}', 'new List<int>{9}')], 'List<SV>': [('{sv}', 'new List<SV>{new SV(1),new SV(2)}')],
 'Dictionary<string,int>': [('{a=1}', 'new Dictionary<string,int>{{"a",1}}')], 'Dictionary<EB,string>': [("{[1]='z'}", 'new Dictionary<EB,string>{{EB.Y,"z"}}')],
}
for t in 'bool int byte long double float char EI EB SV SP decimal ulong'.split(): V[t + '?'] = V[t] + [('nil', '(%s?)null' % t)]
REF = ['string', 'object', 'KA', 'KB', 'IK', 'int[]', 'List<int>', 'StringBuilder', 'CMP']
for t in REF: V[t] = V[t] + [('nil', '(%s)null' % t)]
FN = {'Func<int,int>': ['fn', 'function(x) return x and x + 0.5 end', 'function() return "9" end', 'function() end'], 'Action<string>': ['fn', 'function(...) log(...) end', 'function() error("acterr") end'],
      'Func<string>': ['function() return "r" end', 'function() return 5 end', 'function() error({}) end'], 'Func<double,SPair,string>': ['function(a, b) return a end'],
      'Closure': ['fn', 'function(...) return select("#", ...), ... end'], 'DynValue': ['3', "'d'", 'nil', '{}', 'fn', 'sp', 'true'], 'Table': ['{1}', '{a={b=2}}', 'nil']}
ODD = ['nil', 'true', '3', '1.5', '2.5', '-2.5', '-1', '300', '1e300', '-1e300', '0/0', '1/0', '-0.5', '2^53', '2^53+2', '2^63', '-2^63', '2^64', '2^31', '2^31-0.5', '-2^31-0.5', '255.5', '1e-320',
       "'x'", "'12'", "'long'", "''", '{}', '{1,2}', "{1,'a'}", 'ka', 'kb', 'sv', 'sp', 'cm', 'EI.B', 'EB.Y', 'EF.Q', 'fn', 'KA', 'print', '{x="a"}', '{sv,ka}', "int64('-1')", "uint64('300')", "int64('9007199254740993')",
       "other('KC')", "other('KI')", 'coroutine.create(fn)', 'SP', 'TM']
VT = 'bool sbyte byte short ushort int uint long ulong float double decimal char EI EB EF'.split()
CONST = {t: V[t][0][1] for t in VT}
CONST['string'] = '"def"'
ALL = list(V) + list(FN)
NAMES = ['Alpha', 'Beta', 'Gamma', 'delta', 'Eps_x', 'count', 'Zeta', 'Who', 'Num', 'Bump', 'N']

def pick(): return R.choice(ALL if R.random() < .6 else VT + ['string', 'object', 'SP', 'SV', 'KA', 'int?', 'EI?', 'DynValue'])
def lua(t):
    if R.random() < .12: return R.choice(ODD)
    return R.choice(V[t])[0] if t in V else R.choice(FN[t])
def cs(t): return R.choice(V[t])[1] if t in V else 'null'

class P: pass
def params(n=None):
    ps = []; opt = False
    n = R.choice([0, 1, 1, 1, 2, 2, 3, 4]) if n is None else n
    for i in range(n):
        p = P(); p.t = pick(); p.mod = ''; p.d = None
        r = R.random()
        if not opt and r < .07: p.mod = 'ref '
        elif not opt and r < .14: p.mod = 'out '
        elif opt or r < .35:
            opt = True; b = p.t.rstrip('?')
            p.d = CONST[b] if b in CONST and R.random() < .8 else 'default(%s)' % p.t
        if i == n - 1 and not opt and R.random() < .25:
            p.mod = 'params '; p.d = None; p.t = R.choice(['int[]', 'string[]', 'object[]', 'SV[]', 'EI[]', 'DynValue[]', 'KA[]', 'double?[]'])
        ps.append(p)
    return ps
def sig(ps): return ', '.join('%s%s a%d%s' % (p.mod, p.t, i, ' = ' + p.d if p.d else '') for i, p in enumerate(ps))
def key(ps): return tuple(p.t + ('&' if p.mod in ('ref ', 'out ') else '') for p in ps)

def body(tag, ps, ret, static):
    s = ''.join('a%d = %s; ' % (i, cs(p.t)) for i, p in enumerate(ps) if p.mod == 'out ')
    s += 'G.Log("%s"%s); ' % (tag, ''.join(', (object)a%d' % i for i in range(len(ps))))
    if not static:
        s += 'calls++; '
        for i, p in enumerate(ps):
            if p.t in ('object', 'DynValue', 'object[]', 'SP', 'Table') and R.random() < .3: s += 'kept = a%d; ' % i
    if R.random() < .04: s += 'if (G.Trace.Length %% 2 == 0) throw new %s; ' % R.choice(['InvalidOperationException("thrown")', 'ScriptRuntimeException("lua thrown")', 'ArgumentException("arg")', 'InvalidCastException("cast")'])
    for i, p in enumerate(ps):
        if p.t == 'Closure' and R.random() < .8: s += 'if (a%d != null) G.Log("cb", a%d.Call(1, "z")); ' % (i, i)
        if p.t == 'DynValue' and p.mod == '' and R.random() < .3: s += 'if (a%d != null && a%d.Type == DataType.Function) G.Log("cbd", a%d.Function.Call(calls)); '.replace('calls', '2' if static else 'calls') % (i, i, i)
        if p.t == 'Func<int,int>': s += 'if (a%d != null) G.Log("f", a%d(3)); ' % (i, i)
        if p.t == 'Action<string>': s += 'if (a%d != null) a%d("s"); ' % (i, i)
        if p.t == 'Func<string>': s += 'if (a%d != null) G.Log("fs", a%d()); ' % (i, i)
        if p.t == 'Func<double,SPair,string>': s += 'if (a%d != null) G.Log("fp", a%d(1.5, new SPair())); ' % (i, i)
        if p.mod == 'ref ': s += 'a%d = %s; ' % (i, cs(p.t))
    if ret != 'void':
        same = [i for i, p in enumerate(ps) if p.t == ret]
        if same and R.random() < .7: s += 'return a%d;' % same[0]
        elif ret in ('KA', 'IK', 'object') and R.random() < .5: s += 'return new %s;' % R.choice(['KC { K = 4 }', 'KB { K = 5 }'] + (['KI()'] if ret != 'KA' else []))
        elif ret == 'object' and not static and R.random() < .5: s += 'return %s;' % R.choice(['this', 'kept'])
        else: s += 'return %s;' % cs(ret)
    return s

out = []; classes = []
def make(ci):
    c = P(); c.n = 'C%d' % ci; c.struct = R.random() < .25 and not PLAIN; c.partial = R.random() < .5; c.base = None
    c.m = []            # (kind, name, static, detail)
    c.static = False
    if not c.struct and R.random() < .35:
        cand = [b for b in classes if not b.struct and not b.iface]
        if cand: c.base = R.choice(cand)
    L = []; own = {}; sigs = set()
    chain = []; b = c.base
    while b: chain.append(b); b = b.base
    hide = 'new ' if chain else ''
    if not chain: L.append('public int calls; public object kept;')
    inherited = {m[1] for b in chain for m in b.m if m[0] == 'm'}
    for b in chain:
        for m in b.m:
            if m[0] == 'm' and m[3][2] == 'virtual ' and R.random() < .4 and (m[1], key(m[3][0])) not in sigs and own.get(m[1], 'm') == 'm':
                sigs.add((m[1], key(m[3][0]))); own[m[1]] = 'm'
                if any(m[1] == x[1] and x[0] != 'm' for y in chain for x in y.m): continue
                if any(m[1] == x[1] and x[0] == 'm' and x[3][2] != 'virtual ' and key(x[3][0]) == key(m[3][0]) for y in chain for x in y.m if x[0] == 'm'): continue
                L.append('public override %s %s(%s) { %s }' % (m[3][1], m[1], sig(m[3][0]), body(c.n + '.ov.' + m[1], m[3][0], m[3][1], False)))
                c.m.append(('m', m[1], False, (m[3][0], m[3][1], 'override ')))
    names = R.sample(NAMES, 7)
    for i in range(R.randint(6, 14)):
        nm = R.choice(names); k = own.get(nm); r = R.random()
        if k == 'm' or k is None and r < .55:
            ps = params()
            if (nm, key(ps)) in sigs or any(a == nm and tuple(x.rstrip('&') for x in q) == tuple(x.rstrip('&') for x in key(ps)) for a, q in sigs): continue
            own[nm] = 'm'; sigs.add((nm, key(ps)))
            ret = R.choice(['void', 'string', 'int', 'object'] + [pick() for _ in range(5)])
            mod = R.choice(['', '', '', '', 'static '] + ([] if c.struct else ['virtual ']))
            L.append('public %s%s%s %s(%s) { %s }' % (hide, mod, ret, nm, sig(ps), body(c.n + '.' + nm + '#%d' % i, ps, ret, mod == 'static ')))
            c.m.append(('m', nm, mod == 'static ', (ps, ret, mod)))
        elif k is None and r < .8:
            t = pick(); own[nm] = 'p'; s = R.random() < .15
            c.static |= s
            form = R.choice(['{ get; set; }'] * 5 + ['{ get { return %s; } }' % cs(t), '{ set { G.Log("%s.%s", value); } }' % (c.n, nm)])
            L.append('%spublic %s%s%s %s %s' % ('[field: ThreadStatic] ' if s and form == '{ get; set; }' else '', hide, 'static ' if s else '', t, nm, form)); c.m.append(('p', nm, s, t))
        elif k is None:
            t = pick(); own[nm] = 'f'; s = R.random() < .15
            c.static |= s
            mod = R.choice(['static ', 'static readonly ']) if s else R.choice(['', '', '', 'readonly '])
            L.append('%spublic %s%s%s %s%s;' % ('[ThreadStatic] ' if mod == 'static ' else '', hide, mod, t, nm, '' if c.struct and not s else ' = ' + cs(t))); c.m.append(('p', nm, s, t))
    c.iface = False; c.ix = []; c.iter = False; c.ev = False; c.ops = []
    if R.random() < .5:
        for ks in sorted({tuple(R.choice(['int', 'string', 'EI', 'double', 'KA', 'object', 'long']) for _ in range(R.choice([1, 1, 2]))) for _ in range(R.choice([1, 2]))}):
            t = R.choice(['int', 'string', 'SP', 'object', 'double?'])
            L.append('public %s%s this[%s] { get { G.Log("%s.get", %s); return %s; } set { G.Log("%s.set", %s, value); } }' % (hide, t, ', '.join('%s k%d' % (k, j) for j, k in enumerate(ks)), c.n, ', '.join('k%d' % j for j in range(len(ks))), cs(t), c.n, ', '.join('k%d' % j for j in range(len(ks)))))
            c.ix.append((ks, t))
    if not c.struct and R.random() < .3 and not PLAIN:
        c.ev = True
        L.append('public %sevent Action<string, KA> Ev; public %svoid Raise(string s) { calls++; if (Ev != null) Ev(s, new KA()); calls++; }' % (hide, hide))
    if not chain and R.random() < .3:
        c.iter = True
        L.append('public IEnumerator GetEnumerator() { %s }' % ' '.join(R.sample(['yield return 1;', 'yield return null;', 'yield return "s";', 'yield return new SP(2);', 'yield return new KC();', 'yield return false;', 'yield return EI.B;', 'yield return long.MaxValue;'], R.randint(1, 5))))
    if not chain and R.random() < .3:
        L.append('public int CompareTo(object o) { if (!(o is %s)) throw new ArgumentException("no"); return calls.CompareTo(((%s)o).calls); }' % (c.n, c.n))
        c.cmp = True
    else: c.cmp = False
    for op in R.sample('+-*/%', R.choice([0, 0, 1, 2])):
        for o in R.sample([c.n, 'int', 'string', 'double', 'EI', 'SV', 'object'], R.choice([1, 2])):
            left = R.random() < .6 or o == c.n
            ps = (c.n, o) if left else (o, c.n)
            rt = R.choice(['string', c.n, 'int'])
            L.append('public static %s operator %s(%s a, %s b) { G.Log("%s.op", a, b); return %s; }' % (rt, op, ps[0], ps[1], c.n, {'string': '"%s%s"' % (op, o), 'int': '5'}.get(rt, 'a' if left else 'b')))
            c.ops.append(op)
    if R.random() < .3: L.append('public %sT Id<T>(T x) { return x; } public %sint Id(int x) { return x + 1; }' % (hide, hide)); c.m.append(('m', 'Id', False, ([pn('int')], 'int', '')))
    if R.random() < .25: L.append('public %sDynValue Raw(ScriptExecutionContext c, CallbackArguments a) { kept = a; return DynValue.NewTuple(DynValue.NewNumber(a.Count), a.RawGet(0, true) ?? DynValue.Nil, a.RawGet(1, true) ?? DynValue.Nil); }' % hide); c.m.append(('m', 'Raw', False, ([pn('object'), pn('object')], 'DynValue', '')))
    if R.random() < .25: L.append('public %sobject Hold(params object[] a) { object r = kept; kept = a; return r; }' % hide); c.m.append(('m', 'Hold', False, ([pn('object'), pn('object')], 'object', '')))
    if R.random() < .25: L.append('public %sFunc<int, int> Fun(int k) { return x => x * k; } ' % hide); c.m.append(('fun', 'Fun', False, None))
    if R.random() < .2: L.append('public override bool Equals(object o) { return o is %s && ((%s)o).calls == calls; } public override int GetHashCode() { return 1; }' % (c.n, c.n))
    if R.random() < .2: L.append('public %sint Length { get { return 5; } }' % hide)
    if R.random() < .2: L.append('[MoonSharpUserDataMetamethod("__call")] public %sstring DoCall(int a, string b = "z") { return "call" + a + b; }' % hide)
    if R.random() < .1: L.append('[MoonSharpUserDataMetamethod("__concat")] public static %sstring DoCat(object a, object b) { return "cat"; }' % hide)
    c.ctors = []
    if not c.struct: L.append('public %s() { }' % c.n)
    seen = {()}
    for i in range(R.choice([0, 0, 1, 2])):
        ps = params()
        # Mono's reflection does not give back the value of a nullable ref or out parameter of a constructor.
        for p in ps: p.t = p.t.rstrip('?') if p.mod in ('ref ', 'out ') else p.t
        q = tuple(x.rstrip('&') for x in key(ps))
        if q in seen or c.struct and not ps: continue
        seen.add(q); c.ctors.append(ps)
        L.append('public %s(%s) : this() { %s }' % (c.n, sig(ps), body(c.n + '.ctor%d' % i, ps, 'void', False)))
    bases = [c.base.n] if c.base else []
    if c.iter: bases.append('IEnumerable')
    if c.cmp: bases.append('IComparable')
    out.append('\t[MoonSharpUserData] public %s%s %s%s\n\t{\n%s\t}\n' % ('partial ' if c.partial else '', 'struct' if c.struct else 'class', c.n, ' : ' + ', '.join(bases) if bases else '', ''.join('\t\t%s\n' % l for l in L)))
    c.all = {}
    for b in [c] + chain:
        for m in b.m: c.all.setdefault(m[1], m) if m[0] != 'm' else c.all.setdefault(m[1], m)
        c.static |= b.static; c.ix += b.ix if b is not c else []; c.iter |= b.iter; c.ev |= b.ev; c.ops += b.ops if b is not c else []
    classes.append(c)
def pn(t): p = P(); p.t = t; p.mod = ''; p.d = None; return p
for i in range(NC): make(i)

# ---- snippets. An operation is a function of the form it is written in: it returns the Lua text of a function body.
FORMS = ['up', 'index', 'local', 'field', 'table', 'pcall', 'pcallf', 'coro', 'site', 'noise', 'gsub', 'args', 'meta', 'loop']
CALLFORMS = FORMS + ['dot', 'vararg']
fixed = {'SP': [('m', 'Bump', ['int']), ('m', 'With', ['int']), ('m', 'Two', ['int']), ('p', 'N', 'int'), ('p', 'In', 'SV'), ('p', 'D', 'double'), ('m', 'XSp', ['SP']), ('m', 'XSp', ['string'])],
         'SV': [('m', 'Bump', ['int']), ('p', 'N', 'int'), ('p', 'Twice', 'int'), ('m', 'XSv', ['int', 'int'])],
         'KB': [('m', 'Who', []), ('m', 'Who', ['string']), ('m', 'XWho', ['int']), ('m', 'XIk', []), ('p', 'Num', 'int'), ('p', 'K', 'int'), ('m', 'St', ['int']), ('m', 'Only', ['string']), ('m', 'Tell', ['KA']), ('m', 'Tell', ['SP']), ('m', 'Tell', ['SV'])],
         'CMP': [('p', 'V', 'int'), ('p', 'Length', 'int')]}
def member(cn):
    """(kind, name, types) of a random member of a type"""
    if cn in fixed: return R.choice(fixed[cn])
    c = byname[cn]; ms = list(c.all.values()) + [m for m in c.m if m[0] == 'm']
    if not ms or R.random() < .05: return R.choice([('m', 'XObj', ['object']), ('m', 'nosuch', []), ('p', 'nosuch', 'int')])
    m = R.choice(ms)
    if m[0] == 'fun': return ('m', 'Fun', ['int'])
    if m[0] == 'p': return ('p', m[1], m[3])
    ts = []
    for p in m[3][0]:
        if p.mod == 'out ': continue
        if p.mod == 'params ':
            e = p.t[:-2]
            if R.random() < .2 and p.t in V: ts.append(p.t)
            else: ts += [e if e in V or e in FN else 'object'] * R.choice([0, 1, 2, 3])
        else: ts.append(p.t)
    r = R.random()
    if r < .15 and ts: ts = ts[:-1]
    elif r < .22: ts = ts + ['object']
    return ('m', m[1], ts)
byname = {c.n: c for c in classes}
def cap(n):
    r = R.random()
    return n[0].lower() + n[1:] if r < .05 else n

def snippet(sid):
    kinds = [R.choice(classes).n for _ in range(2)] + [R.choice(['KB', 'CMP'] if PLAIN else ['SP', 'SV', 'KB', 'CMP'])]
    if R.random() < .3: kinds[1] = kinds[0]
    objs = ['o1', 'o2', 'o3']; typ = dict(zip(objs, kinds))
    ops = []; sites = {}
    def site(head, text):
        k = (head, text)
        if k not in sites: sites[k] = 's%d' % len(sites)
        return sites[k]
    for _ in range(R.randint(4, 9)):
        o = R.choice(objs); cn = typ[o]; r = R.random()
        if r < .55 or cn in fixed and r < .75:
            k, nm, ts = member(cn)
            if R.random() < .04: o = R.choice(['TM', 'TI', 'TX', "'str'", 'KB', cn])
            if k == 'm':
                a = [lua(t) for t in ts]
                if R.random() < .06 and a: a[-1] = R.choice(objs)
                if R.random() < .04: a.append('(function() return 1, "two", nil end)()')
                ps = ['a%d' % i for i in range(len(a))]
                ops.append(('call', o, cap(nm), a, site(', '.join(['o'] + ps), 'return o:%s(%s)' % (nm, ', '.join(ps)))))
            else:
                nm = cap(nm); v = lua(ts) if R.random() < .85 else R.choice(objs)
                q = R.random()
                if ts in ('SP', 'SV') and q < .5 and not PLAIN:
                    ops.append(('x', [o], R.choice(['@1.%s.N = 9; return @1.%s.N' % (nm, nm), 'return @1.%s:Bump(2), @1.%s.N' % (nm, nm), 'local s = @1.%s; s.N = 11; @1.%s = s; s.N = 12 return s.N, @1.%s.N' % (nm, nm, nm), 'local s = @1.%s; s:Bump(); @1.%s = s; s:Bump() return s, @1.%s' % (nm, nm, nm)])))
                elif q < .3: ops.append(('x', [o], 'return @1.%s' % nm))
                elif q < .35: ops.append(('x', [o, v], '@1.%s = @1.%s; @1.%s = @2 return @1.%s' % (nm, nm, nm, nm)))
                elif q < .4: ops.append(('x', [o, v], 'local a, b = @1.%s; @1.%s, b = @2, @1.%s return a, b, @1.%s' % (nm, nm, nm, nm)))
                elif q < .55 and ts in ('List<int>', 'List<string>', 'int[]', 'List<SV>', 'object', 'string[]'):
                    ops.append(('x', [o], 'local n = 0 for x in @1.%s do n = n + 1 log(x) if n > 9 then break end end return n, #@1.%s, @1.%s[1]' % (nm, nm, nm)))
                elif q < .5 or ts not in ('Func<int,int>', 'Action<string>', 'Func<string>'): ops.append(('x', [o, v], '@1.%s = @2 return @1.%s' % (nm, nm)))
                else: ops.append(('x', [o, v], '@1.%s = @2 local f = @1.%s return f, f and f(2)' % (nm, nm)))
        else:
            c = byname.get(cn); q = R.random(); o2 = R.choice(objs + [cn if cn in ('KB',) else o])
            if c and c.ix and q < .35:
                ks, t = R.choice(c.ix); k = [lua(x) for x in ks]
                refs = ', '.join('@%d' % (i + 2) for i in range(len(k)))
                if R.random() < .5: ops.append(('x', [o] + k, 'return @1[%s]' % refs))
                else: ops.append(('x', [o] + k + [lua(t)], '@1[%s] = @%d' % (refs, len(k) + 2)))
            elif c and c.ev and q < .6:
                h = R.choice(['h1', 'h2', 'h3', 'fn', 'print', 'nil'])
                ops.append(('x', [o, h], R.choice(['@1.Ev.add(@2) @1:Raise("r")', '@1.Ev.add(@2) @1.Ev.add(@2) @1:Raise("t") @1.Ev.remove(@2) @1:Raise("u")', '@1.Ev.remove(@2) @1:Raise("q")', '@1:Raise("v")', '@1.Ev:add(@2)', 'return @1.Ev.sub', 'local e = @1.Ev e.add(@2) e.remove(@2) @1:Raise("w")'])))
            elif c and c.ctors and q < .75:
                a = [lua(p.t) for p in R.choice(c.ctors) if p.mod != 'out ']
                ops.append(('x', [cn] + a, 'return @1.__new(%s)' % ', '.join('@%d' % (i + 2) for i in range(len(a)))))
            else:
                y = R.choice(objs + [o] + ['5', "'s'", 'nil', 'EI.B', 'sv', '2.5', 'TM'])
                op = R.choice((c.ops if c and c.ops else ['+', '*', '/', '-']) + ['==', '~=', '<', '<=', '>', '..'])
                e = R.choice(['return @1 %s @2' % op] * 4 + ['return @2 %s @1' % op] * 3 + ['return #@1', 'return -@1', 'return @1(@2)', 'return @1(4, "q")', 'return tostring(@1)', 'return @1 == @2, @1 ~= @2', 'local t = {} t[@1] = 1 return t[@1], t[@2]',
                     'local n = 0 for x in @1 do n = n + 1 log(x) if n > 9 then break end end return n', 'if @1 then return @1 and @2 end', 'return @1:ToString(), @1:GetHashCode() ~= nil', 'return @1:Equals(@2)', 'return tonumber(@1)', 'local l = {@1, @2, @1} table.sort(l) return l[1], l[3]', 'return string.format("%s|%s", @1, tostring(@2))', 'return table.concat({@1, @2})', 'return rawequal(@1, @1), type(@1), @1 == nil', 'return select(2, next({ [@1] = @2 }))', 'return @1 .. @2 .. "z"', 'local m = @1.ToString return m()', 'return @1.XObj == @1.XObj, @1:XObj(1)'])
                if e.endswith('@1.XObj == @1.XObj, @1:XObj(1)'): e = 'return @1:XObj(1)'
                ops.append(('x', [o, y], e))
    head = 'local o1, o2, o3 = %s\nlocal sv, sp, ka, kb, cm = SV.__new(1), SP.__new(1), KA.__new(), KB.__new(), CMP.__new(2)\nlocal T = { o1 = o1, o2 = o2, o3 = o3 }\n' % ', '.join("new('%s')" % k for k in kinds)
    head += 'local W = {} for k, v in pairs(T) do W[k] = setmetatable({}, { __index = v, __newindex = v }) end\n'
    head += 'local function fn(x) return x and x end\nlocal function h1(a, b) log(a, b.K) end\nlocal depth = 0\nlocal function h2(a) depth = depth + 1 if depth < 3 then pcall(function() o1:Raise(a .. "n") end) end depth = depth - 1 end\nlocal function h3() error("handler") end\n'
    noisy = [c.n for c in classes if not c.static] + ['KB', 'CMP'] + ([] if PLAIN else ['SP', 'SV'])
    head += "local NO = { %s, setmetatable({}, getmetatable(TX)), TN, setmetatable({}, { __index = TN }), 'str', 5, true }\n" % ', '.join("noise('%s')" % k for k in R.sample(noisy, min(3, len(noisy))))
    def subst(text, xs):
        for i, x in reversed(list(enumerate(xs))): text = text.replace('@%d' % (i + 1), x)
        return text
    for op in ops:
        if op[0] == 'x':
            ps = ['a%d' % (i + 1) for i in range(len(op[1]))]
            site(', '.join(ps), subst(op[2], ps))
    for (h, t), n in sites.items(): head += 'local function %s(%s) %s end\n' % (n, h, t)
    def render(op, f):
        """the statement that runs the operation, in form f, inside a function"""
        if op[0] == 'call':
            _, o, nm, a, st = op; A = ', '.join(a); ids = [x for x in ('o1', 'o2', 'o3') if x == o]
            d = 'return %s:%s(%s)' % ('(%s)' % o if o[0] == "'" else o, nm, A)
            if nm != nm.strip(): pass
            if f == 'local': return 'local o = %s return o:%s(%s)' % (o, nm, A)
            if f == 'field' and ids: return 'return T.%s:%s(%s)' % (o, nm, A)
            if f == 'table': return 'local t = { x = { y = %s } } return t.x.y:%s(%s)' % (o, nm, A)
            if f == 'args': return 'local o = %s %sreturn o:%s(%s)' % (o, 'local %s = %s ' % (', '.join('x%d' % i for i in range(len(a))), A) if a and not any('two' in x for x in a) else '', nm, ', '.join('x%d' % i for i in range(len(a))) if not any('two' in x for x in a) else A)
            if f == 'loop': return 'local r for i = 1, 1 do r = pack(%s) end return unpack(r, 1, r.n)' % d[7:]
            if f == 'dot' and ids: return 'local f = %s.%s return f(%s)' % (o, nm, A)
            if f == 'pcall' and ids: return 'return get(pcall(%s.%s%s))' % (o, nm, ', ' + A if a else '')
            if f == 'vararg': return 'return (function(o, ...) return o:%s(...) end)(%s)' % (nm, ', '.join([o] + a))
            if f in ('site', 'noise') and not any('two' in x for x in a) and ("%s(" % nm) in [t for (h, t), n in sites.items() if n == st][0]:
                c = 'return %s(%s)' % (st, ', '.join([o] + a))
                if f == 'noise': c = ''.join('mute(function() %s(%s) end) ' % (st, ', '.join([x] + a)) for x in noise_for()) + c
                return c
            body = d
        else:
            _, xs, t = op; body = subst(t, [x if not x[0].isdigit() and x[0] not in "'{-" else '(%s)' % x for x in xs]); ids = [xs[0]] if xs[0] in ('o1', 'o2', 'o3') else []
            fnlike = [x.startswith('function') or x == 'nil' for x in xs]
            body = subst(t, ['(%s)' % x if not x.isidentifier() else x for x in xs])
            st = sites[(', '.join('a%d' % (i + 1) for i in range(len(xs))), subst(t, ['a%d' % (i + 1) for i in range(len(xs))]))]
            if f in ('local', 'args', 'vararg'): return 'local %s = %s %s' % (', '.join('y%d' % i for i in range(len(xs))), ', '.join(xs), subst(t, ['y%d' % i for i in range(len(xs))]))
            if f == 'field' and ids: return subst(t, ['T.' + xs[0]] + ['(%s)' % x if not x.isidentifier() else x for x in xs[1:]])
            if f == 'table': return 'local tt = { %s } %s' % (', '.join('z%d = %s' % (i, x) for i, x in enumerate(xs)), subst(t, ['tt.z%d' % i for i in range(len(xs))]))
            if f == 'loop': return 'local r for i = 1, 1 do r = pack((function() %s end)()) end return unpack(r, 1, r.n)' % body
            if f == 'index' and ids and t.count('@1') == t.count('@1.') and 'Ev' not in t: return subst(t, ['W.' + xs[0]] + ['(%s)' % x if not x.isidentifier() else x for x in xs[1:]])
            if f in ('site', 'noise'):
                c = 'return %s(%s)' % (st, ', '.join(xs))
                if f == 'noise': c = ''.join('mute(function() %s(%s) end) ' % (st, ', '.join([x] + xs[1:])) for x in noise_for() if 'Ev' not in t) + c
                return c
        if f == 'pcallf': return 'return get(pcall(function() %s end))' % body
        if f == 'coro': return 'return get(coroutine.resume(coroutine.create(function() %s end)))' % body
        if f == 'gsub': return 'local r; ("x"):gsub("x", function() r = pack((function() %s end)()) end) return unpack(r, 1, r.n)' % body
        if f == 'meta': return 'local r = setmetatable({}, { __index = function() return pack((function() %s end)()) end }).x return unpack(r, 1, r.n)' % body
        return body
    def noise_for(): return ['NO[%d]' % i for i in R.sample(range(1, 10), 3)]
    fs = ['up'] + R.sample([f for f in CALLFORMS if f != 'up'], 5)
    for f in fs:
        txt.append('@@%s %s\n%s%s' % (sid, f, head, ''.join('rec(function() %s end)\n' % render(op, f) for op in ops)))

# ---- overloads whose choice C# and a script should agree on
OT = ['double', 'float', 'decimal', 'string', 'bool', 'KA', 'SV', 'EI']
for i in range(60):
    sigs = {tuple(R.choice(OT) for _ in range(R.choice([0, 1, 1, 2, 2]))) for _ in range(R.choice([2, 3, 4, 5]))}
    out.append('\t[MoonSharpUserData] public class Q%d\n\t{\n%s\t}\n' % (i, ''.join('\t\tpublic string F(%s) { return "F(%s)"; }\n' % (', '.join('%s a%d' % (t, j) for j, t in enumerate(s)), ', '.join(s)) for s in sorted(sigs))))
txt = []
for i in range(NS): snippet('n%d' % i)
open('snippets.txt', 'w').write('\n' + '\n'.join(txt) + '\n')
open('Gen.cs', 'w').write('''using System; using System.Collections; using System.Collections.Generic; using System.Text; using MoonSharp.Interpreter; using MoonSharp.Interpreter.Interop;
namespace Fz
{
%s
	public static class Gen { public static readonly Type[] Types = { %s }; public static readonly Type[] Overloads = { %s }; }
}
''' % ('\n'.join(out), ', '.join('typeof(%s)' % c.n for c in classes), ', '.join('typeof(Q%d)' % i for i in range(60))))
print('%d types, %d snippets, %d chunks' % (NC, NS, len(txt)))
