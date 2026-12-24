# Writes calls.txt: random lines of Lua that use the types of Calls.cs, one program each.
# usage: calls.py <seed> <lines> [plain]. "plain" leaves out changes of a struct and events, which Hardwire does not do.
import random, re, sys
seed, N = int(sys.argv[1]), int(sys.argv[2])
STRUCT = re.compile(r"\bis\b.*=|Host.Set\(is|Mut\.|\.Ev\.") if len(sys.argv) > 3 else None
R = random.Random(seed)
c = R.choice
ARRAYS = '''aint along aulong auint abyte asbyte ashort adouble afloat adecimal abool achar astring aei aeb anint anbool asv ansv aobject aobjstr aobjka akakb aka aik
adyn atable aclosure adel atype aint2 astring2 aint3 ajag aempty aenum acmp ashift ashift2 aint_as_uint'''.split()
NUMBERS = ['0', '1', '2', '3', '4', '-1', '0.5', '1.5', '2.5', '1.999', '-0.5', '-0.0', '0/0', '1/0', '-1/0', '2^31', '2^31-1', '-2^31', '2^31-0.5', '2^31-0.51', '-2^31-0.5', '-2^31-0.51', '2^32', '2^32+1', '2^53', '2^63', '-2^63',
           '2^64', '1e300', '-1e300', '2^-1000', '254', '255', '256', '257', '255.5', '127.5', '128', '-128.5', '-129', '65535.5', '32767.5', '3.4e38', '3.5e38', '7.9e28', '8e28', '0.1', '16777217', "int64('9223372036854775807')", 'int64(1)', "uint64('300')", 'uint64(2)']
OTHER = ['nil', 'true', 'false', "'x'", "'12'", "'1'", "''", "'long'", '{}', '{1,2}', "{'a'}", 'id', 'print', 'EI.B', 'EI.C', 'EB.Y', 'SV.__new(4)', 'KA.__new()', 'KB.__new()', 'KA', 'Str.__new(3)', 'a1', 'b1', 'c1', 's1', 'mt', 'co', 'ix', 'iy',
         'box', 'aint', 'astring', 'aobject', 'Mut.__new(2)', 'nothing()', 'two()', '(two())']
def num(): return c(NUMBERS) if R.random() < .6 else c(['0', '1', '2'])
def val(): return num() if R.random() < .5 else c(OTHER)
def dbl(d=0): return num() if d > 2 or R.random() < .6 else c(['ix', 'iy', 'iy.Next2']) .replace('.Next2', '') + '[' + dbl(d + 1) + ']'
def st(): return c(["'a'", "'b'", "'Name'", "'F'", '1', '2.5', 'Str.__new(%d)' % R.randint(0, 9), 'Str.__new(1)', 'ix', 'nil', 'true'])

def index(d=0):
    """An expression with an indexer; its hook may run others."""
    r = R.random()
    if r < .3: return 'ix[%s]' % (index(d + 1) if d < 3 and R.random() < .4 else val())
    if r < .5: return 'iy[%s, %s]' % (st(), index(d + 1) if d < 3 and R.random() < .3 else st())
    if r < .65: return 'iy[%s]' % (index(d + 1) if d < 3 and R.random() < .3 else val())
    if r < .72: return 'iy[iy][%s]' % st()
    if r < .8: return 'iz[%s]' % st()
    if r < .85: return 'iz[%s, %s]' % (st(), st())
    if r < .9: return 'viaix[%s]' % val()
    if r < .93: return 'is[%s]' % val()
    if r < .94: return 'Host.Get(%s, %s)' % (c(['ix', 'iy', 'iz', 'aint', 'is']), val())
    if r < .95: return c(['Ix', 'OpA', 'Is', 'Host']) + '[%s]' % num()
    return 'iy[%s, %s, %s]' % (c(['true', 'false']), val(), val())
def store():
    if R.random() < .06: return 'Host.Set(%s, %s, %s)' % (c(['ix', 'iy', 'iz', 'aint', 'is']), val(), index())
    return index() + ' = ' + (index() if R.random() < .4 else val())
def hook():
    acts = []
    for _ in range(R.randint(1, 3)):
        r = R.random()
        if r < .35: acts.append('x = ' + index())
        elif r < .55: acts.append(store())
        elif r < .65: acts.append("pcall(error, 'e')")
        elif r < .75: acts.append('x = pcall(function() return %s end)' % index())
        elif r < .83: acts.append('x = coroutine.wrap(function() local q = %s coroutine.yield(q) return %s end)()' % (index(), index()))
        elif r < .85: acts.append('coroutine.yield(%s)' % c(['1', 'x', index()]))
        elif r < .9: acts.append('x = %s %s %s' % (operand(), c(['+', '-', '<', '==', '/']), operand()))
        elif r < .95: acts.append("if tag == '%s' then error('from hook ' .. tag) end" % c(['get', 'set', 'get2', 'set2', 'str', 'cmp', 'op', 'sets', 'gets', 'getz', 'getv']))
        else: acts.append("if tag == '%s' then error({}) end" % c(['get', 'set', 'get2', 'str', 'eq']))
    return 'hook(function(tag, a, b, v) local x %s return %s end) ' % ('; '.join(acts), c(['x', 'a', 'nil', '1', 'v', "'h'", 'x']))
def operand(): return c(['a1', 'a2', 'b1', 'b2', 'c1', 'c2', 's1', 's2', 'm1', 'm2', 'pa', 'pb', 'p3', 'p4', 'sp', 'thr', '1', '2.5', "'x'", 'nil', 'mt', 'mt2', 'OpA', 'true', 'a1', 'b1', 'c1'])
def operator():
    x = operand()
    o = c(['+', '-', '*', '/', '%', '==', '~=', '<', '<=', '>', '>=', '..', 'neg', 'len', 'call', '^'])
    if R.random() < .15: return 'return Host.Meta(%s, %s, %s)' % (c(["'__add'", "'__sub'", "'__mul'", "'__unm'", "'__eq'", "'__lt'", "'__le'", "'__len'", "'__concat'", "'__mod'", "'__call'"]), c(['a1', 'b1', 'b2', 'c1', 's1', 'm1', 'm2', 'pa', 'p4', 'thr', 'OpA']), operand())
    if R.random() < .1: return 'local a, b = unpack(Host.Two(%s, %s)) return a, b' % (c(['ix', 'iy', 'iz', 'aint', 'is']), val())
    if o == 'neg': e = '-' + x
    elif o == 'len': e = '#' + x
    elif o == 'call': e = '%s(%s)' % (x if x[0].isalpha() and x not in ('nil', 'true') else 'c1', val())
    else: e = x + ' ' + o + ' ' + (x if R.random() < .1 else operand())
    if R.random() < .3 and o not in ('call',): return 'local r = {} for _, p in ipairs({ %s }) do r[#r + 1] = pcall(function() return p %s %s end) and (p %s %s) end return unpack(r)' % (
        ', '.join(operand() for _ in range(4)).replace('nil', '1'), o if o not in ('neg', 'len') else '+', 'b1', o if o not in ('neg', 'len') else '+', 'b1')
    return 'return ' + e
def sites():
    """One place in the code that indexes objects of many types."""
    o = ', '.join(c(ARRAYS + ['ix', 'iy', 'iz', 'is', 'viaix', 'thr', 'mt', 'Ix', 'num', 'ajag[0]', "'str'"]) for _ in range(R.randint(2, 6)))
    k, v = val(), val()
    return 'local r = {} for _, o in ipairs({ %s }) do for _ = 1, 2 do r[#r + 1] = tostring(select(2, pcall(function() %s return o[%s] end))):gsub(": .*", "") end end return table.concat(r, " ")' % (o, 'o[%s] = %s' % (k, v) if R.random() < .5 else '', k)
def sort():
    o = c([['a1', 'a2', 'b1', 'b2'], ['b1', 'b2'], ['pa', 'pb'], ['pa', 'pb', 'p3'], ['pa', 'pb', 'p4'], ['s1', 's2', 'OpS.__new(-1)'], ['c1', 'c2'], ['m1', 'm2'], ['b1', '1', 'c1']])
    return 'local t = { %s } table.sort(t) return unpack(t)' % ', '.join(c(o) for _ in range(R.randint(2, 6)))
def array():
    a = c(ARRAYS)
    i = a[-1] in '23' and a != 'aobject'
    ix = lambda: c(['0', '1', '2', num()])
    n = (3 if a == 'aint3' else 2) if i else 1
    if R.random() < .1: n = R.randint(1, 3)
    k = ', '.join(ix() if R.random() < .93 else val() for _ in range(n))
    r = R.random()
    if r < .35: return 'return %s[%s]' % (a, k)
    if r < .8: return '%s[%s] = %s return %s[%s], %s' % (a, k, val(), a, k, a)
    if r < .85: return 'return #%s, %s.Length, %s.Rank' % (a, a, a)
    if r < .9: return 'local r = {} for i = -1, 4 do r[#r + 1] = select(2, pcall(function() return %s[i] end)) end return unpack(r)' % a
    # Mono's Array.SetValue ends the process for a reference in an array of nullables.
    if r < .95 and a not in ('anint', 'anbool', 'ansv'): return 'return %s:GetValue(%s), %s:SetValue(%s, %s), %s[0]' % (a, ix(), a, val(), ix(), a)
    return 'for i = 0, 2 do pcall(function() %s[i] = %s end) end return %s' % (a, val(), a)
def box():
    r = R.random()
    if r < .2: return 'box:Keep(%s) box:Keep(%s) return box.Kept, box:Keep(%s), box.All' % (val(), val(), val())
    if r < .3: return 'box.Kept = %s box.Cmp = %s box.Vt = %s return box.Kept, box.Cmp, box.Vt' % (val(), val(), num())
    if r < .4: return 'local a, b, c, d = box:RefInt(%s, %s, %s) return b, c, d, box:ByVal(%s, true), box:ByVal(1, false)' % (num(), c(['true', 'false']), num(), num())
    if r < .5: return 'box.Kept = %s local _, a = box:RefObj(%s) local _, b = box:RefObj(true) return a, b, box:Eq(%s, %s)' % (val(), val(), val(), val())
    if r < .6: return 'local _, a = box:RefOpt(%s) return a, box:Opt(), box:Opt(%s), select(2, box:OutInt(%s))' % (num(), num(), num())
    if r < .7: return 'return box:Sum(%s, %s), box:SumB(true, false, true), box:Sum(1, 2), box:SumB(true)' % (num(), num())
    if r < .75: return 'return box:Nul(%s, %s), box:Nul(3, true), box:Many(1, 2, 3, true, true), select(2, box:Many(%s, %s, 1, false, true))' % (num(), c(['true', 'false', 'nil']), num(), num())
    if r < .85: return 'return box:Types(%s, %s, %s, %s)' % (val(), val(), num(), val())
    return 'local m = Mut.__new(1) box.Mu = m return Mut.%s(m), m.N, box.Mu.N, Mut.ByIface(m), Mut.ByDef(), Mut.ByDef(), Mut.ByNul(m), m' % c(['ByIface', 'ByObj', 'ByVal', 'ByRef', 'ByNul', 'ByDef'])
def throw():
    n = R.randint(0, 18)
    h = "hook(function() %s end) " % c(["error('deep')", 'error({})', 'return ix[1] + nil', "return thr:M(%d)" % R.randint(0, 13), 'return 1']) if n == 14 else ''
    e = c(['thr:M(%d)', 'thr:V(%d)', 'thr:O(%d)', 'Thrower.S(%d)', 'thr:Ov(%d)', "thr:Ov('s', %d)", 'thr:Re(%d)', 'thr:Pa(%d)', 'thr[%d]', 'Thrower.__new(%d)', 'Thrower.__new(%d, 0)', 'thr + %d', '%d + thr'])
    if R.random() < .5: return h + 'return ' + e % n
    w = c(['thr.PInt = %d', 'thr.PBool = (%d == 1)', 'Thrower.PSt = %d', 'Thrower.PSo = %d', 'thr[%d] = 0', 'thr[0] = %d', "thr.PStr = ('x'):rep(%d)"]) % n
    if R.random() < .4: return h + w
    return h + 'thr.Get = %d Thrower.SGet = %d ' % (n, n) + c(['return thr.PInt', 'return thr.PStr', 'return thr.PBool', 'return Thrower.PSt', 'return Thrower.PSo', 'return #thr', 'return thr.Length', 'return -thr', 'return thr == thr2', 'return thr ~= 1',
        'return tostring(thr)', 'return tonumber(thr)', 'thr.Ev.add(id)', 'thr.Ev.remove(id)', 'local n = 0 for x in thr:Items() do n = n + x end return n', "return thr .. 'x'", "return ('%s'):format(thr)", 'return Num.I(thr, 1, 1, true, 1)', 'return BadStatic.F()', 'return BadStatic.__new():M()'])
def numbers():
    r = R.random()
    if r < .2: return 'return Num.I(%s, %s, %s, %s, %s)' % (st(), val(), num(), c(['true', 'false', 'nil', '1']), num())
    if r < .3: return 'return Num.L(%s, %s, %s)' % (val(), num(), num())
    if r < .4: return 'return Num.S(%s, %s, %s, %s)' % (num(), num(), num(), num())
    if r < .5: return 'return Num.M(%s, %s, %s)' % (val(), val(), val())
    if r < .6: return 'return Num.N(%s)' % ', '.join(val() for _ in range(R.randint(0, 5)))
    if r < .7: return 'return num:D(%s)' % ', '.join(val() for _ in range(R.randint(0, 5)))
    f = c(['Fi', 'Ff', 'Fd', 'Fb', 'Fl', 'Fn', 'Fy', 'Fo', 'Fe', 'Fs', 'Fv', 'Fsv', 'Pi', 'Pf', 'Pd', 'Pb', 'Pl', 'Pn', 'Py', 'Po', 'Pe', 'Ps', 'Pv', 'Psv', 'Ro', 'Co', 'Wo', 'Ri', 'Pp', 'Nix'])
    if r < .75: return 'Num.Si = %s Num.Sb = %s return Num.Si, Num.Sb, num.Si' % (val(), val())
    if r < .8: return 'Num.%s = %s' % (f, val())
    return 'num.%s = %s return num.%s, num.Fi, num.Pi' % (f, val(), f)
def struct():
    return ' '.join(c(['is.P = %s' % val(), 'is.Q = %s' % val(), 'is.N = %s' % val(), 'is[%s] = %s' % (num(), val()), 'local x = is.P', 'local x = is.Q', 'local x = is.R', 'is.R = %s' % st(), 'log(is[1], is.P)', 'log(is.R, is.N)']) for _ in range(R.randint(1, 5))) + ' return is.P, is.N, is.D, is.R, is.Q, is'

with open('calls.txt', 'w') as out:
    for _ in range(N):
        r = R.random()
        if r < .35: s = (hook() if R.random() < .8 else '') + ' '.join(c([lambda: 'log(%s)' % index(), store, lambda: 'log(pcall(function() return %s end))' % index()])() + ';' for _ in range(R.randint(1, 3))) + ' return ' + c([index, index, lambda: 'iz:Keeps()', lambda: 'Num.I(%s, %s, 1, true, %s)' % (index(), index(), index())])()
        elif r < .48: s = (hook() if R.random() < .3 else '') + operator()
        elif r < .5: s = (hook() if R.random() < .5 else '') + sort()
        elif r < .53: s = (hook() if R.random() < .3 else '') + sites()
        elif r < .68: s = array()
        elif r < .78: s = box()
        elif r < .88: s = throw()
        elif r < .97: s = numbers()
        else: s = struct()
        if not STRUCT or not STRUCT.search(s): out.write(s + '\n')
