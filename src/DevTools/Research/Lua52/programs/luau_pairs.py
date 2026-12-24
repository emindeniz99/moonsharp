# Programs that run Luau's syntax next to the same in Lua's own, with every call and metamethod logged, for what luau.py
# cannot write: targets with calls, '//' and '..=' on objects, strings with __tostring, 'continue' in every loop. A line
# "DIFFERENT" is a bug. usage: luau_pairs.py SEED COUNT, then modes with LUAU=1
import random,sys
r=random.Random(int(sys.argv[1])); c=r.choice; p=lambda q:r.random()<q; ri=r.randint
E=['add','sub','mul','div','mod','pow','concat']; OP=dict(add='+',sub='-',mul='*',div='/',mod='%',pow='^',concat='..',idiv='//')
def val(): return c(['1','2.5','-3','"4"','"x"','nil','O','Q','n','s','F(5)','F(O)','F("7")','T.v','T.o','yi(2)','(0/0)','0'])
def target(): # the long form evaluates the table and the key once, first
    return c([('n',None,None),('s',None,None),('up',None,None),('g',None,None),('T.v','T','"v"'),('T.o','T','"o"'),('T[F("v")]','T','F("v")'),('F(T).v','F(T)','"v"'),('F(T)[F(1)]','F(T)','F(1)'),('Q.v','Q','"v"'),('Q[F("o")]','Q','F("o")'),('T.t.v','T.t','"v"'),('T[n]','T','n'),('T.no.v','T.no','"v"'),('F(Q)[F("v")]','F(Q)','F("v")')])
def compound():
    e=c(E+['idiv']); t,o,k=target(); v=val(); op=OP[e]
    long=lambda x,y:f'IDIV({x}, {y})' if e=='idiv' else f'{x} {op} ({y})'
    if o is None: return f'{t} {op}= {v} return {t}',f'local a = {t} {t} = {long("a",v)} return {t}'
    return f'{t} {op}= {v}',f'local o, k = {o}, {k} local a = o[k] local b = {long("a",v)} o[k] = b'
def floordiv():
    a,b,d=val(),val(),val(); return c([(f'return {a} // {b}',f'local a, b = {a}, {b} return IDIV(a, b)'),(f'local x = {a} // {b} if x == {d} then return 1 end return x',f'local a, b = {a}, {b} local x = IDIV(a, b) if x == {d} then return 1 end return x')])
def interpolation():
    vs=[c(['n','O','Q','T.v','F(3)','F(O)','nil','true','s','"a"','yi(1)','(F(1))','n + 1 == 2']) for _ in range(ri(1,3))]; ls=[c(['','a',' ','%s','\\\\','{'.replace('{','\\{'),'\\`','"','é'.encode().decode('latin1')]) for _ in range(len(vs)+1)]
    q=lambda l:'"'+l.replace('\\{','{').replace('\\`','`').replace('"','\\"')+'"'
    return 'return `'+ls[0]+''.join('{'+v+'}'+l for v,l in zip(vs,ls[1:]))+'`','local '+', '.join(f'a{i}' for i in range(len(vs)))+' '+' '.join(f'a{i} = {v}' for i,v in enumerate(vs))+' return '+q(ls[0])+''.join(f' .. tostring(a{i}) .. {q(l)}' for i,l in enumerate(ls[1:]))
def ifexp():
    b=lambda:c(['n == 1','s','nil','F(false)','F(1)','O == Q','T.no','not n','yi(nil)']); q,x,y,z=b(),val(),b(),val(); w=val()
    pre=c(['','1 .. ','#{','F(','not ','{']); post={'#{':'}','F(':')','{':'}'}.get(pre,'')
    f=lambda e:f'local v = {pre}{e}{post} return v'
    return f(f'(if {q} then {x} elseif {y} then {z} else {w})'),f(f'(function() if {q} then return ({x}) elseif {y} then return ({z}) else return ({w}) end end)()')
def loops():
    body=c(['k(function() i = i + 10 return i, z end)','L(i, z)','k(function() return z end) L(z)']); cond=c(['i % 2 == 0','F(i) == 2','z > 3','i == 1 or i == 3']); inner=c(['','for j = 1, 2 do if j == 1 then CONT2 end L("j", j) LABEL2 end ','do local q = i if q == 3 then CONT end k(function() return q end) end '])
    head,end=c([('for i = 1, 4 do','end'),('for i in it, 4, 0 do','end'),('for _, i in ipairs{1, 2, 3} do','end'),('local i = 0 while i < 4 do i = i + 1','end'),('local i = 0 repeat i = i + 1','until i >= 4'),('local i = 0 repeat i = i + 1','until F(i) >= 3')])
    f=lambda a,l:f'{head} local z = i * 2 {inner}if {cond} then CONT end {body} LABEL {end}'.replace('CONT2',a or 'goto n2').replace('LABEL2',l or '::n2::').replace('CONT',a or 'goto n1').replace('LABEL',l or '::n1::')
    # in Lua a goto may not enter the scope of a local: the body gets a block of its own
    x=f('continue',' '); y=f('','').replace(head,head+' do',1); y=y[::-1].replace('::1n::','::1n:: dne',1)[::-1].replace('::n2::','::n2::')
    y=y.replace('goto n1','goto n1').replace('LABEL','')
    return x,y
PRE='''local function pair(f, h)
  local res = {}
  for i, w in ipairs{f, h} do
    local log, keep = {}, {}
    local n, s, up = 1, "s", 5
    g = 6
    local function L(...) if #log < 60 then log[#log + 1] = table.pack(...) end end
    local O, Q, T
    local function nm(v) return rawequal(v, O) and "O" or rawequal(v, Q) and "Q" or rawequal(v, T) and "T" or v end
    local function F(v) L("F", nm(v)) return v end
    local function yi(v) return (coroutine.yield(v)) end
    local mt = {__index = function(t, k) L("ix", nm(t), k) return MODE end, __newindex = function(t, k, v) L("nx", nm(t), k, nm(v)) rawset(t, k, v) end, __tostring = function(v) L("ts", nm(v)) return "obj" .. nm(v) end}
    for _, e in ipairs{"add", "sub", "mul", "div", "mod", "pow", "concat", "idiv"} do mt["__" .. e] = function(a, b) L(e, nm(a), nm(b)) if e == "sub" then error("sub") end return e == "mul" and yi("m") or e end end
    O, Q = setmetatable({}, mt), setmetatable({v = 2, o = false}, mt)
    T = {v = 3, o = O, t = {v = 9}, 4}
    local function IDIV(a, b) if (type(a) == "table" or type(b) == "table") and (nm(a) == "O" or nm(a) == "Q" or nm(b) == "O" or nm(b) == "Q") then return (mt.__idiv(a, b)) end return math.floor(a / b) end
    local co = coroutine.create(w)
    local e = {L = L, F = F, O = O, Q = Q, T = T, yi = yi, IDIV = IDIV, k = function(c) keep[#keep + 1] = c end, it = function(m, i) if i < m then return i + 1 end end, vars = function() return n, s, up, g end}
    local x = table.pack(coroutine.resume(co, e, n, s))
    for _ = 1, 9 do if coroutine.status(co) == "dead" then break end L("y", nm(x[2])) x = table.pack(coroutine.resume(co, 3)) end
    for j = 1, x.n do x[j] = nm(x[j]) end
    for j = 1, #keep do L("k", keep[j]()) L("k", keep[j]()) end
    if type(x[2]) == "string" then x[2] = x[2]:gsub("%a+ '[^']*' %((a %w+) value%)", "%1 value"):gsub("^c:%d+: ", "") end
    local o = {}
    for _, l in ipairs(log) do for j = 1, l.n do o[#o + 1] = tostring(nm(l[j])) end o[#o + 1] = "/" end
    for j = 1, x.n do o[#o + 1] = tostring(x[j]) end
    for _, t in ipairs{T, Q, T.t} do for _, q in ipairs{"v", "o", 1} do o[#o + 1] = tostring(nm(rawget(t, q))) end end
    o[#o + 1] = tostring(g)
    res[i] = table.concat(o, " "):gsub("%w+: %x%x%x%x%x%x+", "addr")
  end
  P(res[1] == res[2] and "same" or "DIFFERENT", res[1], res[1] ~= res[2] and res[2] or nil)
end
'''
VARS='local e, n, s = ... local L, F, O, Q, T, yi, IDIV, k, it = e.L, e.F, e.O, e.Q, e.T, e.yi, e.IDIV, e.k, e.it local up = 5 '
def program():
    o=[]
    for _ in range(ri(4,9)):
        a,b=c([compound,compound,compound,floordiv,interpolation,ifexp,loops])()
        o.append(f'pair(function(...) {VARS}{a} end,\nfunction(...) {VARS}{b} end)')
    return PRE.replace('MODE',c(['nil','1','k']))+'\n'.join(o)
if __name__=='__main__': sys.stdout.write('\n--@@@\n'.join(program() for _ in range(int(sys.argv[2])))+'\n')
