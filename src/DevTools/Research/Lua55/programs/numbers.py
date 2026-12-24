# Small programs around the numbers of Lua 5.5: integers and floats at their limits in operators, conditions, loops, table
# keys, texts and the math library. The same value is a constant, a local, an upvalue, a field or an argument, because each
# of them takes another way through the VM.
# usage: numbers.py SEED COUNT [kind,...]
import random,sys
r=random.Random(int(sys.argv[1])); N=int(sys.argv[2]); c=r.choice; ri=r.randint; p=lambda q:r.random()<q
kinds=sys.argv[3].split(',') if len(sys.argv)>3 else None
INT=['0','1','-1','2','3','-3','5','7','10','-10','63','64','65','255','256','1000','2147483647','2147483648','-2147483648','4294967296','9007199254740991','9007199254740992','9007199254740993','-9007199254740993','4611686018427387904','9223372036854775807','math.mininteger','math.mininteger + 1','9223372036854775806','0xffffffffffffffff','0x7fffffffffffffff','0xf0f0f0f0f0f0f0f0']
FLT=['0.0','-0.0','1.0','-1.0','2.0','3.0','0.5','-0.5','1.5','-2.5','3.7','10.0','64.0','1e15','1e16','1e100','-1e100','1e308','5e-324','2^31','2^53','2^53 + 1.0','2^62','2^63','-2^63','2^64','9.3e18','-9.3e18','math.huge','-math.huge','0/0','0.1','1/3','1e-5','123456.789','9223372036854774784.0']
STR=['"10"','"3.0"','"0x10"','" 7 "','"-2"','"1e2"','"abc"','""','"9223372036854775808"','"0xffffffffffffffff"','"9223372036854775807"','"nan"','"1_0"','"0x1p4"','"5."']
ODD=['nil','true','{}','F']
def val(num=False):
    q=r.random()
    if q<.5: return c(INT)
    if q<.88 or num: return c(FLT)
    return c(STR) if q<.97 else c(ODD)
small=lambda:c(['0','1','2','3','-1','-2','1.0','2.0','0.5','-0.0','4','7'])
AR=['+','-','*','/','//','%','^']; BIT=['&','|','~','<<','>>']; CMP=['==','~=','<','<=','>','>=']
class Vars:
    "gives a value a place and returns how to read it"
    def __init__(s): s.pre=[]; s.args=[]; s.loc=[]; s.n=0
    def put(s,v,literal=.3):
        q=r.random(); s.n+=1; n=s.n
        if q<literal: return f'({v})' if v[0]=='-' or ' ' in v or '^' in v or '/' in v else v
        if q<literal+.3: s.loc.append(f'local v{n} = {v}'); return f'v{n}'
        if q<literal+.4: s.pre.append(f'local u{n} = {v}'); return f'u{n}'
        if q<literal+.5: s.pre.append(f'local T{n} = {{f = {v}, {v}}}'); return f'T{n}'+c(['.f','[1]'])
        s.args.append(v); return f'p{len(s.args)}'
def program(body,s):
    f=', '.join(f'p{i+1}' for i in range(len(s.args)))
    a=''.join(', '+x for x in s.args)
    return '\n'.join(s.pre+[f'local function f({f})']+s.loc+[body,'end',f'P(pcall(f{a}))',f'P(pcall(f{a}))' if p(.3) else 'P(1)'])
def tree(s,d,ops=None):
    if d==0 or p(.15): return s.put(val())
    q=r.random()
    if q<.1: return f'(-{tree(s,d-1)})'
    if q<.15: return f'(~{tree(s,d-1)})'
    return f'({tree(s,d-1)} {c(ops or AR*2+BIT)} {tree(s,d-1)})'
def expr():
    s=Vars(); return program('\n'.join(f'P(pcall(function() return {tree(s,ri(1,3))} end))' if p(.5) else f'P({tree(s,1)})' for _ in range(ri(1,4))),s)
def cond():
    s=Vars(); o=[]
    def cmp(): return f'{s.put(val(p(.8)))} {c(CMP)} {s.put(val(p(.8)))}'
    for _ in range(ri(1,4)):
        o.append(c([lambda:f'if {cmp()} then P("y") else P("n") end',lambda:f'if not ({cmp()}) then P("y") else P("n") end',lambda:f'P({cmp()})',lambda:f'if {cmp()} {c(["and","or"])} {cmp()} then P("y") else P("n") end',lambda:f'local x = {cmp()} and 1 or 2.0 P(x)',lambda:f'while {cmp()} do P("w") break end',lambda:f'local n = 0 repeat n = n + 1 until {cmp()} or n > 2 P(n)',
            lambda:f'if {s.put(val(True))} {c(AR+BIT)} {small()} {c(CMP)} {small()} then P("y") else P("n") end',lambda:f'local t = {{{", ".join(c(INT+FLT[:-10]) for _ in range(4))}}} pcall(table.sort, t) P(t[1], t[2], t[3], t[4])' if 0 else f'P(math.max({c(INT)}, {c(FLT)}), math.min({c(FLT)}, {c(INT)}))'])())
    return program('\n'.join(o),s)
def loops():
    s=Vars(); o=[]
    for _ in range(ri(1,3)):
        a,b=(c([small(),val(True)]) for _ in 'ab'); st=c([small(),small(),val(True),val()])
        k=c(['P(i)','P(i, i + 1)','S = S + i','P(i * 2, i % 3)','if i == 2 then P("two") end P(i)','t[i] = i','P(t[i])'])
        o.append(f'do local S, t, n = {c(["0","0.0"])}, {{5, 6, 7}}, 0 for i = {s.put(a)}, {s.put(b)}{"" if p(.4) else ", "+s.put(st)} do n = n + 1 if n > 6 then break end {k} end P(S, n, #t < 9) end')
        if p(.4): o.append(f'local i, n = {s.put(val(True))}, 0 while i {c(["<","<=",">","~="])} {s.put(val(True))} do i = i {c("+-*")} {small()} n = n + 1 if n > 5 then break end end P(i, n)')
    return program('\n'.join(o),s)
def keys():
    s=Vars(); k=lambda:s.put(c([small(),small(),val(True),val(True),val(),'2^53','9007199254740993','1.0','2.0']))
    o=[f'local t = {{{", ".join(c([f"[{k()}] = {ri(1,99)}",str(ri(100,199)),str(ri(100,199))]) for _ in range(ri(0,5)))}}}'.replace('[nil]','[8]')]
    for _ in range(ri(2,7)):
        o.append(c([lambda:f'P(pcall(function() t[{k()}] = {ri(200,299)} end))',lambda:f'P(pcall(function() t[{k()}] = nil end))',lambda:f'P(t[{k()}], rawget(t, {k()}))',lambda:f'P(#t)',lambda:f'local x = {k()} if x == x and x ~= nil then t[x] = {small()} t[x] = t[x] {c("+-*")} {small()} P(t[x]) end',lambda:f'P(pcall(next, t, {k()}))' if 0 else 'P(#t, t[#t], t[#t + 1.0])',
            lambda:'local q = 0 for k, v in pairs(t) do q = q + 1 assert(rawequal(t[k], v)) if math.type(k) == "float" and k == math.floor(k) and k >= -2^63 and k < 2^63 then P("float key", k) end end P(q)',lambda:f'for i, v in ipairs(t) do P(i, v) end',lambda:'local n, o = 0, {} for k in next, t do o[#o + 1] = tostring(k) end table.sort(o) P(table.concat(o, " "))',lambda:f'pcall(table.insert, t, {s.put(val())}) P(#t, t[#t])',lambda:f'P(pcall(rawset, t, {k()}, 1))' if 0 else 'P(select("#", table.unpack(t)))',lambda:f'P(pcall(table.remove, t, {c(["1","1.0","","2"]) or "nil"}))'])())
    return program('\n'.join(o),s)
def maths():
    s=Vars(); f=['floor','ceil','abs','max','min','fmod','modf','tointeger','type','ult','sqrt','huge']
    def call():
        g=c(f[:-1]); n={'max':ri(1,4),'min':ri(1,4),'fmod':2,'ult':2}.get(g,1)
        return f'P(pcall(math.{g}{"".join(", "+s.put(val()) for _ in range(n if p(.95) else n-1))}))'
    o=[c([call,call,call,lambda:f'local x = math.{c(["floor","ceil","abs"])}({s.put(val(True))}) P(x, x + 1)',lambda:f'P(math.max({s.put(val(True))}, {s.put(val(True))}) {c(CMP)} {small()})',lambda:f'local ok, e = pcall(math.random, {s.put(val())}, {s.put(val())}) P(ok, math.type(e))' if p(.5) else 'local x = math.random(3, 9) P(math.type(x), x >= 3 and x <= 9)'])() for _ in range(ri(1,5))]
    return program('\n'.join(o),s)
def texts():
    s=Vars(); v=lambda:s.put(val())
    fm=lambda:'%'+c(['','','5','-5','05','+','.3','10.2',' ','#'])+c('ddddxXogefsc')
    o=[c([lambda:f'P(pcall(tostring, {v()}))',lambda:f'P(pcall(function() return {v()} .. {v()} end))',lambda:f'P(pcall(function() return "a" .. {v()} .. {c(["1","1.0","true"])} end))' if 0 else f'P("a" .. {s.put(val(True))} .. "b" .. {s.put(val(True))})',lambda:f'P(pcall(tonumber, {v()}))',lambda:f'P(pcall(tonumber, {c(STR+[chr(34)+"zz"+chr(34),chr(34)+"-7f"+chr(34)])}, {c(["10","16","36","2","8.0","1","37","2.5"])}))',lambda:f'P(pcall(string.format, "{fm()}|{fm()}", {v()}, {v()}))',lambda:f'P(pcall(string.format, "%q", {v()}))',
        lambda:f'P(pcall(table.concat, {{{s.put(val(True))}, {s.put(val(True))}, 3.0}}, ","))',lambda:f'P(pcall(string.rep, "ab", {s.put(c([small(),val()]) if 0 else small())}))',lambda:f'P(pcall(string.sub, "hello", {s.put(small())}, {v()}))',lambda:f'P(pcall(string.byte, "hello", {s.put(small())}, {s.put(small())}))',lambda:f'P(pcall(select, {v()}, "a", "b", "c"))',lambda:f'P(pcall(string.char, {small()}, {s.put(c(["65","66.0","300","3.5"]))}))' if 0 else 'P(("abcb"):find("b"), ("abc"):len(), #"abc")',lambda:f'P(load("return " .. tostring({s.put(val(True))})))' if 0 else 'P(1 .. "", 1.0 .. "", -0.0 .. "")'])() for _ in range(ri(1,5))]
    return program('\n'.join(o),s)
def steps():
    "statements that the VM runs in one step"
    s=Vars(); o=[f'local a, b, i = {val(True)}, {val(True)}, {c(["0","1","0.0","math.maxinteger - 2","math.mininteger + 1","2^53"])}',f'local t = {{x = {val(True)}, {val(True)}, {val(True)}}}']
    A=lambda:c(['a','b','i','t.x','t[1]','t[i]','t[2]','U',small(),small(),val(True)])
    L=lambda:c(['a','b','i','t.x','t[1]','U','t[2]'])
    s.pre.append(f'local U = {val(True)}')
    for _ in range(ri(3,9)):
        x=L(); o.append(c([lambda:f'{x} = {x} {c("+-*/%")} {A()}',lambda:f'{x} = {x} {c("+-")} 1',lambda:f'{x} = {A()} {c(AR+BIT)} {A()}',lambda:f'if {A()} {c(CMP)} {A()} then {x} = {A()} end',lambda:f'if a % {small()} == {small()} then P("m") end',lambda:f'{L()}, {L()} = {A()}, {A()}',lambda:f'{x} = -{A()}'.replace('--','- -'),lambda:f'for j = {small()}, {small()} do {x} = {x} + j end',lambda:f'{x} = {A()} // {A()}',lambda:f'{x} = {A()} + {A()} * {A()}',lambda:f'{x} = math.floor({A()})',lambda:f'{x} = {A()} < {A()} and {A()} or {A()}',lambda:f'P({L()})'])())
    return program('\n'.join(o)+'\nP(a, b, i, t.x, t[1], t[2], U)',s)
K=dict(expr=expr,cond=cond,loops=loops,keys=keys,maths=maths,texts=texts,steps=steps)
ks=kinds or list(K)
print('\n--@@@\n'.join(K[c(ks)]() for _ in range(N)))
