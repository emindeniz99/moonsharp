# small programs: constant folding vs variables, literals, comments, for ranges, evaluation order, varargs, metamethod dispatch
import random,sys
r=random.Random(int(sys.argv[1])); N=int(sys.argv[2]); c=r.choice; p=lambda q:r.random()<q
kinds=sys.argv[3].split(',') if len(sys.argv)>3 else None
OPS=['+','-','*','/','%','^','..','==','~=','<','<=','>','>=','and','or']
lits=['0','1','2','3','-1','0.5','10','7','1e3','0x1F','0xA.8p1','0x.8','2^3','"3"','"0x10"','"a"','"b"','""','nil','true','false','1/0','-1/0','0/0','-0','"1e1"','255','[[x]]','{}']
def chain(leaf,d=0):
    n=r.randint(1,4); o=[]
    for i in range(n):
        u=''.join(c(['','','','','-','not ','#','- ','not not ']) for _ in range(1))
        a=leaf() if d>1 or p(.8) else '('+chain(leaf,d+1)+')'
        o.append(u+a)
        if i<n-1: o.append(c(OPS))
    return ' '.join(o)
def constfold():
    # same expression on literals, locals, upvalues, fields, globals and through a function
    vs={}; order=[]
    def leaf():
        l=c(lits) if p(.75) else c(['1','2','3']); n='v%d'%len(order); order.append((n,l)); return '\0'+n+'\0'
    e=chain(leaf); 
    if p(.4): e=c(['({})','-({})','not ({})','({}) == ({})','({}) .. "z"','#({})'])
    e=e.replace('({})','('+chain(leaf)+')')
    def sub(f):
        x=e
        for n,l in order: x=x.replace('\0'+n+'\0',f(n,l))
        return x
    par=lambda n,l:'('+l+')' if l[0] in'-{12' and len(l)>1 else l
    locs='local '+', '.join(n for n,_ in order)+' = '+', '.join(l for _,l in order)
    out=[]
    for v in ('P(pcall(function() return '+sub(par)+' end))',
              'P(pcall(function() '+locs+' return '+sub(lambda n,l:n)+' end))',
              'P(pcall(function() '+locs+' return (function() return '+sub(lambda n,l:n)+' end)() end))',
              'do local t = {'+', '.join(f'{n} = {l}' for n,l in order)+'} P(pcall(function() return '+sub(lambda n,l:'t.'+n)+' end)) end',
              'P(pcall(function() '+locs+' if '+sub(lambda n,l:n)+' then return "T" else return "F" end end))',
              'P(pcall(function() '+locs+' if not ('+sub(lambda n,l:l if len(l)<2 and p(.5) else n)+') then return "T" end while '+sub(lambda n,l:n)+' do return "W" end repeat local z = '+sub(lambda n,l:n)+' if z then return "Z" end until true return "E" end))',
              'P(pcall(function() '+locs+' local x = '+sub(lambda n,l:n if p(.5) else par(n,l))+' local y, z = '+sub(lambda n,l:n if p(.5) else par(n,l))+' return x, y, z end))'):
        out.append(v)
    return '\n'.join(out)
def num():
    return c(['0','1','2','3','4','-1','-2','-3','0.1','0.5','1.5','-0.25','10','1e15','2^53','2^53-2','-2^53','1/0','-1/0','0/0','"1"','"3"','" 2 "','"0x3"','"a"','nil','{}','true','1e308','5e-324','0.3','2^31-2','2^31','2^31+1','-2^31','-0'])
def forloop():
    st=c(['','','',', 1',', -1',', 2',', 0.5',', 0.1',', -0.1',', 0.3',', 0',', 2^52',', 1e308',', "1"',', nil',', 1/0',', -1/0',', 0/0',', -3'])
    a=num() if p(.5) else c(['1','1','0','3','5'])
    b=num() if p(.6) else c(['3','4','1','0','5.5'])
    v=p(.3)
    body=c(['P(i)','P(i) i = i * 2 P(i)','P(i) local i = "s" P(i)','if i == 2 then break end P(i)','P(i) if P then b = 0 s = 9 end','f[#f + 1] = function() i = i + 1 return i end'])
    h=f'for i = {a}, {b}{st} do' if not v else f'local a, b, s = {a}, {b}{st if st else ", 1"}\nfor i = a, b, s do'
    return f'local f, n = {{}}, 0\nP(pcall(function()\n{h}\nn = n + 1 if n > 6 then break end\n{body}\nend end))\nfor j = 1, #f do P(f[j](), f[j]()) end'
def lexnum():
    d=lambda lo,hi,al='0123456789':''.join(c(al) for _ in range(r.randint(lo,hi)))
    k=r.random()
    if k<.35: s=d(0,4)+c(['','.','.'])+d(0,3)+c(['','','e','E','e+','e-','E+'])+d(0,2)
    elif k<.8: s=c(['0x','0X'])+d(0,4,'0123456789abcdefABCDEF')+c(['','.','.'])+d(0,3,'0123456789abcdefABCDEF')+c(['','','p','P+','p-','p'])+d(0,2)
    else: s=d(1,3)+c(['x','a','..','...','.','e','_','-','--','p1','f','.5.','..2','.. 2','--[[x]]','\n'])+d(0,2)
    return s
def strs():
    esc=['\\n','\\t','\\\\','\\"',"\\'",'\\a','\\b','\\f','\\v','\\r','\\0','\\65','\\065','\\0651','\\127','\\x41','\\x4','\\xg1','\\z  ','\\z\n  ','\\\n','\\q','\\300','\\9','\\99x','a','b',' ','--','[[',']]',"'",'%','\\1\\2','\\z','\\000','\\xfF'[:0]]
    k=r.random()
    if k<.6: q=c(['"',"'"]); return q+''.join(c(esc) for _ in range(r.randint(0,6))).replace(q if q=="'" else '\0','')+(q if p(.95) else '')
    n=r.randint(0,2); m=n if p(.9) else r.randint(0,2)
    return '['+'='*n+'['+c(['','\n','\n\n',' \n','\r\n'[1:]])+''.join(c(['a',']','=',']]',']=]','[[','\n','\\n','"','--',']=',' ']) for _ in range(r.randint(0,5)))+']'+'='*m+']'
def comment(): return c(['--x\n','--[[y]]','--[[\n]]','--[==[ ]] ]==]','--[=[\n]]]=]','--[\n','--[=\n','--\n','---[[z\n','--[[]]--\n',' ','\n','\t',';;'[:0]])
def lexprog():
    o=[]
    for _ in range(r.randint(1,4)):
        x=c([lexnum,strs,strs])()
        if p(.3): x=x+comment()+c(['..',' .. ','+','-',' - ','=='])+comment()+c([lexnum,strs])()
        o.append(x)
    s=comment()+'return '+comment()+(','+comment()).join(o)+(comment() if p(.5) else '')
    if p(.1): s+=';'
    return s
def order():
    # every operand logs
    n=[0]
    def f(v=None): n[0]+=1; return f'L({n[0]}{", "+v if v else ""})'
    def e(d=0):
        k=r.random()
        if d>2 or k<.3: return f(c(['1','2','"x"','nil','false','T']) if p(.7) else None)
        if k<.55: return f'({e(d+1)} {c(OPS)} {e(d+1)})'
        if k<.62: return f'{f("T")}[{e(d+1)}]'
        if k<.7: return f'{f("F")}({", ".join(e(d+1) for _ in range(r.randint(0,3)))})'
        if k<.76: return f'{f("T")}:m({", ".join(e(d+1) for _ in range(r.randint(0,2)))})'
        if k<.86:
            it=[c([lambda:e(d+1),lambda:f'k{r.randint(1,3)} = {e(d+1)}',lambda:f'[{f(c(["1","2","8",chr(34)+"kk"+chr(34)]))}] = {e(d+1)}'])() for _ in range(r.randint(1,4))]
            return '{'+', '.join(it)+'}'
        if k<.9: return f'-{e(d+1)}'
        if k<.93: return f'#{f("T")}'
        return c(['...','(...)','select("#", ...)'])
    def tgt():
        return c([lambda:'g'+str(r.randint(1,3)),lambda:'a',lambda:'b',lambda:f'{f("T")}.x',lambda:f'{f("T")}[{e(2)}]',lambda:f'T[{f("1")}]',lambda:'T.q.r',lambda:f'{f("F")}(1).z'])()
    st=[]
    for _ in range(r.randint(1,3)):
        k=r.random()
        if k<.5: st.append(', '.join(tgt() for _ in range(r.randint(1,4)))+' = '+', '.join(e(1) for _ in range(r.randint(1,4))))
        elif k<.7: st.append(f'P({", ".join(e() for _ in range(r.randint(1,3)))})')
        elif k<.8: st.append(f'local a, c, b = {", ".join(e(1) for _ in range(r.randint(1,4)))}')
        elif k<.9: st.append(f'if {e()} then P("then") elseif {e()} then P("elseif") else P("else") end')
        else: st.append(f'for i = {f("1")}, {f("2")}, {f("1")} do P(i, {e(1)}) end')
    st=[f'P(pcall(function(...) {s} P(a, b, g1, g2, g3) end, ...))' if p(.7) else s for s in st]
    return '''local a, b = 1, 2
local T, F
local mt = {__index = function(t, k) P("index", k) if k == "m" then return function(self, ...) return ... end end return k == "q" and T or 5 end, __newindex = function(t, k, v) P("newindex", k, v) end,
__call = function(self, ...) P("call", ...) return T, ... end, __concat = function(x, y) P("concat", x, y) return "cc" end, __eq = function() P("eq") return nil end,
__lt = function(x, y) P("lt", x == T, y == T) return 1 end, __le = function(x, y) P("le") return false end, __unm = function() P("unm") return 3 end, __len = function() P("len") return 4 end}
for _, o in ipairs{"add", "sub", "mul", "div", "mod", "pow"} do mt["__" .. o] = function(x, y) P(o, type(x), type(y)) return 6 end end
T = setmetatable({}, mt) F = function(...) P("F", ...) return T, ... end
local function L(n, ...) P("L", n) return ... end
'''+'\n'.join(st)+'\nP(rawget(T, "x"), rawget(T, 1), a, b)'
def va():
    a=lambda:c(['...','(...)','1','nil','f(...)','(f(...))','f()','g(1, ...)','select(2, ...)','table.unpack(t)','table.unpack({...})','table.pack(...).n','select("#", ...)','#{...}','{...}','(function(...) return ... end)(...)','(function(...) local x, y = ... return y, x end)(...)','pcall(f, ...)','select(-1, ...)'])
    L=lambda lo,hi:', '.join(a() for _ in range(r.randint(lo,hi)))
    s=c([lambda:f'return {L(0,4)}',lambda:f'P({L(0,4)})',lambda:f'local x, y, z = {L(1,4)} P(x, y, z)',lambda:f'local x = {{{L(1,4)}}} P(x, #x)',lambda:f'local x = {{{L(1,3)}, n = {a()}, {L(1,2)}}} P(x)',
         lambda:f'for i, v in ipairs({{{L(1,3)}}}) do P(i, v) end',lambda:f'return f({L(0,3)})',lambda:f't.x, t.y = {L(1,3)} P(t.x, t.y)',lambda:f'P((f({L(0,3)})))',lambda:f'if {a()} then P("y") end return g({L(0,2)})',
         lambda:f'return {a()} and {a()}, {a()} or {a()}',lambda:f'return {a()} == {a()}, not {a()}',lambda:f'local function h(p, ...) local q = {{...}} return p, #q, {a()} end return h({L(0,3)})',
         lambda:f'return (coroutine.wrap(function(...) coroutine.yield({L(0,3)}) end))({L(0,3)})',lambda:f'local co = coroutine.wrap(function(...) return P(coroutine.yield({L(0,3)})) end) P(co({L(0,3)})) return co({L(0,3)})',
         lambda:f'return t:m({L(0,3)})',lambda:f'return ("x"):rep(2, {a()})' if 0 else f'return t.m({L(0,3)})'])()
    args=', '.join(c(['1','"a"','nil','false','{}','2']) for _ in range(r.randint(0,4)))
    return f'local t = {{7, 8, m = function(self, ...) return ... end}}\nlocal function f(...) return ... end\nlocal function g(a, b, ...) return b, a, ... end\nlocal function main(...)\n{s}\nend\nP(pcall(main{", " if args else ""}{args}))\nP(main({args}))'
def meta():
    E=['add','sub','mul','div','mod','pow','concat','eq','lt','le','unm','len','index','newindex','call']
    def mt(n):
        o=[]
        for e in E:
            if p(.45): 
                o.append(f'__{e} = '+c([f'function(a, b, c, ...) P("{n}{e}", nm(a), {"nm(b)" if e not in("unm","len") else "0"}, nm(c), ...) return {c(["1","nil","false","true",chr(34)+"r"+chr(34),"a","7, 8",""])} end']*6+(['A','B',f'setmetatable({{}}, {{__call = function(s, ...) P("callable", nm((...))) return 3 end}})','{x = 4, [1] = 5}','5','"s"','false'] if e in('index','newindex','call') else ['5'])))
        if p(.2): o.append(c(['__metatable = "locked"','__metatable = false','__tostring = function() return "TS" end','__pairs = function(t) return function(_, k) if not k then return 1, 2 end end, t, nil end','__ipairs = function(t) return function(_, k) if k < 2 then return k + 1, "ip" end end, t, 0 end','__pairs = function(t) P("prs") return next, {z = 1}, nil, 4 end']))
        return ', '.join(o)
    v=lambda:c(['A','B','A','B','C','(1)','"s"','nil','true','A','B','(2.5)'])
    ops=[]
    for _ in range(r.randint(3,8)):
        ops.append(c([lambda:f'return {v()} {c(OPS[:-2])} {v()}']*4+[lambda:f'return -{v()}',lambda:f'return #{v()}',lambda:f'return {v()}.x, {v()}[1], {v()}[A]',lambda:f'local t = {c("ABC")} t.x = {v()} return rawget(t, "x"), t.x',lambda:f'local t = {c("ABC")} t[1] = 1 t[1] = 2 return t[1]',lambda:f'return {c("ABC")}({v()}, {v()})',lambda:f'return {v()} .. {v()} .. {v()} .. {v()}',
            lambda:f'return getmetatable({c('ABC')})',lambda:f'return setmetatable({c("ABC")}, {{}}) == A',lambda:f'return tostring({v()})',lambda:f'for k, w in pairs({v()}) do P(nm(k), nm(w)) break end',lambda:f'for k, w in ipairs({v()}) do P(k, nm(w)) if k > 3 then break end end',lambda:f'return {c("ABC")}:x(1)',lambda:f'return rawequal({v()}, {v()}), rawlen({c("ABC")})',
            lambda:f'if {v()} {c(["<","==","<=","~=",">"])} {v()} then return "yes" else return "no" end',lambda:f'if not ({v()} {c(["<","==","<=","~=",">"])} {v()}) then return "yes" else return "no" end',lambda:f'local t = {{{v()}, {v()}, {v()}}} table.sort(t) return nm(t[1]), nm(t[2])' if 0 else f'return table.concat({{{v()}, {v()}}})',lambda:f'return math.max({v()}, {v()})',lambda:f'return next({c("ABC")})']) ())
    return 'local A, B, C = {}, {}, {}\nlocal function nm(x) if rawequal(x, A) then return "A" elseif rawequal(x, B) then return "B" elseif rawequal(x, C) then return "C" end return x end\n'+f'setmetatable(A, {{{mt("a")}}})\n'+c([f'setmetatable(B, {{{mt("b")}}})',f'setmetatable(B, getmetatable(A))' ,f'setmetatable(C, {{{mt("c")}}})',f'setmetatable(B, {{__index = A, __newindex = A, __eq = type(getmetatable(A)) == "table" and getmetatable(A).__eq}})'])+'\n'+'\n'.join(f'P(pcall(function() B() {o} end))'.replace('B() ','') for o in ops)
def scope():
    # locals, shadowing, upvalues shared between closures and nested functions, recursive locals
    names=['a','b','c']; o=[]; d=[0]
    def stm(k):
        x=c(names); y=c(names)
        q=r.random()
        if q<.2: return f'local {x} = {y}'
        if q<.3: return f'local {x}, {y} = {y}, {x}'
        if q<.4: return f'{x} = ({y} or 0) .. "{c("pqr")}"'
        if q<.5: return f'P({x}, {y})'
        if q<.62 and k<3: return 'do '+' '.join(stm(k+1) for _ in range(r.randint(1,4)))+' end'
        if q<.75: return f'F[#F + 1] = function(v) P({x}) if v then {x} = v end return {y}, {x} end'
        if q<.82 and k<3: return f'local function {x}(...) B() '+' '.join(stm(k+1) for _ in range(r.randint(1,3)))+f' return {y} end P(pcall({x}, 1))'
        if q<.88 and k<3: return f'for {x} = 1, 2 do '+' '.join(stm(k+1) for _ in range(r.randint(1,3)))+' end'
        if q<.92 and k<3: return f'for {x}, {y+"_" if x==y else y} in ipairs{{4, 5}} do '+' '.join(stm(k+1) for _ in range(r.randint(1,3)))+' end'
        if q<.96 and k<3: return f'repeat B() local {x} = {y} '+' '.join(stm(k+1) for _ in range(r.randint(1,3)))+f' until {x} == {x}'
        return f'if #F > 0 then P(pcall(F[#F], {c(["1",chr(34)+"n"+chr(34)])})) end'
    b=[stm(0) for _ in range(r.randint(4,10))]
    return 'local F = {}\nlocal a, b, c = 1, 2, 3\n'+'\n'.join(b)+'\nfor i = 1, #F do if i > 12 then break end P(pcall(F[i], i)) P(pcall(F[i])) end P(a, b, c)'
def loadp():
    s=c(['return x, y','x = (x or 0) + 1 return x','local _ENV = {P = P, x = 9} return x','return ...','return _ENV ~= nil, x','function f() return x end return f()','return (function() return x end)()','local a <const> = 1','return _ENV.x','local function g(_ENV) return x end return g({x = 5}), x','y, x = x, y return x, y','_ENV = {x = 6} return x','return load("return x")','goto a ::a:: return 1','return load("return x", "n", "t", {x = 8})()'])
    env=c(['',', "=e"',', "=e", "t", {x = 3, P = P, load = load}',', "=e", "bt", nil',', "=e", "t", _ENV',', "=e", "b"',', nil, nil, {x = 1}',', "=e", "t", setmetatable({}, {__index = function(t, k) return k end, __newindex = function(t, k, v) P("set", k, v) end})'])
    fn=c(['load','loadbc'])
    src=repr(s).replace("\\'","'") if 0 else '[==['+s+']==]'
    if p(.3): src=f'(function() local i, s = 0, {src} return function() i = i + 1 local r = s:sub(i * 3 - 2, i * 3) return {c(["r","r ~= "+chr(34)*2+" and r or nil"])} end end)()'; fn='load'
    a=c(['','1, 2','nil, 3'])
    return f'x, y = 10, 20\nlocal f, e = {fn}({src}{env})\nP(f, e) if f then P(pcall(f{", "+a if a else ""})) P(pcall(f{", "+a if a else ""})) end P(x, y)'
K=dict(constfold=constfold,forloop=forloop,lexprog=lexprog,order=order,va=va,meta=meta,scope=scope,loadp=loadp)
ks=kinds or list(K)
print('\n--@@@\n'.join(K[c(ks)]() for _ in range(N)))
