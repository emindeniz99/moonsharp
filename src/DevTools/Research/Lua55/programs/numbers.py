# Small programs around the numbers of Lua 5.5: integers and floats at their limits in operators, conditions, loops, table
# keys, texts and the math library. The same value is a constant, a local, an upvalue, a field or an argument, because each
# of them takes another way through the VM.
# usage: numbers.py SEED COUNT [kind,...]
import random,re,sys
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
        # Lua 5.5 runs a loop with a NaN as its start or limit once (docs/lua-differences.md); the fork does not run it.
        a,b,st=('1.5' if '0/0' in x else x for x in (a,b,st))
        k=c(['P(i)','P(i, i + 1)','S = S + i','P(i * 2, i % 3)','if i == 2 then P("two") end P(i)','t[i] = i','P(t[i])'])
        o.append(f'do local S, t, n = {c(["0","0.0"])}, {{5, 6, 7}}, 0 for i = {s.put(a)}, {s.put(b)}{"" if p(.4) else ", "+s.put(st)} do n = n + 1 if n > 6 then break end {k} end P(S, n, t[9] == nil) end')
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
# --- the library: packed data, UTF-8, tables with metamethods, strings with odd positions. A text has one char per byte.
pos=lambda:c(['1','1','2','3','-1','-2','-3','0','5','10','-10','2.0','2.5','"2"','nil','math.maxinteger','math.mininteger','2^53'])
def byte_text():
    return '"'+''.join(c(['a','b','\\0','\\xFF','\\x80','\\xE2\\x82\\xAC','\\xC3\\xA9','\\xF0\\x9F\\x98\\x80','\\xC0\\x80','\\xED\\xA0\\x80','\\xF4\\x90\\x80\\x80','\\xFD\\xBF\\xBF\\xBF\\xBF\\xBF','\\xE2\\x82','\\x7F','z']) for _ in range(ri(0,6)))+'"'
def pack():
    s=Vars(); o=[]
    def fmt():
        f=''
        for _ in range(ri(1,4)): f+=c(['<','>','=','!','!4','!8',' ',''])+c(['b','B','h','H','i','I','l','L','j','J','T','f','d','n','s','s1','s2','z','x','c3','c0','i1','i2','i3','i7','i8','i9','i16','I3','I16','Xi4','Xd','i17','i0','c','y','!3','X','!16','s4'])
        return f
    v=lambda:s.put(c([val(),val(),byte_text(),byte_text(),small(),small(),'127','128','-129','255','256']))
    for _ in range(ri(1,4)):
        f=fmt(); a=''.join(', '+v() for _ in range(ri(0,4)))
        o.append(c([lambda:f'P(pcall(string.pack, "{f}"{a}))',lambda:f'local ok, x = pcall(string.pack, "{f}"{a}) P(ok, x) if ok then P(pcall(string.unpack, "{f}", x)) end',lambda:f'local ok, x = pcall(string.pack, "{f}"{a}) P(ok, x) if ok then P(pcall(string.unpack, "{f}", x)) end',lambda:f'P(pcall(string.packsize, "{f}"))',lambda:f'P(pcall(string.unpack, "{f}", {byte_text()} .. ("\\1\\200\\3"):rep({ri(0,9)})))',lambda:f'P(pcall(string.unpack, "{f}", ("ab\\0\\255"):rep(9), {s.put(pos())}))'])())
    return program('\n'.join(o),s)
def utf():
    # ASCII only: the fork's utf8 reads text and Lua's reads bytes (docs/lua-differences.md), and the two agree there.
    ascii_text=lambda:'"'+''.join(c(['a','b','\\0','\\x7F','z',' ']) for _ in range(ri(0,6)))+'"'
    s=Vars(); o=[f'local x = {ascii_text()} .. {ascii_text()}']; q=lambda:s.put(pos())
    lax=lambda:c(['','',', true',', false'])
    for _ in range(ri(2,6)):
        o.append(c([lambda:f'P(pcall(utf8.len, x{c(["",", "+q(),f", {q()}, {q()}{lax()}"])}))',lambda:f'P(pcall(utf8.codepoint, x{c(["",", "+q(),f", {q()}, {q()}{lax()}"])}))',lambda:f'P(pcall(utf8.offset, x, {q()}{c(["",", "+q()])}))',lambda:f'P(pcall(utf8.char{"".join(", "+s.put(c(["65","0","127","-1","2^31","1.5",'"x"'])) for _ in range(ri(0,4)))}))',
            lambda:f'P(pcall(function() for p, k in utf8.codes(x{lax()}) do P(p, k) end end))',lambda:'P(pcall(function() for k in x:gmatch(utf8.charpattern) do P(k) end end))'])())
    return program('\n'.join(o),s)
def tables():
    s=Vars(); q=lambda:s.put(pos()); item=lambda:c(['1','2','3','"a"','"b"','1.5','nil','false'] if p(.4) else ['1','2','3','"a"','"b"','1.5'])
    lst=lambda:'{'+', '.join(item() for _ in range(ri(0,6)))+'}'
    mt=lambda:c(['{__len = function() return 4 end}','{__index = function(t, k) P("ix", k) return type(k) == "number" and k < 6 and k * 10 or nil end}','{__newindex = function(t, k, v) P("nx", k, v) rawset(t, k, v) end}','{__index = {7, 8, 9, 10}, __len = function() return 3 end}','{__index = function(t, k) P("ix", k) return "v" .. tostring(k) end, __newindex = function(t, k, v) P("nx", k, v) end, __len = function() P("len") return 3 end}','{__len = function() return 2.0 end}','{__len = function() return "x" end}'])
    ar=lambda:c(['t','u','setmetatable({}, getmetatable(u))'])
    # Without a hole the border is the same everywhere.
    full=lambda:'{'+', '.join(c(['1','2','3','"a"','1.5']) for _ in range(ri(0,6)))+'}'
    o=[f'local t, u = {full()}, setmetatable({full()}, {mt()})','local function D(x) local o = {} for i = -2, 9 do o[#o + 1] = tostring(rawget(x, i)) end P(table.concat(o, " ")) end']
    for _ in range(ri(2,6)):
        o.append(c([lambda:f'P(pcall(table.insert, {ar()}, {item().replace("nil","9")})) D(t) D(u)',lambda:f'P(pcall(table.insert, {ar()}, {q()}, {item().replace("nil","9")})) D(t) D(u)',lambda:f'P(pcall(table.remove, {ar()})) D(t) D(u)',lambda:f'P(pcall(table.remove, {ar()}, {q()})) D(t) D(u)',lambda:f'P(pcall(table.move, {ar()}, {s.put(small())}, {s.put(c(["0","2","3","5"]))}, {s.put(small())}{c(["",", t",", u",", {}"])}) ) D(t) D(u)',lambda:f'P(pcall(table.move, t, {q()}, {q()}, {q()})) D(t)' if 0 else 'P(#t, #u)',
            lambda:f'P(pcall(table.unpack, {ar()}))',lambda:f'P(pcall(table.unpack, {ar()}, {s.put(small())}, {s.put(small())}))',lambda:f'P(pcall(table.concat, {ar()}{c([""," , "+chr(34)+"-"+chr(34),f", {chr(34)}-{chr(34)}, {s.put(small())}, {s.put(small())}"])}))',lambda:f'P(pcall(table.sort, {c(["t","u"])}, function(a, b) return tostring(a) < tostring(b) end)) D(t) D(u)',lambda:f'for i, v in ipairs({ar()}) do P(i, v) if i > 6 then break end end',lambda:f'P(table.pack({item()}, {item()}).n)',lambda:f'P(pcall(table.create, {s.put(small())}{c([""," , 2"])}) )'])())
    return program('\n'.join(o),s)
def strs():
    s=Vars(); q=lambda:s.put(pos()); x=lambda:s.put(c(['"hello"','"a,b,,c"','""','"x"',byte_text(),val()]))
    pat=lambda:c(['"l"','"(l)(l)"','"()"','"%a+"','"[^,]*"','"%f[%w]%w+"','""','"^h"','"o$"','"(h)(.)%1?"','"%d+"','"["','"%"','"(()"','"%bxy"','"."'])
    o=[c([lambda:f'P(pcall(string.sub, {x()}, {q()}{c(["",", "+q()])}))',lambda:f'P(pcall(string.byte, {x()}, {q()}{c(["",", "+q()])}))',lambda:f'P(pcall(string.rep, {x()}, {s.put(small())}{c([""," , "+chr(34)+"-"+chr(34)])}))',lambda:f'P(pcall(string.find, {x()}, {pat()}, {q()}{c(["",", true"])}))',lambda:f'P(pcall(string.match, {x()}, {pat()}{c(["",", "+q()])}))',lambda:f'P(pcall(string.gsub, {x()}, {pat()}, {c([chr(34)+"%0%0"+chr(34),chr(34)+"%1"+chr(34),"{l = 1, h = 2.0}","function(a) return a and #a end",chr(34)+"%2"+chr(34),"7","2.0"])}{c(["",", "+q()])}))',
        lambda:f'P(pcall(function() for a, b in ({s.put(chr(34)+"hello"+chr(34))}):gmatch({pat()}{c(["",", "+q()])}) do P(a, b) end end))',lambda:f'P(pcall(string.char, {s.put(c(["65","66.0","0","255","3.5","-1",val()]))}))',lambda:f'P(pcall(string.{c(["upper","lower","len","reverse"])}, {x()}))'])() for _ in range(ri(1,5))]
    return program('\n'.join(o),s)
def coros():
    s=Vars(); v=lambda:s.put(val())
    o=['local co = coroutine.create(function(a, ...) local ok, e = pcall(function(...) return coroutine.yield(a, select("#", ...)) end, ...) P(ok, e, coroutine.isyieldable()) local b = coroutine.yield(coroutine.status(coroutine.running())) return b, a end)']
    o+=[c([lambda:f'P(coroutine.resume(co, {v()}, {v()}))',lambda:'P(coroutine.status(co))',lambda:f'P(pcall(coroutine.wrap(function(...) coroutine.yield(...) error({{}}) end), {v()}))',lambda:f'local w = coroutine.wrap(function(x) return x + 1 end) P(pcall(w, {v()})) P((pcall(w)))'])() for _ in range(ri(2,7))]
    return program('\n'.join(o),s)
# --- close: every way out of a block with to-be-closed variables, with errors in between. No yield inside a __close, and
# no coroutine that dies of an error with one waiting: both are in lua-differences.md.
def close():
    n=[0]
    def name(): n[0]+=1; return f'c{n[0]}'
    def var(): return f'local {(x:=name())} <close> = '+c([f'C("{x}")']*7+[f'C("{x}", "err")',f'C("{x}", "tab")','nil','false',f'C("{x}", "nest")',f'C("{x}", "nest")','{}'])
    leaf=lambda:c(['P("s")','error("E", 0)','error({})','local z = nil + 1','v = v + 1','P(v)','P(pcall(error, "in"))','grow(40)','local k <const> = v P(k)','F[#F + 1] = function() v = v + 1 return v end','P(#F > 0 and F[#F]())','YIELD'])
    def block(d,loop,fn):
        o=[]
        for _ in range(ri(1,4)):
            q=r.random()
            if q<.35: o.append(var())
            elif q<.6 or d<=0: o.append(leaf())
            else: o.append(c([lambda:f'do {block(d-1,loop,fn)} end',lambda:f'if v % {ri(2,3)} == {ri(0,1)} then {block(d-1,loop,fn)} end',lambda:f'for i = 1, {ri(1,3)} do {block(d-1,True,fn)} end',lambda:f'for k in it, {ri(1,3)}, nil, {c(["C(","C("])}"loop") do {block(d-1,True,fn)} end',lambda:f'for _, k in ipairs({{7, 8}}) do {block(d-1,True,fn)} end',lambda:f'local j = 0 while j < 2 do j = j + 1 {block(d-1,True,fn)} end',lambda:f'local j = 0 repeat j = j + 1 local w <close> = C("rep") {block(d-1,False,fn)} until j > 1 or P("u", j)',
                lambda:f'P(pcall(function(...) {block(d-1,False,True)} end, v, 2))',lambda:f'P(select("#", (function(...) {block(d-1,False,True)} end)(1, 2)))',lambda:f'do local i = 0 ::top:: {var()} i = i + 1 {leaf().replace("YIELD","P(1)")} if i < 3 then goto top end end',lambda:f'do {var()} do {var()} goto out end ::out:: end',lambda:f'P(xpcall(function() {block(d-1,False,True)} end, function(m) return type(m) == "string" and m or "T", "h" end))'])())
        if p(.4): o.append(c((['break'] if loop else [])*2+['return 1, v','return','return id(v, 2)','return (id(v, nil))','return C("ret")','return ...','return F','return v, id(1, 2, 3)','error("last", 0)']) if fn else (c(['break','error("last", 0)']) if loop else 'P("end")'))
        return ' '.join(o)
    fns=[f'local function f{i}(...) {block(3,False,True)} end' for i in range(ri(1,3))]
    uses=[c([f'P(pcall(f{i}, 1, 2))',f'P(pcall(function() return f{i}(3) end))',f'P(pcall(function() local a, b = f{i}(3, 4) P(a, b) local t = {{f{i}(5)}} P(#t) end))']) for i in range(len(fns))]
    co=[]
    if p(.5):
        # yields between the variables, then goes on, is closed or is left
        f=fns[0].replace('YIELD','coroutine.yield(v)').replace('local function f0','local function g')
        co=[f,f'do local co = coroutine.create(function(...) return pcall(g, ...) end) for i = 1, {ri(1,4)} do P(coroutine.resume(co, i)) end P(coroutine.status(co)) '+c(['P(coroutine.close(co)) P(coroutine.status(co)) P(coroutine.close(co))','P(coroutine.close(co))','P(pcall(coroutine.resume, co))',f'local w <close> = C("w") P(coroutine.close(co))'])+' end',f'P(pcall(function() for a in coroutine.wrap(function() pcall(g) end) do P(a) if v > {ri(1,9)} then break end end end))']
        r.shuffle(uses)
    return ('local v, F, depth = 0, {}, 0\nlocal function id(...) return ... end local function it(n, k) k = (k or 0) + 1 if k <= n then return k end end local function grow(n) if n == 0 then return 0 end local a, b, c = n, n, n return 1 + grow(n - 1) end\n'
      'local function C(name, how) return setmetatable({name = name}, {__close = function(self, e, ...) v = v + 1 P("close", self.name, e, select("#", ...)) if how == "err" then error("X" .. name, 0) elseif how == "tab" then error({}) elseif how == "nest" then grow(30) do local q <close> = setmetatable({}, {__close = function(_, e) P("inner", name, e) end}) P(pcall(error, "n")) end end return "ignored" end}) end\n'
      +'\n'.join(fns).replace('YIELD','P("y")')+'\n'+'\n'.join(uses+co)+'\nP(v)')
# --- names: const, global declarations and named varargs, most of them errors of the compiler
def names():
    v=lambda:c('abcxyz')
    def st(d=0):
        return c([lambda:f'local {v()} <const> = {ri(1,9)}',lambda:f'local {v()} = {ri(1,9)}',lambda:f'global {v()}',lambda:f'global {v()} = {ri(1,9)}',lambda:f'global <const> {v()}',lambda:f'global {v()}, {v()} <const>',lambda:'global *',lambda:'global <const> *',lambda:f'global function {v()}() return {v()} end',lambda:f'{v()} = {v()}',lambda:f'{v()} = {ri(1,9)}',lambda:f'P({v()})',lambda:f'P({v()}, {v()})',lambda:f'local function {v()}(...{v()}) {st(d+1)} return {v()} end' if d<2 else 'P(1)',lambda:f'P(pcall(function(...{v()}) {st(d+1)} P({v()}) end, 1, nil, 3))' if d<2 else 'P(2)',lambda:f'do {st(d+1)} {st(d+1)} end' if d<2 else 'P(3)',lambda:f'for {v()} = 1, 2 do {st(d+1)} end' if d<2 else 'P(4)',lambda:f'P(pcall(function(...t) t.n = {c(["1","0","3","nil",chr(34)+"x"+chr(34),"5"])} t[1] = {ri(1,9)} P(select("#", ...)) P(...) return t[{ri(1,3)}], ... end, 7, 8))',lambda:f'{v()} = function() return {v()} end',lambda:f'global P, pcall, select, tostring'])()
    return ('global P, pcall, select\n' if p(.5) else '')+'\n'.join(st() for _ in range(ri(2,6)))
# --- mixed: an integer and a float that are equal, or next to each other, where a float cannot hold each integer. One of the
# two is always a variable: two constants are folded.
def mixed():
    s=Vars(); o=[]
    def near():
        b=c([0,0,1,2,3,-1,-5,10,2**31,2**53,2**53,2**53,-2**53,2**54,2**60,2**62,2**63,2**63,-2**63,-2**63])
        i=max(-2**63+1,min(2**63-1,b+ri(-3,3))); q=r.random(); f=float(b)
        f='-0.0' if b==0 and q<.4 else c(['math.huge','-math.huge','0/0']) if q<.15 else repr(f+c([0,0,0,1,-1,.5,-.5,2,-2,1024,-1024]))
        return (c(['math.mininteger','math.maxinteger']) if q>.95 else str(i)),f
    for _ in range(ri(2,5)):
        a,b=near(); lit=r.random()
        x,y=s.put(a,0 if lit<.5 else .9),s.put(b,.9 if lit<.5 else 0)
        for _ in range(ri(1,3)):
            l,m=(x,y) if p(.5) else (y,x)
            o.append(c([lambda:f'if {l} {c(CMP)} {m} then P("y") else P("n") end',lambda:f'if not ({l} {c(CMP)} {m}) then P("y") else P("n") end',lambda:f'P({l} {c(CMP)} {m}, {m} {c(CMP)} {l})',lambda:f'P({l} {c(AR)} {m})',lambda:f'local x = {l} x = x {c("+-*/%")} {m} P(x, x {c(CMP)} {l})',
                lambda:f'local n = 0 while {l} {c(CMP)} {m} do n = n + 1 if n > 2 then break end end P(n)',lambda:f'P(-({l}), -({m}), -({l}) {c(CMP)} {m})',lambda:f'if {l} {c(CMP)} {m} {c(["and","or"])} {m} {c(CMP)} {l} then P("y") else P("n") end'])())
    # Lua subtracts a constant 0 from -0.0 another way (docs/lua-differences.md).
    return program(re.sub(r' - 0(?![\d.])',' + 0','\n'.join(o)),s)
K=dict(mixed=mixed,expr=expr,cond=cond,loops=loops,keys=keys,maths=maths,texts=texts,steps=steps,pack=pack,utf=utf,tables=tables,strs=strs,coros=coros,close=close,names=names)
ks=kinds or list(K)
print('\n--@@@\n'.join(K[c(ks)]() for _ in range(N)))
