# Small programs around what the VM does in one step: field caches, several results, yields inside metamethods, goto and
# closures, failing assignments, tables that change under a loop, tail calls, numbers at the limits, error texts.
# usage: deep.py SEED COUNT [kind,...]   BROKEN=1 breaks statements over several lines
import os,random,sys
r=random.Random(int(sys.argv[1])); N=int(sys.argv[2]); c=r.choice; p=lambda q:r.random()<q; ri=r.randint
kinds=sys.argv[3].split(',') if len(sys.argv)>3 else None
def some(f,lo,hi): return [f() for _ in range(ri(lo,hi))]
def j(f,lo,hi,sep=', '): return sep.join(some(f,lo,hi))
KEYS='a b c d m'.split()
val=lambda:c(['1','2','3','"s"','false','true','nil','0','7.5','{}','"10"'])
nonnil=lambda:c(['1','2','3','"s"','false','true','0','-4','"10"'])

# --- fields: one site sees tables of many layouts, whose metatables and __index chains change
def fields():
    T=['A','B','C','D','E'][:ri(2,5)]; t=lambda:c(T); k=lambda:c(KEYS)
    o=[]
    for x in T:
        ks=[k() for _ in range(ri(0,5))]
        o.append(f'local {x} = {{{", ".join([f"{y} = {val()}" for y in ks]+some(nonnil,0,3))}}}')
    o.append('local M = {'+', '.join(f'{{__index = {c(T+["function(t, k) P(\"ix\", nm(t), k) return k end","nil","nil"])}, __newindex = {c(T+["nil","nil","nil","function(t, k, v) P(\"nx\", nm(t), k, v) rawset(t, k, v) end"])}}}' for _ in range(3))+'}')
    pre='local nm\n'
    names='nm = function(x) '+' '.join(f'if rawequal(x, {x}) then return "{x}" end' for x in T)+' return type(x) == "table" and "table" or type(x) == "function" and "function" or x end'
    # sites
    S=[]
    def site(up=False):
        a=c(T) if up else 't'; K=k(); q=k(); n=ri(1,4)
        return c([
          lambda:f'return {a}.{K}',lambda:f'local x = {a}.{K} return x, x',lambda:f'if {a}.{K} then return "y" end return "n"',lambda:f'if not {a}.{K} then return "n" else return "y" end',
          lambda:f'return {a}.{K} and {a}.{q}',lambda:f'return {a}.{K} or {a}.{q}, {a}.{q}',lambda:f'local x x = {a}.{K} or v return x',lambda:f'return {a}[k]',lambda:f'local x = {a}[k] return x',
          lambda:f'if {a}[k] then return 1 end return 2',lambda:f'return {a}[{n}]',lambda:f'local x = {a}[{n}] return x',lambda:f'if {a}[{n}] then return "y" end',lambda:f'if {a}[{n}] == nil then return "nil" end return "no"',
          lambda:f'{a}.{K} = v return {a}.{K}',lambda:f'{a}.{K} = {val()} return {a}.{q}',lambda:f'{a}[k] = v return {a}[k]',lambda:f'{a}[{n}] = v return {a}[{n}], #{a} >= 0',lambda:f'{a}[{n}] = {val()}',lambda:f'{a}[k] = {val()} return {a}.{K}',
          lambda:f'{a}.{K} = nil return {a}.{K}',lambda:f'{a}.{K}, {a}.{q} = v, {a}.{K} return {a}.{K}, {a}.{q}',lambda:f'if {a}.{K} == v then return "same" end return "other"',lambda:f'if {a}.{K} == {a}.{q} then return 1 end return 0',
          lambda:f'local n = 0 while {a}.{K} do n = n + 1 {a}.{K} = nil if n > 3 then break end end return n',lambda:f'return {a}:m(v)',lambda:f'local x, y = {a}:m(v, k) return y, x',lambda:f'return ({a}:{K}(v))',lambda:f'if {a}:m() then return 1 end',
          lambda:f'{a} = {a}.{K} return {a}' if not up else f'return {a}.{K}',lambda:f'{a} = {a}[k] return {a}' if not up else f'return {a}[k]',lambda:f'k = {a}[k] return k',lambda:f'return {a}.{K}.{q}',lambda:f'return {a}.{K}[k]',lambda:f'{a}.{K}.{q} = v',lambda:f'return {a}[{a}.{K}]',
          lambda:f'return ({a}.{K})',lambda:f'return -{a}[{n}]',lambda:f'return {a}.{K} .. ""',lambda:f'return {a}[{n}] + 1',lambda:f'for i = 1, 3 do v = {a}[i] end return v',lambda:f'for i = 1, 3 do {a}[i] = i end return {a}[2]',lambda:f'return #{a}.{K}',
          lambda:f'return function() return {a}.{K}, {a}[k] end' if 0 else f'return (function() local z = {a}.{K} return z, {a}[k] end)()',lambda:f'local s = "" s = s .. type({a}.{K}) return s'])()
    ns=ri(3,8)
    for i in range(ns): S.append(f'F[{i+1}] = function(t, k, v) {site(p(.25))} end')
    rkey=lambda:c([f'"{k()}"',f'"{k()}"','1','2','3','4','1.5','true'])
    fn='function(self, ...) return nm(self), ... end'
    ops=[]
    for _ in range(ri(12,34)):
        q=r.random()
        if q<.66:
            f=ri(1,ns); ops.append(f'P({f}, R(F[{f}], {t()}, {rkey()}, {c([nonnil,val])()}))')
            if p(.4): ops.append(ops[-1])
        elif q<.72: ops.append(f'setmetatable({t()}, {c(["nil","M[1]","M[2]","M[3]","M[1]"])})')
        elif q<.77: ops.append(f'M[{ri(1,3)}].__index = {c(T+["nil","function(t, k) return nm(t) end"])}')
        elif q<.79: ops.append(f'M[{ri(1,3)}].__newindex = {c(T+["nil","nil"])}')
        elif q<.83: ops.append(f'rawset({t()}, {rkey()}, {val()})')
        elif q<.88: ops.append(f'rawset({t()}, "m", {fn})')
        elif q<.92: ops.append(f'for k in next, {(x:=t())} do {x}[k] = nil end')
        elif q<.95: ops.append(f'{(x:=t())} = {{{", ".join(f"{k()} = {val()}" for _ in range(ri(0,4)))}}}' + ' '+c(['',f'setmetatable({x}, M[1])']))
        elif q<.97: ops.append(f'for i = 1, {ri(3,12)} do rawset({t()}, "x" .. i, i) end')
        else: ops.append(f'P(select("#", next({t()})))')
    ops+= [f'P("{x}", raw({x}))' for x in T]
    return pre+'\n'.join(o)+'\n'+names+'\nlocal function raw(t) local x = {} for k, v in next, t do x[k] = nm(v) end return x end\nlocal function R(f, ...) local x = table.pack(pcall(f, ...)) for i = 1, x.n do x[i] = nm(x[i]) end return table.unpack(x, 1, x.n) end\nlocal F = {}\n'+'\n'.join(S)+'\n'+'\n'.join(ops)

# --- results: lists of 0 to 300 values through every producer and every consumer
def results(library=False):
    cnt=lambda:c([0,0,1,1,2,2,3,4,5]+([62,63,64,65,249,250,251,300] if p(.15) else []))
    def lst(n=None):
        n=cnt() if n is None else n
        if n>5: return f'table.unpack(big, 1, {n})'
        return ', '.join(c(['1','nil','false','"x"','2','T','...','(...)','one()','two()']) for _ in range(n))
    def libf(d):
        n=cnt(); i=ri(1,3)
        return c([lambda:f'("k=v,a=b"):find("(%w)=(%w)"{c(["",", 3",", 99",", -3"])})',lambda:'("abc"):find("b", 1, true)',lambda:f'("key=val"):match("{c(["(%w+)=(%w+)","(k)(e)(y)()","()","x","(.)"+"(.?)"*6])}")',lambda:'("abc"):gsub("%w", "%0%0")',lambda:'("abc"):gsub("b", {b = false})',lambda:'("a b"):gmatch("(%w)()")()',lambda:f'table.unpack(big, {i}, {i+n})',lambda:f'table.unpack({{{lst()}}}, 1, {n})',
            lambda:f'table.unpack({{{lst()}}})',lambda:f'select({ri(1,4)}, {producer(d+1) if d<2 else "two()"})',lambda:f'select(-1, 1, {producer(d+1) if d<2 else "two()"})',lambda:f'select("#", {producer(d+1) if d<2 else "two()"})',lambda:f'next({{{c(["5","a = 6",""])}}})',lambda:'next(big, 3)',lambda:'math.modf(-3.5)',lambda:'math.frexp(10)',lambda:'("abc"):byte(1, -1)',lambda:f'table.unpack(big, 2, {ri(1,4)})',
            lambda:f'pcall({c(["next, {7}","string.find, "+chr(34)+"abc"+chr(34)+", "+chr(34)+"(b)"+chr(34),"table.unpack, big, 1, "+str(n),"select, 2, 1, 2, 3","math.modf, 2.5","select, 0"])})',lambda:'(function(...) return select(2, ...) end)(1, 2, nil)',lambda:'(function() return ("x"):find("x") end)()',lambda:f'(function(t) return table.unpack(t, 1, {n}) end)(big)',lambda:'coroutine.wrap(function() return next({9}) end)()',lambda:'coroutine.wrap(next)({8})',lambda:'LX.x',lambda:'(LX + 1)',lambda:'LX(1)'])()
    def producer(d=0):
        if library and p(.75): return libf(d)
        return c([lambda:f'none()',lambda:'one()',lambda:'two()',lambda:'three()',lambda:'...',lambda:f'id({lst()})',lambda:f'tail({lst()})',lambda:f'O({lst()})',lambda:f'O:m({lst()})',lambda:f'T.two()',lambda:f'pcall({c(["none","one","two","three","id","err","O"])}{", "+x if (x:=lst()) else ""})',
          lambda:f'select({ri(1,3)}, {lst(ri(1,4))})',lambda:f'table.unpack({{{lst()}}})',lambda:f'(function(...) return {lst()} end)({lst()})',lambda:f'(function(...) local a, b = ... return b, {lst(ri(1,3))} end)({lst()})',lambda:f'xpcall({c(["none","one","two","three","err","id"])}, H{", "+x if (x:=lst()) else ""})',
          lambda:f'coroutine.wrap(function(...) coroutine.yield({lst()}) end)({lst()})',lambda:f'coroutine.wrap(id)({lst()})',lambda:'("k=v"):find("(%w)=(%w)")',lambda:'("abc"):byte(1, -1)',lambda:f'deep({ri(0,3)}, {lst(ri(1,3))})',lambda:f'pcall(pcall, {c(["two","err","none"])})',
          lambda:f'({producer(d+1) if d<2 else "two()"})',lambda:f'id({lst(ri(1,3))}, {producer(d+1) if d<2 else "two()"})',lambda:f'pcall(id, {producer(d+1) if d<2 else "two()"})',lambda:f'next({{{lst(ri(0,1))}}})',lambda:f'O.x',lambda:f'O + 1',lambda:f'#O'])()
    def consumer():
        P0=producer
        return c([lambda:f'P({P0()})',lambda:f'P({lst(1)}, {P0()})',lambda:f'P({P0()}, {P0()})',lambda:f'local a = {P0()} P(a)',lambda:f'local a, b = {P0()} P(a, b)',lambda:f'local a, b, c = {P0()} P(a, b, c)',lambda:f'local a, b, c = {P0()}, {P0()} P(a, b, c)',
          lambda:f'local a, b, c a, b, c = {P0()} P(c, b, a)',lambda:f'local a, b = 1, 2 a, b = b, {P0()} P(a, b)',lambda:f'u1, u2 = {P0()} P(u1, u2)',lambda:f'g1, g2, g3 = {P0()} P(g1, g2, g3)',lambda:f'T.x, T.y = {P0()} P(T.x, T.y) T.x, T.y = nil',lambda:f'local a T.x, a = {P0()} P(a, T.x) T.x = nil',
          lambda:f'local t = {{{P0()}}} P(#t, t[1], t[2], t[#t])',lambda:f'local t = {{{lst(ri(1,3))}, {P0()}}} P(t)',lambda:f'local t = {{x = {P0()}, {P0()}}} P(t.x, t[1], t[2])',lambda:f'local t = {{{P0()}, {P0()}, nil}} P(t[1], t[2], t[3])',lambda:f'return {P0()}',lambda:f'return {lst(1)}, {P0()}',lambda:f'return ({P0()})',
          lambda:f'if {P0()} then P(1) else P(0) end',lambda:f'if not {P0()} then P(1) else P(0) end',lambda:f'P({P0()} == {P0()})',lambda:f'local a = {P0()} or {P0()} P(a)',lambda:f'local a, b = {P0()} and {P0()} P(a, b)',lambda:f'while {P0()} do P("w") break end',lambda:f'repeat local q, w = {P0()} until q or true',
          lambda:f'for i = 1, 2 do local a, b = {P0()} P(i, a, b) end',lambda:f'for a, b, d in it({P0()}) do P(a, b, d) break end',lambda:f'for i = 1, 3 do {P0() if 0 else "id("+P0()+")"} end',lambda:f'P(select("#", {P0()}))',lambda:f'P(select("#", {P0()}, {P0()}))',lambda:f'P(type({P0()}))',lambda:f'T[{P0()}] = 1',
          lambda:f'P(T[{P0()}])',lambda:f'local s = "a" .. tostring({P0()}) P(s)',lambda:f'local function f(a, ...) return select("#", ...), a end P(f({P0()}))',lambda:f'local function f(a, b) b = b or 5 return b, a end P(f({P0()}))',lambda:f'local function f(...) local a, b = ... return ... end P(f({P0()}))',lambda:f'local a, a = {P0()} P(a)',
          lambda:f'local a, b, c, d = {P0()} local function g() return a, b, c, d end a = 1 P(g())',lambda:f'table.insert(T, {P0()}) P(#T)'if 0 else f'P(table.pack({P0()}).n)',lambda:f'P(math.max({P0()}))',lambda:f'local a, b = 5 a, b = {P0()} P(a, b) a = {P0()} P(a)',lambda:f'({P0()}):x()' if p(.2) else f'P({P0()})'])()
    body='\n'.join(f'P(pcall(function(...) {consumer()} end{", "+x if (x:=j(lambda:c(["1","nil",chr(34)+"v"+chr(34),"false"]),0,4)) else ""}))' for _ in range(ri(4,10)))
    return '''local big = {} for i = 1, 300 do big[i] = i end
local LX = setmetatable({}, {__index = function() return select(2, 1, 2, 3) end, __add = function() return ("q"):find("q") end, __call = function(self, ...) return select(1, ...) end}) local T, O = {} local u1, u2 local g1, g2, g3
local function none() end local function one() return 11 end local function two() return 21, 22 end local function three() return 31, nil, 33 end
local function it(f, ...) if type(f) == "table" and f ~= O then return nil, ... end return f, ... end
local function id(...) return ... end local function tail(...) return id(...) end local function err(...) error("E") end local function H(m) return m, 2 end
local function deep(n, ...) if n == 0 then return ... end return deep(n - 1, n, ...) end
T.two = two
O = setmetatable({}, {__call = function(self, ...) return ... end, __index = function(t, k) if k == "m" then return function(self, a, ...) return ..., a end end return 41, 42 end, __add = function() return 51, 52 end, __len = function() return end})
'''+body

# --- yields: metamethods, iterators and protected calls that yield where the VM has one instruction for the whole statement
def yields():
    Y=lambda:c(['Y("{0}")','(Y("{0}"))','Y("{0}"), 9','Y("{0}") or Y("{0}2")'])
    ev=['index','newindex','call','add','sub','mul','div','mod','pow','unm','len','concat','eq','lt','le']
    def mt():
        o=[]
        for e in ev:
            if hasle if e=='le' else p(.85):
                body='rawset(t, k, (Y("newindex", k, v)))' if e=='newindex' else ('return '+Y().format(e))
                if p(.1): body=c([f'error("in {e}")',f'Y("{e}") error("after {e}")',f'return pcall(Y, "{e}")',f'return coroutine.wrap(function() return Y("{e}") end)()'])
                o.append(f'__{e} = function(t, k, v) {body} end')
        return '{'+', '.join(o)+'}'
    X=lambda:c(['X','Z','X','Z','W','(1)','("s")','T.x','T.x','l'])
    XZ=lambda:c(['X','Z','T.x'])
    op=lambda:c(['+','-','*','/','%','^','..']); cmpo=lambda:c(['<','<=','>','>=','==','~='])
    # Lua 5.2.4 negates the result of an __le that yields when the left operand has none, and reads past its registers when
    # that operand is a constant: only X and Z here, which both have it or not
    hasle=p(.85)
    def cmpx():
        o=cmpo(); return f'{XZ()} {o} {XZ()}' if '=' in o and o not in('==','~=') else f'{X()} {o} {X()}'
    def e(d=0):
        return c([lambda:f'{X()} {op()} {X()}',lambda:f'{X()}.a',lambda:f'{X()}[1]',lambda:f'{X()}[l]',lambda:f'{X()}(1, 2)',lambda:f'{X()}:m(3)',lambda:f'(-{X()})',lambda:f'#{X()}',lambda:f'({cmpx()})',lambda:f'(not {X()}.a)',
            lambda:f'Y("e", {X()} {op()} {X()})',lambda:f'({e(d+1)}) {op()} {X()}' if d<2 else 'Y()',lambda:f'{X()} .. {X()} .. {X()} .. "k"',lambda:'tostring(Y("ts"))',lambda:'(pcall(Y, 1))',lambda:'select(2, pcall(Y, 1, 2))',lambda:'{Y(1), Y(2)}'])()
    def s(d=0):
        return c([lambda:f'local v = {e()} P("v", v)',lambda:f'l = {e()} P("l", l)',lambda:f'if {e()} then P("T") else P("F") end',lambda:f'if not ({e()}) then P("T") else P("F") end',lambda:f'if {cmpx()} then P("T") else P("F") end',lambda:f'while {cmpx()} do P("w") if n > 3 then break end n = n + 1 end',
            lambda:f'repeat n = n + 1 until {cmpx()} or n > 4',lambda:f'{c(["X","Z","T","W"])}.{c("ab")} = {e()}',lambda:f'{c(["X","Z","T"])}[l] = {X()}',lambda:f'X.a, l, Z.b = {e()}, {e()}, {e()} P(l)',lambda:f'P({e()}, {e()})',lambda:f'return {e()}',lambda:f'return {e()}, {e()}',lambda:f'return f({e()})',
            lambda:f'for i, w in function(q, i) if i < {ri(1,3)} then return i + 1, Y("it", i) end end, 0, 0 do P(i, w) {s(d+1) if d<2 else ""} end' if 1 else '',lambda:f'for k, w in coroutine.wrap(function() for i = 1, 2 do coroutine.yield(i, Y and i) end end) do P(k, w) end',lambda:f'for i = 1, 3 do local z = {X()}.a fs[#fs + 1] = function() return z, i end end',
            lambda:f'P(pcall(function(...) do {s(d+1) if d<2 else "Y(1)"} end {c(["error(Y())","return Y(4), 5","error({})","Y() local x = nil + 1","return ..."])} end, 1, nil))',lambda:f'P(xpcall(function() do {s(d+1) if d<2 else "Y(1)"} end error("x") end, function(m) {c(["return m","P(m) return 1, 2","return Y","return type(m)","error(m)"])} end))',lambda:'local a, b, c = Y("m") P(a, b, c)',lambda:'P("r", Y())',
            lambda:'local t = {Y("c1"), k = Y("c2"), Y("c3")} P(t)',lambda:'table.sort({3, 2, 1}, function(a, b) return Y("sort") end)' if p(.4) else 'P(Y(), Y())',lambda:'P(("abc"):gsub("%w", function(x) return Y(x) end))' if p(.4) else 'Y()',lambda:'P(pcall(pcall, Y, "pp"))',lambda:'do local co = coroutine.wrap(function(...) P("in", ...) Y("inner") return X.a end) P(co(1)) P(pcall(co, 2)) end',
            lambda:f'P(select("#", Y()), {X()} == {X()})',lambda:f'local a <close> = 1' if 0 else 'l = l and X.a or Z.a P(l)',lambda:f'do local z = {e()} goto x{d} P("skipped") ::x{d}:: P(z) end' if 0 else 'P(load("return ...", "n", "t", X)(Y()))'])()
    n=ri(2,7); args=lambda:c([', i',', i, i + 1','',', nil',', false',', "s", i',', i > 2'])
    return f'''local l, n, T, fs = 1, 0, {{}}, {{}}
local X, Z, W
local function nm(x) if rawequal(x, X) then return "X" elseif rawequal(x, Z) then return "Z" elseif rawequal(x, W) then return "W" end return x end
local function Y(...) B() return coroutine.yield(...) end
local function f(...) return ... end
X = setmetatable({{}}, {mt()})
Z = setmetatable({{a = 1, m = function(self, x) return Y("m", x) end}}, {c(['getmetatable(X)',mt()])})
W = {c(['setmetatable({}, {__index = X, __newindex = Z, __call = function(self, ...) return X(...) end})','setmetatable({}, {__index = Z})','X','nil'])}
T.x = X
local co = coroutine.create(function(...)
P("start", ...)
'''+'\n'.join('do '+c(['','','local X, Z, T = X, Z, T ','local X, l = X, l '])+s()+' end' for _ in range(n))+f'''
return "end", l
end)
for i = 1, 25 do
  local x = table.pack(coroutine.resume(co{args()}))
  for k = 1, x.n do x[k] = nm(x[k]) end
  P(i, table.unpack(x, 1, x.n))
  if coroutine.status(co) == "dead" then break end
end
for i = 1, #fs do P(fs[i]()) end'''

# --- gotos: every loop kind nested, with closures over the locals of each round, and jumps between them
def gotos():
    lab=[0]
    def L(): lab[0]+=1; return f'L{lab[0]}'
    # goto the end of the innermost loop has a comment, for luau.py
    def block(d,vs,conts,outs,inner=None):
        o=[]
        vs=list(vs)
        for _ in range(ri(1,4 if d<3 else 2)):
            q=r.random(); x=c(['x','y','z'])
            if q<.2: o.append(f'local {x} = {c(vs)} + {ri(1,3)}'); vs.append(x)
            elif q<.42: a,b=c(vs),c(vs); o.append(f'S(function(v) if v then {a} = v end return {a}, {b} end)')
            elif q<.5: o.append(f'{c(vs)} = {c(vs)} + 1')
            elif q<.58: o.append(f'P({c(vs)}, {c(vs)})')
            elif q<.72 and conts: o.append(f'if {c(vs)} % {ri(2,4)} == {ri(0,2)} then goto {(x:=c(conts))}{" --[[c]]" if x==inner else ""} end')
            elif q<.76 and outs: o.append(f'if {c(vs)} > {ri(2,6)} then break end')
            elif q<.80: o.append(f'if {c(vs)} > {ri(5,15)} then return {c(vs)} end')
            elif d<4: o.append(loop(d+1,vs,conts,inner))
        return o,vs
    def loop(d,vs,conts,around=None):
        k=ri(0,6); l=L(); i=c('ijk'); outs=True
        if k==5: # backward goto as the loop
            o,_=block(d,vs+['n'],conts+[l+'e'],False,around)
            return f'do local n = 0 ::{l}:: B() n = n + 1 do '+'\n'.join(o)+f' end ::{l}e:: if n < {ri(2,3)} then goto {l} end end'
        if k==6:
            o,_=block(d,vs,conts+[l],False,around); return 'do '+'\n'.join(o)+f' ::{l}:: end'
        rep=k==4
        o,v2=block(d,vs+[i] if k<3 else vs+['w'] ,conts+[l],True,l if k<4 else None)
        inner='B() do '+'\n'.join(o)+f' end ::{l}::'
        after=L()
        if k==0: s=f'for {i} = 1, {ri(2,4)} do {inner} end'
        elif k==1: s=f'for _, {i} in ipairs{{4, 5, 6}} do {inner} end'
        elif k==2: s=f'for {i} in function(s, c) if c < {ri(1,3)} then return c + 1 end end, nil, 0 do {inner} end'
        elif k==3: s=f'do local w = 0 while w < {ri(2,3)} do w = w + 1 {inner} end end'
        else:
            o2=[f'local q = w * 2']+(['S(function(v) if v then q = v end return q, w end)'] if p(.6) else [])
            s=f'do local w = 0 repeat w = w + 1 {inner} '+' '.join(o2)+f' until {c(["q > 5","w >= 3 or q == 100","(function() B() return q > 3 end)()","not (q < 4)"])} end'
        return s
    b,_=block(0,['p','u'],[],False)
    more='\n'.join(loop(1,['p','u'],[]) for _ in range(ri(1,3)))
    return 'local F, u = {}, 10\nlocal function S(f) if #F < 40 then F[#F + 1] = f end end\nlocal function main(p)\n'+'do '+'\n'.join(b)+' end\n'+more+'\nreturn "end", p, u\nend\nP(pcall(main, 1)) P(pcall(main, 2))\nfor i = 1, #F do P(i, F[i]()) F[i](i * 100) end\nfor i = 1, #F do P(i, F[i]()) end P(u)'

# --- closures: variables that closures share, in frames that end in every way: one result, several, a tail call, an error, a yield
def closures():
    V='a b x y'.split(); v=lambda:c(V)
    def make():
        return c([lambda:f'local function f() {v()} = {v()} + 1 return {v()}, {v()} end',lambda:f'local f = function(n) if n then {v()} = n end return {v()} end',lambda:f'local f = keep(function() return {v()}, {v()} end)',lambda:f'local function f(n) local {v()} = n or 0 return function() {v()} = {v()} + 1 return {v()} end end keep(f(2))'])()
    def mid():
        return c([lambda:f'{v()} = {v()} * 2',lambda:f'{v()}, {v()} = {v()}, {v()}',lambda:'x, y = f()',lambda:'a = f()',lambda:f'for i = 1, {ri(1,3)} do local z = i + a keep(function() z = z + 1 return z, i end) end',lambda:f'do local {v()} = 7 keep(function() return a, b, x, y end) end',lambda:f'keep(function(n) {v()} = n or {v()} return {v()}, {v()} end)',lambda:f'P({v()}, f())',
            lambda:f'pcall(function() {v()} = {ri(20,29)} error("e") end)',lambda:f'pcall(function() local q = {v()} keep(function() q = q + 1 return q, {v()} end) {c(["error(q)","return q, q","local w = nil + q"])} end)',lambda:f'coroutine.wrap(function() local q = {v()} keep(function() q = q + 1 return q, {v()} end) coroutine.yield(q) q = 0 end)()',lambda:f'while {v()} < 9 do local w = a a = a + 5 b = b + 5 x = x + 5 y = y + 5 keep(function() w = w + 1 return w, x end) if w > 6 then break end end'])()
    def end(i,n):
        g=f'F{ri(0,i-1)}' if i else None
        o=[lambda:f'return {v()}, {v()}',lambda:f'return f, {v()}, {v()}',lambda:f'return {v()}',lambda:'return f()',lambda:f'return {v()}, f()',lambda:'return (f())',lambda:'return',lambda:'error(a)',lambda:'return ...',lambda:f'return {v()}, ...',lambda:f'return {v()}, {v()}, {v()}, {v()}']
        if g: o+=[lambda:f'return {g}({v()}, {v()})',lambda:f'return {v()}, {g}({v()}, f())',lambda:f'return ({g}({v()}))',lambda:f'return pcall({g}, {v()}, {v()})',lambda:f'local p, q = {g}({v()}, {v()}) keep(function() return p, q, a end) return q, p']*2
        return c(o)()
    n=ri(2,4); fs=[]
    for i in range(n):
        fs.append(f'local function F{i}(a, b{c(["",", ..."])}) B() a, b = num(a), num(b) local x, y = {ri(1,5)}, {ri(1,5)} {make()} {" ".join(some(mid,0,3))} {end(i,n)} end'.replace(', ...) B()',', ...) B()'))
    fs=[f if ', ...) B()' in f else f.replace('return ...','return a, b').replace(', ...',', b') for f in fs]
    use=lambda:c([lambda:f'local p, q, z = F{ri(0,n-1)}({ri(1,9)}, {ri(1,9)}, 3) P(s(p), s(q), s(z)) run()',lambda:f'P(#{{F{ri(0,n-1)}({ri(1,9)}, {ri(1,9)})}} >= 0) run()',lambda:f'P(s(F{ri(0,n-1)}({ri(1,9)}))) run()',lambda:f'F{ri(0,n-1)}({ri(1,9)}) run()',lambda:f'local p, q = pcall(F{ri(0,n-1)}, {ri(1,9)}, {ri(1,9)}, 4, 5) P(p, s(q)) run()',lambda:f'for i = 1, 2 do local p, q = F{ri(0,n-1)}(i, i) keep(function() return p, i, q end) end run()',lambda:f'local t = {{{ri(1,3)}, F{ri(0,n-1)}(1, 2)}} P(s(t[2]), s(t[3])) run()',lambda:f'if F{ri(0,n-1)}(1, 2) then run() end'])()
    return 'local K = {}\nlocal function keep(f) if #K < 25 then K[#K + 1] = f end return f end\nlocal function num(v) return type(v) == "number" and v or 1 end\nlocal function s(v) if type(v) == "function" then return s2(v()) end return v end\nfunction s2(...) return (type((...)) == "function" and "f" or (...)) end\nlocal function run() local l1, l2, l3, l4, l5, l6 = 91, 92, 93, 94, 95, 96 for i = 1, #K do P(i, K[i]()) P(K[i](i)) end end\n'+'\n'.join(fs)+'\n'+'\n'.join(f'P(pcall(function() {use()} end))' for _ in range(ri(2,5)))

# --- assign: assignments that fail halfway, and what they leave behind
def assign():
    base=lambda:c(['t','t','l','up','g','t.s','t.no','Q','n','s','t.s.s','up.s'])
    key=lambda:c(['.a','.b','[1]','[2]','[k]','[nil]','[n]','[nan]','.s.x','[t]','["a"]','[k .. "x"]'])
    rhs=lambda:c(['1','nil','k','l','t.a','t.s','up.a','two()','(two())','two()','n + 1','k + 1','t + 1','n.x','#n','#up.s','-k','k .. n','k .. "z"','two','E()','n()','t:no()','t.no.x','up.s.a','l < 1','k < t','false','{}','Q.z','not n','L("r")','...'])
    # one assignment runs its value first, before the table and the key: no value here that can fail or call
    safe=lambda:c(['1','nil','k','l','t','"v"','{}','false','s'])
    def st():
        k=ri(0,9)
        if k<2: return f'{base()}{key()} = {safe()}'
        if k<3: return f't[{c(["n","nan","k"])}] = {safe()}'
        if k<5: return ', '.join(c([lambda:base()+key(),lambda:c(['l','g','up','n'])])() for _ in range(ri(2,4)))+' = '+', '.join(some(rhs,1,4))
        if k<6: return f'local a, b, c = {", ".join(some(rhs,1,3))} P(a, b, c)'
        if k<7: return f'if {rhs()} then {base()}{key()} = {safe()} end'
        if k<8: return f'for i = {c(["nil","k","n","1","2","t.a","t","n.x","two()"])}, {c(["2","3"])} do t[i] = i if i > 3 then break end end'
        if k<9: return f'P({base()}{key()}, {rhs()})'
        return f'local x = {base()}{key()} P(x) t.s.x = x'
    # the operands as upvalues of the function or as its locals: the VM has instructions for each
    locs=lambda:c(['','local t, k, n, l = t, k, n, l ','local t, up, k, nan = t, up, k, nan ','local Q, n = Q, n '])
    sts=[st() for _ in range(ri(4,12))]
    return f'''local up, g0 = {{a = 1, s = {{a = 2}}}}, 0
local nan = 0/0
g = {{a = "g"}}
local function L(x) P("L", x) return x end local function E() error({c(['"E"','"E", 0','"E", 2','{1}','nil','t'])}) end local function two() return "p", 5 end
for round = 1, 2 do
local t = {{1, 2, a = 3, s = {{s = {{}}}}}}
local Q = setmetatable({{}}, {{__index = function(_, k) P("ix", k) return k end, __newindex = function(_, k, v) P("nx", k, v) if v == nil then error("nx" .. tostring(k)) end end}})
local l, k, n, s = {c(['1','nil','{}','"q"'])}, "a", nil, "str"
'''+'\n'.join(f'P(pcall(function(...) {locs()}{x} end, 8, 9)) P(l, n, t, up, g)' for x in sts)+'\ng = {a = "g"} up = {a = 1, s = {a = 2}}\nend'

# --- travel: tables that change while a loop goes over them, compared without the order
def travel():
    NK=['a','b','c','d','e','f','g','h']
    def init(arr): return '{'+', '.join([str(ri(1,9)) for _ in range(ri(0,6))]+([] if arr else [f'{x} = {ri(1,9)}' for x in r.sample(NK,ri(0,8))]+[f'[{x}] = {ri(1,9)}' for x in r.sample(range(20,60),ri(0,3))]))+'}'
    # each body changes only what it sees now, so any order gives the same table
    body=lambda:c(['t[k] = nil','t[k] = v + 1','if v % 2 == 0 then t[k] = nil end','if v % 2 == 0 then t[k] = nil else t[k] = v * 2 end','t[k] = nil t[k] = v t[k] = nil','rawset(t, k, nil)','local z = t[k] t[k] = nil P(z == v)','f[#f + 1] = function() return k, v end','t[k] = nil if next(t) == nil then P("empty") end','t[k] = v local q = next(t, k) t[k] = -v P(type(q) ~= "table")','t[k] = {v}','for q, w in pairs(t) do if q == k then t[q] = w + 1 end end','for q, w in next, t do if q == k then t[q] = nil break end end'])
    it=lambda:c(['pairs(t)','next, t','next, t, nil','pairs(setmetatable(t, {__index = {zz = 1}}))','pairs(setmetatable(t, {__pairs = function(x) return next, x end}))','function(s, i) return next(t, i) end','pairs(t), t'])
    ibody=lambda:c(['if n < 9 then t[#t + 1] = n end','t[k + 1] = nil','t[k] = nil','table.remove(t)','table.remove(t, 1)','table.insert(t, 1, v) if n > 8 then break end','t[k + 1] = t[k + 1] and v','k = k + 5 v = nil','t = {7, 8, 9}','for i = k, 6 do t[i] = i * k end','for i = #t, 1, -1 do t[i] = nil end','local s = #t t[s] = nil t[s] = 1'])
    o=[]
    for _ in range(ri(2,6)):
        arr=p(.4); i='ipairs(t)' if arr else it(); b=ibody() if arr else body()
        show='P(n, seen, t)' if arr else 'P(n, seen, copy(t))'
        o.append(f'do local t = {init(arr)} local n, f, seen = 0, {{}}, {{}}\nP(pcall(function() for k, v in {i} do n = n + 1 if n > 60 then break end seen[k] = v {b} end end)) {show}\nt.new = 1 t.a = nil t[{ri(1,3)}] = 2 local s, m = 0, 0 for k, v in next, t do s = s + (tonumber(v) or 0) m = m + 1 end P(s, m, #f)\nfor i = 1, #f do local a, b = f[i]() seen[a] = b == seen[a] end if #f > 0 then P(seen) end end')
    o.append(c(['P(pcall(next, {}, 1))','P(pcall(next, {1}, 2))','P(pcall(next, {a = 1}, "b"))','P(next({}))','local t = {b = 2} P(next(t)) t.b = nil P(next(t))','local t = {1, 2, 3} t[2] = nil P(next(t, 1)) P(next(t, 2))','local t = {x = 1} local k = next(t) t.x = nil P(pcall(next, t, k))']))
    return 'local function copy(t) local x = {} for k, v in next, t do x[k] = v end return x end\n'+'\n'.join(o)

# --- tails: many calls that end in a call, of every kind of callee
def tails():
    n=c([3,50,150,190,250,2000,20000]) ; m=ri(1,3)
    calls=lambda:c(['f(n - 1, a, b)','g(n - 1, b, a)','T.f(n - 1, a)','T:m(n - 1, a, b)','O(n - 1, a, b)','f(n - 1, ...)','g(n - 1, two())','f(n - 1, (two()))','(n % 2 == 0 and f or g)(n - 1, a)','select(2, 0, f)(n - 1, a, b)','T.up(n - 1, a)','h(n - 1, a, b, a)'])
    end=lambda:c(['return a, b','return ...','return','return n','error("end")','return two()','local x = nil + 1','return a.x','return #({...}), a','return O.none.x','return pcall(error, "p")','return coroutine.isyieldable'if 0 else 'return tostring(a), b','return (two())'])
    pre=lambda:c(['','','','local q = function() return a, n end','local x, y = two()','a = a','cnt = cnt + 1','if n % 7 == 0 then local z = {n} last = z end','local s = n < 0','for i = 1, 2 do a = b end','do local k = a u[1] = function() return k, n end end'])
    fn=lambda x:f'{x} = function(n, a, b, ...) {pre()} if n <= 0 then {end()} end return {calls()} end'
    wrap=c(['pcall(f, N, 1, "b", 3, 4)','pcall(g, N, nil, 2)','coroutine.wrap(f)(N, 1, 2)','coroutine.resume(coroutine.create(f), N, 1, 2, 3)','xpcall(f, function(m) return "H" .. tostring(m) end, N, 1)','pcall(function() return f(N, 5, 6) end)','pcall(function() return (f(N, 5, 6)) end)','pcall(function() local a, b, c = f(N, 5, 6) return c, b, a end)'])
    if 'wrap(f)' in wrap: wrap='pcall(function() return '+wrap+' end)'
    return f'local f, g, h, T, O, cnt, last, u, N\ncnt = 0 u = {{}} N = {n}\nlocal function two() return "t1", "t2" end\n{fn("f")}\n{fn("g")}\nh = function(n, ...) if n <= 0 then return ... end return {c(["f(n - 1, ...)","g(n - 1, ...)","h(n - 1, ...)","O(n - 1, ...)"])} end\nT = {{f = f, up = g, m = function(self, n, a, b) if n <= 0 then return self == T, a end return {c(["f(n - 1, a, b)","self:m(n - 1, b, a)","self.f(n - 1)"])} end}}\nO = setmetatable({{}}, {{__call = function(self, n, a, b) if n <= 0 then return "O", a end return {c(["f(n - 1, a, b)","h(n - 1, a, b)"])} end}})\nP({wrap}) P(cnt, last, u[1] and u[1]())\nP({wrap})'

# --- wide: a caller with more values in its registers than all the calls below it together
def wide():
    w=ri(60,215); at=c([0,w,w,ri(0,w)]); d=c([1,3,20,60,90,200])
    a=lambda i:c([f'{{{i}}}',f'{{{i}}}',f'{{{i}}}',str(i),f'"s{i}"','function() return up end','up','nil'])
    low=c(['return n','return "low", 2','collectgarbage() return n','coroutine.yield("y") return 1','error({7}, 0)','up = up + 1 return','local t = {} for i = 1, 50 do t[i] = {i} end return t[50]'])
    call=c([f'deep({d})',f'deep({d}, {{1}}, 2)',f'(deep({d}))',f'select(2, pcall(deep, {d}))',f'coroutine.wrap(function() return pcall(deep, {d}) end)()',f'setmetatable({{}}, {{__add = function() return (deep({d})) end}}) + 1'])
    v=[a(i) for i in range(w)]; v.insert(at,call); v=', '.join(v)
    use=c([f'count({v})',f'count({v})',f'#{{{v}}} > 0, count(table.unpack({{{v}}}, 1, {w}))',f'count((function(...) local x = deep({d}) return ... end)({v}))'])
    return f'local up, deep = 0\ndeep = function(n, ...) if n <= 0 then {low} end {c(["return deep(n - 1, ...)","local r = deep(n - 1, ...) return r","return (deep(n - 1))","local a, b = {n}, n local r = deep(n - 1, a) return r, a[1] + b"])} end\nlocal function count(...) local s = 0 for i = 1, select("#", ...) do local x = select(i, ...) s = s + (type(x) == "table" and (x[1] or 3) or type(x) == "function" and x() or type(x) == "number" and x or 1) end return s, select("#", ...) end\nfor i = 1, 3 do P(pcall(function() return {use} end)) end\nlocal co = coroutine.create(function() return {use} end) for i = 1, 4 do P(coroutine.resume(co)) end P(up)'

# --- moves: table.move, insert, remove and pop on lists without holes: whole numbers, fractions, both, with strings, with metamethods
def moves():
    V=os.environ.get('LUA_VERSION')=='5.5'; n=c([0,1,2,3,4,5,8,16,17,33,100])
    val=lambda:c([str(ri(-9,9)),str(ri(1,2**31)),'0.5','2^40','-0.0','1e300']+(['math.maxinteger','7 // 2','3.0'] if V else []) if p(.93) else ['"s"','true','{}','false'])
    make=lambda:c([f'{{}}',f'{{{j(val,1,6)}}}',f'fill({n}, function(i) return i end)',f'fill({n}, function(i) return i / 2 end)',f'fill({n}, function(i) return i % 5 == 3 and "x" .. i or i end)',f'fill({n}, function(i) return i * 1.0 end)'])
    t=lambda:c(['a','a','b']); pos=lambda x:c([f'#{x}',f'#{x} + 1','1',f'(#{x} + 2) // 2' if V else f'math.floor((#{x} + 2) / 2)',f'math.min(3, #{x} + 1)'])
    def move():
        x,y=t(),t(); f,e=c([('1',f'#{x}'),('1',f'#{x}'),('2',f'#{x}'),('1',f'math.min(#{x}, 3)'),('1','0'),(f'#{x}',f'#{x}'),('1',f'#{x} - 1')])
        to=c(['1',f'#{y} + 1','2','3',f'#{y}'])
        # a list without a hole stays one: the place is at most one after the end
        return f'if #{x} > 1 then local at = math.max(1, math.min({to}, #{y} + 1)) P(pcall(table.move, {x}, {f}, {e}, at{", "+y if x!=y or p(.3) else ""})) end'
    op=lambda:c([lambda:f'table.insert({(x:=t())}, {val()})',lambda:f'table.insert({(x:=t())}, {pos(x)}, {val()})',lambda:f'P(table.remove({t()}))',lambda:f'{(x:=t())} = {x} if #{x} > 0 then P(table.remove({x}, math.min({pos(x)}, #{x}))) end',
        lambda:f'do local x = {t()} local n = #x P(x[n]) x[n] = nil end',lambda:f'do local x = {t()} x[#x + 1] = {val()} end',lambda:f'for i = #{(x:=t())}, {c(["1","2","4"])}, -1 do s = s .. tostring({x}[i]):sub(1, 3) {x}[i] = nil end P(s)',lambda:f'for i = 1, {ri(1,40)} do table.insert({t()}, i) end',
        move if V else (lambda:f'P(#{t()})'),move if V else (lambda:f'P(select("#", table.unpack({t()})))'),lambda:f'if #{(x:=t())} > 0 then {x}[{c(["1","#"+x])}] = {val()} end',lambda:f'pcall(table.sort, {t()}, function(x, y) return tostring(x) < tostring(y) end)',lambda:f'{t()} = {make()}',lambda:f'P(pcall(table.concat, {t()}, ","))',
        lambda:f'do local x, n = {t()}, 0 for i, v in ipairs(x) do n = i if i > 2 then break end end P(n) end',lambda:f'do local x = {t()} x.k = 1 x.k = nil P(next(x) == nil, #x) end',lambda:f'setmetatable({t()}, {c(["nil","{__index = function(x, k) return nil end}","{__newindex = function(x, k, v) rawset(x, k, v) end}"]+(["{__len = function(x) return rawlen(x) end}"]))})',
        lambda:f'do local x = {t()} for k in pairs(x) do x[k] = nil end P(#x, next(x)) {c(["x[1] = 5","table.insert(x, 0.5)","x[1] = {}",""])} P(#x) end'])()
    return f'local function fill(n, f) local t = {{}} for i = 1, n do t[i] = f(i) end return t end\nlocal function show(t) local o = {{}} for i = 1, #t do o[i] = type(t[i]) == "table" and "T" or tostring(t[i]) end return #t, table.concat(o, " ", 1, math.min(#o, 40)) end\nlocal a, b, s = {make()}, {make()}, ""\n'+'\n'.join(f'{op()} P(show(a)) P(show(b))' for _ in range(ri(8,25)))

# --- weak: objects that refer to each other, some through weak tables, and what is left after a collection
def weak():
    n=ri(4,14); m=ri(1,4); o=lambda:f'O[{ri(1,n)}]'; modes=[c(['k','v','kv','k','v']) for _ in range(m)]
    link=lambda:c([lambda:f'{o()}.a = {o()}',lambda:f'{o()}.b = {o()}',lambda:f'{o()}[{o()}] = {o()}',lambda:f'do local x, y = {o()}, {o()} x.f = function() return y end end',lambda:f'setmetatable({o()}, {{of = {o()}}})',lambda:f'{o()}.a = nil',
        lambda:f'do local y = {o()} local co = coroutine.create(function() coroutine.yield() return y end) coroutine.resume(co) {o()}.co = co end'])()
    entry=lambda:c([lambda:f'W[{ri(1,m)}][{o()}] = {o()}',lambda:f'W[{ri(1,m)}][{o()}] = {o()}',lambda:f'W[{ri(1,m)}][{ri(1,9)}] = {o()}',lambda:f'W[{ri(1,m)}][{o()}] = {c(["1","true",chr(34)+"s"+chr(34)])}',lambda:f'do local x = {o()} W[{ri(1,m)}][x] = x end',lambda:f'do local x = {o()} W[{ri(1,m)}][x] = {{x}} end',lambda:f'do local x = {o()} W[{ri(1,m)}][x] = {{to = {o()}}} end',lambda:f'W[{ri(1,m)}][{ri(1,9)}] = nil'])()
    body=[c([link,link,entry,entry])() for _ in range(ri(5,30))]; k=max(1,len(body)//2)
    drop=lambda:' '.join(f'O[{i}] = nil' for i in r.sample(range(1,n+1),ri(1,n)))
    # what a register or the stack still holds is not the script's: other calls go over it
    return f'local O, W = {{}}, {{}}\nlocal function over(n, ...) local a, b, c, d, e, f, g, h, i, j, k, l = n, n, n, n, n, n, n, n, n, n, n, n if n > 0 then return over(n - 1, a, b, c, d, e) + 1 end return 0 end\nlocal function name(x) if type(x) == "table" then return x.n or x[1] and "{{" .. tostring(x[1].n) .. "}}" or x.to and "to" .. tostring(x.to.n) or "?" end return tostring(x) end\nlocal function show() for i = 1, {m} do local o = {{}} for k, v in pairs(W[i]) do o[#o + 1] = tostring(name(k)) .. "=" .. tostring(name(v)) end table.sort(o) P(i, table.concat(o, " ")) end end\nlocal function make() for i = 1, {n} do O[i] = {{n = "o" .. i}} end '+' '.join(f'W[{i+1}] = setmetatable({{}}, {{__mode = "{x}"}})' for i,x in enumerate(modes))+f' end\nlocal function first() {" ".join(body[:k])} end\nlocal function second() {" ".join(body[k:])} end\nlocal function drop1() {drop()} end\nlocal function drop2() {drop()} end\nmake() first() drop1() over(40) collectgarbage() over(40) collectgarbage() show() over(40)\nfor i = 1, {n} do O[i] = O[i] or {{n = "new" .. i}} end second() over(40) drop2() over(40) collectgarbage() over(40) collectgarbage() show()'

# --- numbers: arithmetic and comparisons at the limits, with each operand a local, a constant, an upvalue or a field
def numbers():
    V=['0','-0','1','-1','0.1','0.5','1.5','2','3','-3','1e15','2^53','2^53 + 1','-2^53','2^31','2^32','2^63','1e308','-1e308','5e-324','1/0','-1/0','0/0','1e-300','4503599627370497.5','9007199254740993','123456789012345678901234567890','0x7fffffffffffffff','0xffffffffffffffffff','"10"','"0x10"','" 5 "','"1e2"','"nan"','"inf"','""','"5x"']
    v=lambda:c(V if p(.8) else ['nil','true','{}'])
    op=lambda:c(['+','-','*','/','%','^']); cp=lambda:c(['<','<=','>','>=','==','~='])
    lit=lambda:c(['0','1','2','3','-1','0.5','2^53','1e308','(0/0)','(1/0)','(-1/0)','-0','1e-300','3.7','-3.7'])
    x=lambda:c(['a','b','a','b','u','t.a','t[1]','a','b',lit()])
    o=[]
    for _ in range(ri(6,14)):
        o.append(c([lambda:f'local r = {x()} {op()} {x()} return S(r)',lambda:f'a = {x()} {op()} {x()} return S(a)',lambda:f'return S({x()} {op()} {x()} {op()} {x()})',lambda:f'if {x()} {cp()} {x()} then return "T" end return "F"',lambda:f'if not ({x()} {cp()} {x()}) then return "T" end return "F"',
            lambda:f'local n = 0 while {x()} {cp()} {x()} do n = n + 1 a = a + 1 if n > 5 then break end end return n, S(a)',lambda:f'if {x()} {cp()} {x()} {c(["and","or"])} {x()} {cp()} {x()} then return 1 else return 0 end',lambda:f'return {x()} {cp()} {x()}, not ({x()} {cp()} {x()})',lambda:f'local r = -{x()} return S(r), S(- -{x()})',
            lambda:f't[a] = 1 return t[b], t[{x()}], S(next({{[b] = 1}}))',lambda:f't.a = {x()} {op()} {x()} return S(t.a)',lambda:f'a = a {op()} {lit()} b = {lit()} {op()} b return S(a), S(b)',lambda:f'u = u {op()} a return S(u)',lambda:f'local r = ({x()} {op()} {x()}) return S(r)',lambda:f'return S(math.floor({x()})), S(math.fmod({x()}, 3))',
            lambda:f'return S(math.max({x()}, {x()})), S(math.min({x()}, {x()}))',lambda:f'return {x()} == a and "same" or "other"',lambda:f'return S(tonumber({x()})), S(tostring({x()}) + 0)',lambda:f'local s = 0 for i = 1, 4 do s = s {op()} a {op()} i end return S(s)'])())
    return 'local function S(r) if type(r) ~= "number" then return r end if r == 0 then return 1 / r > 0 and "+0" or "-0" end return r end\n'+f'local vals = {{{", ".join("{"+v()+", "+v()+"}" for _ in range(ri(2,5)))}}}\nfor _, q in ipairs(vals) do\n'+'\n'.join(f'P(pcall(function() local a, b = q[1], q[2] local t, u = {{q[2], a = q[1]}}, b local f = function() return u end {z} end))' for z in o)+'\nend'

# --- errors: the text and the position of every runtime error, with the operand from every kind of place
def errors():
    bad=lambda:c(['nil','true','{}','"s"','f0','1'])
    src=lambda:c(['l','u','g','t.x','t.y.z','t[1]','t["k k"]','t[l]','(l)','(u)','t.x.y','f0()','(f0())','...','l.x','u.x','g.x','_G.g','t.s','("s")','"s"','nil','t:x()','t:m()','{}','t.m','-l','l .. ""','{} .. "x"','-u','#t.x','1'])
    a=src
    def st():
        return c([lambda:f'return {a()} {c(["+","-","*","/","%","^"])} {a()}',lambda:f'return {a()} .. {a()}',lambda:f'return {a()} .. {a()} .. {a()}',lambda:f'return {a()} {c(["<","<=",">",">="])} {a()}',lambda:f'if {a()} {c(["<","<=",">",">="])} {a()} then return 1 end',lambda:f'local x = {a()} {c(["+","-","*"])} {a()} return x',lambda:f'return -{a()}',lambda:f'return #{a()}',
            lambda:f'local x = {a()} x()',lambda:f'{c(["l","u","g","t.x","t.y","t:x","t:zz","t.y:q","l:x","t[1]","_G.g"])}()',lambda:f'return {c(["l","u","g","t.x","t.y","t:x","t:zz","t.y:q","l.x","t[l]","t[1]"])}(1, {a()})',lambda:f'local x = {a()} return x.y',lambda:f'{c(["l","u","g","t.x","t.y","t.y.z","t[1]"])}.q = {a()}',lambda:f'{c(["l","u","g","t.x","t.y","t.y.z"])}[{a()}] = 1',
            lambda:f't[{a()}] = 1',lambda:f'local x = t[{a()}].z',lambda:f'for i = {a()}, 3 do break end',lambda:f'for i = 1, {a()} do break end',lambda:f'for i = 1, 2, {a()} do break end',lambda:f'for x in (function(f) return type(f) ~= "table" and f or nil end)({a()}) do break end',lambda:f'return {{[{a()}] = 1}}',lambda:f'error({a()}, {c(["0","1","2","3"])})',lambda:f'error({a()})',lambda:f'assert({a()}, "m")',lambda:f'return t2 + {a()}',lambda:f'return t2.x, t2 .. {a()}',
            lambda:f'string.rep({a()}, {c(["1","-1",a()])})',lambda:f'return ("x"):rep({a()})',lambda:f'return ("x"):bad()',lambda:f'return ipairs({a()})',lambda:f'setmetatable({a()}, ({a()}))',lambda:f'return math.floor({a()})',lambda:f'return table.concat({{{a()}, {a()}}})',lambda:f'local q <const> = 1' if 0 else f'return tostring({a()}):upper()',lambda:f'while {a()} do {a() if 0 else "local z = "+a()} break end',lambda:f'return l and {a()} .. {a()}',lambda:f'local x x = l.x or u.y',lambda:f'return (l or {{}}).x.y'])()
    nest=lambda s:c([lambda:s,lambda:s,lambda:f'do\n{s} end',lambda:f'local function in1(l, ...)\n{s}\nend in1(l)',lambda:f'local function in1(l, ...)\n{s}\nend return (in1(l))',lambda:f'return ((function(...)\n{s} end)(...))',lambda:f'return select(1, (function(...) {s} end)())',lambda:f'local ok, e = pcall(function(...) {s} end) error(e, {c(["0","1","2"])})',lambda:f'for i = 1, 1 do\n{s} end',lambda:f'return coroutine.wrap(function(...) {s} end)()',lambda:f'table.sort({{1, 2}}, function(...) {s} end)',lambda:f'return ("x"):gsub(".", function(...) {s} end)',lambda:f'return t3.x',lambda:f'return xpcall(function(...) {s} end, function(m) return m, 1 end)',lambda:f'return t2 < t2'])()
    ss=[st() for _ in range(ri(5,12))]
    return f'''local u, f0 = {bad()}, function() end
g = {bad()}
local t = {{{bad()}, x = {bad()}, y = {{z = {bad()}}}, s = "str", m = function() return end, ["k k"] = {bad()}}}
local t2 = setmetatable({{}}, {{__add = {c(['5','function(a, b) return a.x.y end','f0','{}'])}, __index = {c(['5','function(t, k) error(k) end','u','"s"','function(t, k) error(k, 2) end'])}, __concat = function(a, b) error({{}}) end, __lt = {c(([] if os.environ.get('BROKEN') else ['1'])+['function() return nil + 1 end','nil'])}}})
local t3 = setmetatable({{}}, {{__index = function(t, k)
return t2 .. k end}})
'''+'\n'.join(f'P(pcall(function(...) local l = {bad()} {c(["","local t, u = t, u","local g, t2 = g, t2"])}\n{nest(x)} end, {bad()}))' for x in ss)
# --- logic: 'and', 'or' and 'not' over every operand that a jump can be fused with, up to chains longer than the compiler follows
def logic():
    def leaf():
        return c([lambda:c('abcd'),lambda:c('abcd'),lambda:c(['nil','false','true','1','0','""']),lambda:'t.'+c('xyz'),lambda:f't[{ri(1,3)}]',lambda:'t[k]',lambda:'u',lambda:'u.x',lambda:f'L({ri(1,9)}, {c(["a","b","nil","1","false"])})',lambda:'N()',lambda:'(two())',lambda:'two()',lambda:'...',lambda:'(...)',lambda:'o.x',lambda:'o:m()',lambda:'#t',lambda:'-n',lambda:'(n + 1)',lambda:'(function() end)()'])()
    def cmp():
        num=lambda:c(['n','m','1','2','(n + 1)','#t','t.n','un']); any_=lambda:c([leaf,num])()
        return f'{num()} {c(["<","<=",">",">="])} {num()}' if p(.5) else f'{any_()} {c(["==","~="])} {any_()}'
    def e(d):
        if d<=0: return c([leaf,leaf,cmp])()
        k=r.random()
        if k<.75: return f'{sub(d-1)} {c(["and","or"])} {sub(d-1)}'
        if k<.92: return f'not {sub(d-1,True)}'
        return cmp()
    def sub(d,par=False):
        x=e(d); return f'({x})' if par or p(.6) else x
    def expr():
        if p(.08):
            n=c([15,16,17,31,32,33,34,70]); q=c([' and ',' or ',None]); return ''.join(c([leaf,cmp])()+((q or c([' and ',' or '])) if i<n-1 else '') for i in range(n))
        return e(ri(1,4))
    def st():
        x=expr
        return c([lambda:f'if {x()} then P("T") else P("F") end',lambda:f'if {x()} then P(1) elseif {x()} then P(2) elseif {x()} then P(3) end',lambda:f'local v = {x()} P(v)',lambda:f'a = {x()} P(a)',lambda:f'u = {x()} P(u) u = nil',lambda:f't.x = {x()} P(t.x)',lambda:f'return {x()}',lambda:f'return ({x()})',lambda:f'return {x()}, {x()}',lambda:f'P({x()}, {x()})',lambda:f'local v = {{{x()}, k = L(0, {x()}), {x()}}} P(v)',
            lambda:f'local i = 0 while {x()} do i = i + 1 if i > 2 then break end n = n + 1 end P(i, n)',lambda:f'local i = 0 repeat i = i + 1 local z = {x()} until z or i > 2 or {x()} P(i)',lambda:f'local v, w = {x()}, {x()} P(v, w)',lambda:f'P(({x()}) == ({x()}))',lambda:f'local v = {leaf()} v = v and {x()} or v P(v)',lambda:f'if not ({x()}) then a = b else b = a end P(a, b)',lambda:f'for i = 1, 2 do if {x()} then goto z end P(i) ::z:: end'])()
    v=lambda:c(['nil','false','true','0','1','""','"s"','{}'])
    body='\n'.join(f'P(pcall(function(...) local a, b, c, d, n, m, k = a, b, c, d, n, m, k {st()} end{c([""," , 1",", nil, 2",", false"])}))' if p(.7) else f'P(pcall(function(...) {st()} end, {v()}))' for _ in range(ri(5,12)))
    return f'''local function L(i, v) P("L", i) return v end local function N() end local function two() return {v()}, {v()} end
local un = {ri(0,3)} local u
local o = setmetatable({{}}, {{__index = function(t, k) P("ix", k) if k == "m" then return function() return {v()}, 2 end end return {v()} end, __eq = function() P("eq") return true end}})
for round = 1, 2 do
local a, b, c, d, n, m, k = {v()}, {v()}, {v()}, {v()}, {ri(0,3)}, {ri(0,3)}, {c(['1','"x"','2'])}
local t = {{{v()}, {v()}, x = {v()}, y = {v()}, n = {ri(0,3)}}}
{body}
end'''

# --- big: code at the limits of a function, a constructor, a call and a chain
def big():
    near=lambda *a:max(0,c(a)+ri(-2,2))
    def table_():
        n=near(8,250,1000,4095,4096,8191,8200) if p(.5) else near(5,63,64,128)
        k=c([0,0,near(3,64,1000,4095,4100)]); items=[str(i) if i%7 else c(['nil','false','"s"']) if p(.05) else str(-i) for i in range(1,n+1)]+[f'k{i} = {i}' for i in range(k)]
        if p(.4): r.shuffle(items)
        # after a last value come no names: Lua cuts '...' to one value then (lua-differences.md)
        items.append(c(['nil','1','...','f(1, 2, 3)','table.unpack({1, 2, 3}, 1, 40)','z9 = 1']))
        return f'local t = {{{", ".join(items)}}} local s, q = 0, 0 for k, v in next, t do q = q + 1 s = s + (tonumber(v) or 1) end P(q, s, t[1], t[{max(1,n-1)}], t[{n}], t.k0, t.k{max(0,k-1)}) t[{n} + 1] = "end" P(t[{n} + 1]) t.k0 = nil P(t.k0, t.k1)'
    def locals_():
        n=near(10,100,190); names=[f'v{i}' for i in range(n)]
        x=lambda:c(names or ['s']); up=r.sample(names,min(len(names),ri(1,50)))
        return f'local function g({", ".join(names[:min(n,ri(0,120))])}) {" ".join(f"local {v} = {i} + 0.5" for i,v in enumerate(names) if i%2)} {" ".join(f"local {v} = {i}" for i,v in enumerate(names) if i%2==0)} {" ".join(f"{x()} = {x()} + {x()}" for _ in range(20) if n)} local h = function() {" ".join(f"{v} = {v} + 1" for v in up)} return {" + ".join(up) or 0} end P(h(), h()) return {", ".join(names[:min(n,120)]) or 0} end P(select("#", g(1, 2, 3)), select({ri(1,5)}, g(4, 5, 6)))'.replace('P(select("#"','local w = table.pack(g(1, 2, 3)) local s = 0 for i = 1, w.n do s = s + w[i] end P(w.n, s, select("#"').split(', select({')[0].rstrip()+')'
    def args_():
        n=near(10,63,64,65,200,235); a=', '.join(str(i) for i in range(n)) or '0'
        return f'local function g(a, b, ...) local x, y = ... return select("#", ...), a, b, x, y, (select(-1, 0, ...)) end P(g({a})) P(g({a}, f(1, 2))) P(pcall(g, {a})) P(select("#", f({a}))) local a1, a2, a3 = f({a}) P(a1, a2, a3) P(math.max({a}))'
    def chain():
        n=near(10,40,120); v=lambda i:f'x == {i}'
        return f'local function g(x) if {" elseif ".join(f"{v(i)} then return {i} * 2" for i in range(n+1))} else return "none" end end P(g(0), g({n}), g({n//2}), g({n+5}), g("s"))'
    def concat():
        n=near(10,100,150); return f'local a, b = "a", 1 local s = {" .. ".join(c(["a","b",chr(34)+"x"+chr(34)]) for _ in range(n+1))} P(#s, s:sub(1, 20), s:sub(-20)) local z = {" + ".join(c(["b","1","2","b * 2"]) for _ in range(n+1))} P(z)'
    def nest():
        n=near(5,20,40); return f'local x = 0 local f0 = function() {"".join(f"local y{i} = x + {i} return (function() x = x + 1 " for i in range(n))} return x, y0, y{n-1}, y{n//2} {"end)() " * n} end P(f0()) P(f0())' if n else 'P(0)'
    def many():
        n=near(100,300,600); return 'local t = {} '+' '.join(f't.f{i} = "c{i}" .. {i}.25' for i in range(n))+f' local q = 0 for k, v in next, t do q = q + #v end P(q, t.f0, t.f{max(0,n-1)})'
    def stmts():
        n=near(20,150); return 'local a, b, c = 1, 2, 3 for i = 1, 3 do '+' '.join(c(['a = b','a, b = b, c','c = a + 1','if a == b then c = 0 end','b = c * 2 % 1000','a = not a and 1 or a','do local a = 7 b = a end']) for _ in range(n))+' end P(a, b, c)'
    ks=[table_,table_,locals_,args_,chain,concat,nest,many,stmts]
    return 'local function f(...) return ... end\n'+'\n'.join(f'P(pcall(function(...) {c(ks)()} end, 7, nil, 8))' for _ in range(ri(1,3)))

# --- varargs: '...' is read where the caller put it, so what runs between two uses must not touch those slots
def varargs():
    count=lambda:c([0,1,1,2,2,3,4,5]+([30,31,32,33,63,64,65,249,250,251,300] if p(.25) else []))
    value=lambda:c(['1','2','nil','false','"s"','"10"','"a,b"','T','-3','0.5','none()','two()','(two())'])
    def lst(n):
        if n>5: return f'table.unpack(big, {ri(1,3)}, {n})'
        return ', '.join(value() for _ in range(n))
    sel=lambda:c(['1','2','2','3','4','-1','-2','-3','"#"','"#"','#T','"2"','1.9','-1.5','2^31','-2^31','n','n + 1','-n','0','nil','31','64','250','select("#", ...)','(...)','{}'])
    stir=lambda:c(['Y("y")','grow(60)','grow(500)','pcall(error, "e")','pcall(grow, 700, 1)','tail(1, 2, 3)','("abc"):gsub("%w", function(x) Y(x) end)','table.sort({3, 1, 2}, function(a, b) grow(9) return a < b end)','P(#M, M.x)','pcall(string.rep)','(function(...) local a, b, c = ... Y(a) return ... end)(...)','M(...)','coroutine.wrap(function(...) coroutine.yield(...) end)(...)','for _ in pairs({1, 2}) do Y("p") end','do local a, b, c, d, e = 1, 2, 3, 4, 5 end'])
    def many(d=0):
        "gives any number of values"
        if d>2: return '...'
        return c([lambda:'...']*4+[lambda:f'select({sel()}, ...)']*5+[lambda:f'select({ri(1,3)}, {many(d+1)})',lambda:f'id({args(d+1)})',lambda:f'tail({args(d+1)})',lambda:f'self:m({args(d+1)})',lambda:f'M({args(d+1)})',lambda:f'table.unpack({{{args(d+1)}}})',lambda:f'table.unpack({{{args(d+1)}}}, 1, n)',
            lambda:f'pcall({c(["id","tail","M","err","select","Yid"])}, {args(d+1)})',lambda:f'(function(...) {c(["",stir()+" "])}return {args(d+1)} end)({args(d+1)})',lambda:f'(function(a, b, ...) return {args(d+1)}, a, ... end)({args(d+1)})',lambda:f'coroutine.wrap(function(...) return {args(d+1)} end)({args(d+1)})',lambda:f'Yid({args(d+1)})',lambda:'("k=v"):find("(%w)=(%w)")',lambda:f'str({many(d+1)})',lambda:f'("abc"):byte({many(d+1)})'])()
    def one(d=0):
        return c([lambda:f'({many(d+1)})',lambda:f'select("#", {many(d+1)})',lambda:f'#{{{many(d+1)}}}' if 0 else '#{x = 1}',lambda:value().replace('none()','1'),lambda:'n',lambda:f'(select({sel()}, ...))',lambda:'(...)',lambda:f'type((...))',lambda:f'tostring((...))'])()
    def args(d=0): return ', '.join([one(d) for _ in range(c([0,0,0,1,1,2]))]+[many(d)])
    def string_():
        x=lambda:c(['...','select(2, ...)','(...)','"Ab1"','12','nil','T','1.5','-1','2','"3"','"x"','n','{}'])
        a=', '.join(x() for _ in range(ri(0,4)))
        f=c(['upper','lower','len','rep','byte','sub','reverse','format','find','match']) # not char: numbers above 255 are characters here (lua-differences.md)
        if f=='rep': return f'P(pcall(string.rep, {x()}, {c(["2","3","-1","0","1.9",chr(34)+"2"+chr(34),"nil","T","(...)"])}{c([""," , "+x()])}))'
        return c([f'P(pcall(string.{f}, {a}))',f'P(("aBc"):{f}({a}))',f'local s = string.{f}({a}) P(s)',f'local a, b, d = ("aBc"):{f}({a}) P(a, b, d)'])
    def st(d=0):
        u=lambda:f'st{ri(0,99)}'
        return c([lambda:f'P({args()})']*3+[lambda:stir(),lambda:stir(),lambda:f'local a, b = {many()} P(a, b)',lambda:f'local a, b, c, d = ... {stir()} P(d, c, b, a)',lambda:f'local a, b = ... local function g() a = b return a, b end b = 5 P(g()) P(...)',lambda:f'local a, a, b = {args()} P(a, b)',
            lambda:f'local t = {{{many()}}} P(t[1], t[2], t[n], select("#", ...))',lambda:f'local t = {{{args()}}} t[1] = "w" P(t[1], t[2], ...)',lambda:f'local t = {{x = {one()}, {args()}}} P(t.x, t[1], t[2], t[3])',lambda:f'local t = {{{many()}}} for k in pairs(t) do t[k] = nil end t[2] = 1 t[1] = 2 P(#t, t[1], t[2], t[3], next(t, nil) ~= nil)',lambda:f'local t = table.pack({args()}) P(t.n, t[1], t[t.n])',
            lambda:f'for i = 1, {c(["n","n + 1","3"])} do {c(["",stir()+" "])}{c(["local v = select(i, ...)","local v, w = select(i, ...)","local v = (select(i, ...))","local v = select(-i, ...)"])} if i < 6 then P(i, v) end end',lambda:f'for i, v in ipairs({{{many()}}}) do if i < 5 then {stir()} P(i, v) end end',lambda:f'local s = 0 for i = 1, n do s = s + (tonumber((select(i, ...))) or 0) end P(s)',
            lambda:f'P(pcall(function(...) {st(d+1)} {stir()} return {args()} end, {args()}))' if d<2 else 'P(...)',lambda:f'if select("#", ...) > {ri(0,3)} then {st(d+1) if d<2 else "P(1)"} end',lambda:f'g1, T.v, g2 = {args()} P(g1, T.v, g2) T.v = nil',lambda:f'local x x, n = {many()} P(x, n) n = select("#", ...)',lambda:f'P({one()} == {one()}, {one()} and {one()})',lambda:f'P(tostring({one()}) .. "x")',lambda:string_(),lambda:string_(),lambda:string_(),
            lambda:f'local co = coroutine.create(function(...) local a = coroutine.yield({args()}) {stir()} P(a, ...) coroutine.yield(select(2, ...)) return ... end) P(coroutine.resume(co, {args()})) {stir()} P(coroutine.resume(co, {args()})) P(coroutine.resume(co)) P(coroutine.resume(co))',lambda:f'P(xpcall(function(...) {stir()} error((select(1, ...))) end, function(m) return m, 1 end, {args()}))',lambda:f'''M[{c(['1','"k"','T','n'])}] = {one()} P(M.x)''',lambda:f'P({c(["select","id"])}({sel()}))',lambda:f'local select = function(...) return "mine", ... end P(select({sel()}, ...))',lambda:f'for i, v in id({c(["ipairs","next"])}, {{...}}, {c(["0","nil"])}) do if i ~= nil then P(i, v) end break end'])()
    def fn(i):
        params=c(['...','...','a, ...','a, b, ...','self, ...'])
        return f'local function f{i}({params}) local n = select("#", ...) {" ".join(st() for _ in range(ri(1,4)))} '+c([lambda:f'return {many()}',lambda:f'return {args()}',lambda:f'return ({many()})',lambda:f'if n > {ri(0,4)} then return {f"f{i-1}" if i else "id"}({args()}) end return ...',lambda:'return ...',lambda:''])()+' end'
    k=ri(1,3); uses=[]
    for i in range(k):
        for _ in range(ri(1,2)):
            a=lst(count()); call=c([f'f{i}, {a}' if a else f'f{i}'])
            uses.append(c([f'P(pcall({call}))',f'P(pcall({call}))',f'P(drive({call}))',f'P(pcall(function() local a, b, c = f{i}({a}) P(c, b, a) return f{i}({a}) end))'])) 
    return '''local big = {} for i = 1, 310 do big[i] = i end local T, S, n, g1, g2 = {1, 2}, select, 3
local function Y(...) if coroutine.running() and select(2, coroutine.running()) == false and DRIVEN then coroutine.yield(DRIVEN) end return ... end
local function none() end local function two() return "p", "q" end local function id(...) return ... end local function tail(...) return id(...) end local function err(...) error((...), 0) end
local function Yid(...) Y() return ... end local function str(...) return ("x"):rep(3), ... end
local function grow(d, e) if d == 0 then if e then error("deep", 0) end return 0 end local a, b, c = d, d, d return 1 + grow(d - 1, e) end
local M = setmetatable({}, {__call = function(self, ...) return Yid(...) end, __index = function(t, k) return Yid(k, 2) end, __newindex = function(t, ...) P("set", ...) end, __len = function(...) return select("#", ...) end})
local self = {m = function(s, ...) return select(1, ...) end}
local function drive(f, ...) DRIVEN = {} local co = coroutine.create(f) local r = table.pack(coroutine.resume(co, ...)) while r[1] and r[2] == DRIVEN and coroutine.status(co) ~= "dead" do r = table.pack(coroutine.resume(co, 1, 2, 3)) end DRIVEN = nil return table.unpack(r, 1, r.n) end
'''+'\n'.join(fn(i) for i in range(k))+'\n'+'\n'.join(uses)

# --- lists: what is computed after the first values of a list are there: constructors, arguments, returns and assignments that
# end in ... or a call, loops over an iterator of any kind. Operands are locals, so a value waits in a register. No length of a
# table that can have holes, no nil as a key of a constructor (lua-differences.md: the error can be another), and no fraction that .NET writes with more digits
def lists():
    V=os.environ.get('LUA_VERSION')=='5.5'; L=['a','b','d','e','t','s']; n=lambda:c(['1','2','3','9','a','b']); k=lambda:c(['a','b','s','d','e'])
    def one(d=0):
        "one value"
        if d>2: return c(L+['1','"x"','nil','true'])
        o=lambda:one(d+1); m=lambda:num(d+1)
        return c([lambda:c(L),lambda:c(['1','6','"x"','nil','false']),lambda:f'{m()} == {m()}',lambda:f'{o()} ~= {o()}',lambda:f'({m()} {c(["<","<=",">",">="])} {m()})',lambda:f'not {o()}',m,m,lambda:f'({o()} and {o()})',lambda:f'({o()} or {o()})',lambda:f'({many(d+1)})',
            lambda:f't[{k()}]',lambda:'t.x',lambda:'up',lambda:'gl',lambda:f's .. {m()}',lambda:f'id({o()})',lambda:table(d+1),lambda:f'(function(...) return {many(d+1)} end)({o()}, {many(d+1)})',lambda:f'"n" .. {m()} .. s'])()
    def num(d=0):
        if d>2: return n()
        m=lambda:num(d+1)
        return c([n,n,lambda:f'({m()} {c("+-*")} {m()})',lambda:f'({m()} + {m()}) * f({m()})',lambda:f'f({m()})',lambda:f'-{n()}',lambda:'#l',lambda:f'#{{{m()}, {m()}}}',lambda:'#s',lambda:f'{n()} % 4',lambda:f'O:g({m()})',lambda:'t[1]',lambda:f'({m()} / 2)',lambda:f'({c([n(),m()])} {c(["% 7","^ 2","/ 4","- a","- 2"])})',lambda:f'({ri(1,9)} {c("+-*%^")} {n()})',lambda:f't[{many(d+1)}]']+([lambda:f'({m()} {c(["//","&","|","~","<<",">>"])} {n()})',lambda:f'({n()} // {ri(1,3)})',lambda:f'~{n()}'] if V else []))()
    def many(d=0):
        "any number of values"
        if d>2: return c(['...','two()','none()'])
        o=lambda:one(d+1)
        return c([lambda:'...',lambda:'...',lambda:f'id({args(d+1)})',lambda:f'O:m({args(d+1)})',lambda:f't.id({args(d+1)})',lambda:'two()',lambda:'none()',lambda:f'select(2, {args(d+1)})',lambda:f'pcall(id, {args(d+1)})',lambda:f'tail({args(d+1)})',lambda:f'O({args(d+1)})',lambda:f'table.unpack({table(d+1)}, 1, {ri(0,4)})',lambda:f'coroutine.wrap(id)({args(d+1)})']+([lambda:f'(function(...tt) local x = {one(d+1)} {c(["","tt[1] = x","tt.n = 2","local h = tt","P(tt.n, tt[2])"])} return {c(["tt[1], tt.n","...","x, ...","#tt, tt[2], ...","tt"])} end)({args(d+1)})'] if V else []))()
    def args(d=0): return ', '.join([one(d) for _ in range(c([0,1,1,2,3]))]+[many(d) if p(.8) else one(d)])
    def table(d=0):
        f=[c([lambda:one(d),lambda:one(d),lambda:f'[{c([num(d+1),"s","d","id(s)","s .. 1","true"])} or 0] = {one(d)}' if p(.3) else f'[{k()} or 0] = {one(d)}',lambda:f'x = {one(d)}',lambda:f'[{one(d+1)} or 1] = {ri(1,9)}'])() for _ in range(c([0,1,2,3,3,4]))]
        return '{'+c([', ','; '] if d>1 else [', ']).join(f+([many(d)] if p(.75) else []))+'}'
    def vs(m): return ', '.join(r.sample(L,m))
    def bare():
        "a loop whose body neither begins nor ends with a call, as most loops of real scripts"
        x=lambda:c(['x','x','a','b','u'])
        one_=lambda:c([lambda:f'u = u + {x()}',lambda:f'u = u - {c("123")}',lambda:f'u = {c("123")} - u',lambda:f'u = {c("12")} + {x()}',lambda:f'a, b = b, a',lambda:f'if #s < 30 then s = s .. {x()} end',lambda:f'w = "w" .. {x()}',lambda:f'w = {x()} .. ""',lambda:f'l[x] = {x()}',lambda:f'l[{x()}] = x',lambda:f't.x = {x()}',lambda:f'up = {x()}',lambda:f'gl = {x()}',lambda:f'up = up == x',
            lambda:f'if x {c(["==","~=","<",">=","<=",">"])} {x()} then u = u + 1 end',lambda:f'if x == {c("123")} then u = u + 2 else w = x end',lambda:f'if e then e = false end',lambda:f'if not w then w = x end',lambda:f'local z = x {c(["==","~=","<"])} {x()} w = z',lambda:f'local z = w or {x()} w = z',lambda:f'w = {c(["w","e"])} and {x()}',lambda:f'e = not e',lambda:f'local z = O:g(x) u = z',lambda:f'O:g(x)',lambda:f'w = O:g(x)',lambda:f'f(x)',
            lambda:f'w = function() return x, a end',lambda:f'w = {{x, {x()}}}',lambda:f'w = {{x, ...}}',lambda:f'w = {{y = x}}',lambda:f'w = {{[x] = {x()}, x}}',lambda:f'local z, y = ... w = y',lambda:f'w = ...',lambda:f'w = l[x]',lambda:f'w = l[{x()}]',lambda:f'w = t.x',lambda:f'w = #l',lambda:f'w = -x',lambda:f'u = up == nil and 1 or u',lambda:f'w = nil',lambda:f'w = 5',lambda:f'w = "c"',lambda:f'w = up',lambda:f'w = gl',
            lambda:f'if x == {c("23")} then break end',lambda:f'if x == 2 then return {c(["u","u - 1","w, u","...","x == a","s .. x","t","{x, ...}","not e","-u","#l","l[x]","up"])} end',lambda:f'for y = 1, 2 do u = u + y end',lambda:f'while u > 50 do u = u - 40 end',lambda:f'repeat u = u + 1 until u % 2 == 0',lambda:f'local z = x w = function() z = z + 1 return z end']+([lambda:f'u = u // 2',lambda:f'u = u ~ x',lambda:f'u = u & 7 | x'] if V else []))()
        body=' '.join((lambda z:z+' do end' if 0 else z)(one_()) for _ in range(ri(1,3)))
        if c([0,0,0,1]): body=f'if x == {c("12")} then goto next end do {body} end ::next::'
        elif ' return ' in body and 'break end' not in body: body='do '+body+' end'
        head=c([f'for x = 1, {ri(2,6)} do',f'for x = {ri(3,6)}, 1, -1 do',f'for x, y in ipairs({{3, 1, 2}}) do',f'for y, x in ipairs({{3, 1, 2}}) do',f'for x in it(3) do',f'for y, x in next, {{2, 1, 3}} do',f'for x in ("123"):gmatch("%d") do x = x + 0',f'for x = 1.5, 3 do'])
        return f'do local e, w, l, u = true, nil, {{1, 2, 3, 4, 5, 6}}, 0 {head} {body} end P(a, b, s, t.x, up, gl, u, e, type(w) == "function" and "f" or w) end'
    def loop(d):
        if p(.5): return bare()
        b=st(d+1) if d<2 else 'P(x)'
        return c([lambda:f'for x in it({ri(1,4)}) do {b} P(x) end',lambda:f'for x, y in it({ri(1,4)}, {one()}) do {b} P(x, y) end',lambda:f'for x, y, z in it({ri(1,3)}, {args()}) do P(x, y, z) {b} end',lambda:f'for x in coroutine.wrap(function() for i = 1, {ri(1,4)} do coroutine.yield({args()}) end end) do P(x) {b} end',lambda:f'for x, y in O, {n()}, {ri(0,3)} do P(x, y) {b} end',
            lambda:f'for x, y in next, {table()} do u = u + 1 end P(u)',lambda:f'for x, y in ipairs({table()}) do P(x, y) {b} end',lambda:f'for x = {n()}, {num(2)}, {c(["1","2","a"])} do {b} if x > 4 then break end end',lambda:f'for x in ("a,b;c"):gmatch("%w") do {b} P(x) end'])()
    def st(d=0):
        return c([lambda:f'local ok = {one()} P(ok)',lambda:f'local x = {num()} P(x)',lambda:f'local t6 = {table()} P(t6)',lambda:f'local t6 = {table()} P(t6)',lambda:f'P({args()})',lambda:f'P({args()})',lambda:f'local x, y = {args()} P(x, y)',lambda:f'local x, y, z = {args()} P(z, x, y)',lambda:f'{vs(2)} = {args()} P({vs(3)})',lambda:f'{vs(3)} = {args()} P({vs(4)})',
            lambda:f't[{k()} or 1], {c(L[:4])}, t.x = {args()} P(t)',lambda:f'P((function(...) return {args()} end)({args()}))',lambda:f'P((function(q, w, ...) local h = w return {args()}, q, h end)({args()}))',lambda:f'gl, up = {args()} P(gl, up)',lambda:f'if {one()} then P({one()}) else P({args()}) end',lambda:f'while {one()} do u = u + 1 if u > {ri(2,5)} then u = 0 break end end P(u)',
            lambda:f'local w = {one()} local h = function() w = {one()} return w, up end P(w, h()) P(w)',lambda:f'repeat local x = {one()} u = u + 1 until x or u > 3 u = 0 P({args()})',lambda:f'P(pcall(function(...) {st(d+1) if d<2 else ""} return {args()} end, {args()}))',lambda:loop(d),lambda:loop(d),lambda:f't[{many()}] = {one()} P(t)',lambda:f't[{many()}], {c(L[:4])} = {args()} P(t)']+([lambda:f'do local z <close> = setmetatable({{}}, {{__close = function(_, er) P(er, {one()}) end}}) {st(d+1) if d<2 else ""} P({args()}) end',lambda:f'local x <const> = {one()} P(x, {args()})',lambda:f'do gx = nil global * global gx = {one()} P(gx, {args()}) end'] if V else []))()
    fn=lambda i:f'F[{i}] = function(...) local a, b, d, e, s, t = {c("123")}, {c("456")}, {c(["false","nil","2.5"])}, {c(["true","7",chr(34)+"e"+chr(34)])}, "s", {{7, 8, x = "tx", id = id}} local u, l = 0, {{1, 2, 3}} {" ".join(st() for _ in range(ri(1,4)))} return {args()} end'
    k_=ri(2,5)
    return f'''local up, F = "up", {{}} gl = "gl"
local function id(...) return ... end local function two() return 21, 22 end local function none() end local function tail(...) return id(...) end local function f(x) return (tonumber(x) or 0) + 1 end
local function it(n, ...) local i, k = 0, select("#", ...) local v = {{...}} return function() i = i + 1 if i <= n then return i, v[1], k end end end
local O = setmetatable({{m = function(self, ...) return ... end, g = function(self, x) return x end}}, {{__call = function(self, s, x) if type(x) == "number" and x < 3 then return x + 1, s end if type(s) ~= "number" then return s, x end end}})
'''+'\n'.join(fn(i) for i in range(1,k_+1))+'\n'+'\n'.join(f'for i = 1, {c([1,1,3])} do P(pcall(F[{ri(1,k_)}], {", ".join(c(["1","nil","i",chr(34)+"v"+chr(34),"false","9"]) for _ in range(ri(0,4))) or "nil"})) end' for _ in range(ri(2,6)))

def broken(text):
    "the program with line breaks in the middle of its statements: an error names the line Lua gives an instruction"
    o=[]; quote=None; q=c([.03,.1,.3])
    for i,x in enumerate(text):
        if quote: quote=None if x==quote and text[i-1]!='\\' else quote
        elif x in '"\'': quote=x
        elif x==' ' and p(q): x='\n'
        o.append(x)
    return ''.join(o)
def library(): return results(True)
K=dict(fields=fields,library=library,results=results,yields=yields,gotos=gotos,closures=closures,assign=assign,travel=travel,tails=tails,numbers=numbers,errors=errors,logic=logic,big=big,varargs=varargs,lists=lists,wide=wide,moves=moves,weak=weak)
if __name__=='__main__':
    ks=kinds or list(K)
    def program():
        x=K[c(ks)]()
        return broken(x) if os.environ.get('BROKEN') else x
    print('\n--@@@\n'.join(program() for _ in range(N)))
