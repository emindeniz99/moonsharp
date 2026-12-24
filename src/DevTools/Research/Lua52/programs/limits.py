#!/usr/bin/env python3
"""limits.py SEED COUNT [kind,...]: programs for limits/, which stops them. Separated by lines "--@@@".

hold: keeps many values of one or several kinds. work: long steps in one instruction. Both put what they do into a sort, a
gsub, a metamethod, a coroutine, a pcall, a C# callback or a load. small: the programs of deep.py.
close: Lua 5.5's to-be-closed variables with such work in their handlers, at a block's end, for an error, in coroutines."""
import sys
import deep
r=deep.r; c=r.choice; ri=r.randint; p=lambda q:r.random()<q
K=1000
# (what one costs in bytes, about; the expression, with i as the number of the turn)
def one():
    n=c([10,100,K,5*K,30*K]); q=c([3,20,200])
    return c([
        (300,'{x = i, y = 2}'),(200,'{}'),(100+24*q,f'table.pack(some({q}))'),(24*q,f'{{some({q})}}'),(100+60*q,f'hashed({q}, i)'),
        (100,'function() return i end'),(250,'function() local j = i return function() i = j return keep end end'),
        (400,'string.gmatch("text" .. i, "%a")'),(150+2*n,f'string.gmatch(("t"):rep({n}) .. i, "%a")'),(2600,f'(function() local co = coroutine.wrap(function() local t = ("t"):rep({n}) .. i pcall(t:gmatch("y")) t = nil coroutine.yield() end) co() return co end)()'),(150,'("abc"):gmatch("%a")'),
        (1600,'coroutine.create(function() return i end)'),(1700,'coroutine.wrap(function() return i end)'),
        (2600,'suspended(i, 1)'),(3000+q*150,f'suspended(i, {q})'),
        (2*n,f'("x"):rep({n}) .. i'),(2*n,f'("x{{}}"):rep({n//3+1} + i % 3)'),(2*n,f'("a"):rep({n}, i % 10)'),(60,'"s" .. i'),(60,'tostring(i + 0.5)'),(50,'string.char(65 + i % 26, 66)'),
        (2*n,f'string.format("%d %s", i, ("y"):rep({n}))'),(1100,'string.format("%99.50f%99d", i, i)'),(2*n,f'(("z"):rep({n}):gsub("z", "%0", {n//2}))'),(4*n,f'(("z"):rep({n}):gsub("z", {{z = "ab"}}))'),
        (2*n,f'("ab"):rep({n//2}):upper() .. i'),(2*n,f'("ab"):rep({n//2}):reverse()'),(2*n,f'(i .. ("ab"):rep({n//2})):sub(2)'),(2*n,f'table.concat({{("q"):rep({n//2}), i, ("w"):rep({n//2})}}, ",")'),
        (3000,'load("local a = " .. i .. " return a + 1")'),(9000,'load("local t = {} t.a" .. i .. " = 1 function t.f(x) if x > 1 then return t.f(x - 1) end return {x, t} end return t")'),
        (4*n,f'load("return [[" .. ("l"):rep({n}) .. i .. "]]")'),(2*n+2000,f'load(("\\n"):rep({n}) .. "return " .. i)'),(3000+2*n,f'load("--" .. ("c"):rep({n}) .. "\\n return 1", "name" .. i)'),
        (200,f'select(2, load(("a = 1 "):rep({q}) .. " x x", "bad" .. i))'),(100,'(load("return " .. ("("):rep(300)))'),(4000,'(load(string.dump(function() return i, keep, "text" end), "d", "b"))'),(1500,'string.dump(function(a) return a + 1, "text" end)'),
        (300,'json.parse("{\\"a\\": [1, 2, " .. i .. "], \\"b\\": null}")'),(100+24*q,f'json.parse("[" .. ("1,"):rep({q}) .. "\\"t" .. i .. "\\"]")'),(20*q,f'json.serialize({{some({q})}})'),(80,'json.null()'),(2*n,f'json.serialize({{a = ("j"):rep({n})}})'),
        (80,'obj(i)'),(80,'obj(i).Name'),(300,'{obj(i), obj(i)}'),(2*n,f'obj({n}).Text'),(2*n,f'obj({n})[i]'),(2*n,f'text({n}, i)'),(100+60*q,f'list({q}, i)'),(200,'callback(i)'),(100,'obj(i).Get'),(300,'table.pack(two(i))'),
        (400,'dynamic.prepare("1 + " .. i)'),(300,'setmetatable({i}, {__index = keep})'),(150,'(select(2, pcall(error, "e" .. i)))'),(200,'(select(2, pcall(error, {i})))'),
        (400,'(select(2, xpcall(function() local z = nil + i end, function(m) return m .. i end)))'),(400,'(select(2, xpcall(function() error("t") end, debug.traceback)))'),(5000,'(select(2, xpcall(function() deep(40, error) end, debug.traceback)))'),
        (60,'os.date("!%Y", i * 1e6) .. i'),(100,'bit32.band(i, 7) + 0.5'),(300,'nested(3)'),(120*q,f'nested({q})'),(100,'print'),(100,'i'),(100,'"same"'),(100,'math.floor'),
        (200,'varargs(i, nil, "v" .. i)'),(24*q+200,f'varargs(some({q}))'),(300,'ipairs({i})'),(64+2*n,f'(("k"):rep({n}) .. i):rep(1)'),(2*n,f'("%s"):format(setmetatable({{}}, {{__tostring = function() return ("t"):rep({n}) .. i end}}))'),
    ])
def store():
    return c(['keep[#keep + 1] = V','keep[#keep + 1] = V','keep[i] = V','keep["k" .. i] = V','keep[i * 3 + 0.5] = V','table.insert(keep, V)','rawset(keep, i, V)','keep = {keep, V}','do local v = V if v ~= nil then keep[v] = i end end','local v = V keep[#keep + 1] = function() return v end','keep[n - i + 1] = V','keep[#keep + 1] = V if i % 7 == 0 then keep[i // 2 + 1] = nil end'.replace('i // 2','math.floor(i / 2)'),
        'obj(1).Kept = V keep[#keep + 1] = V','other[1] = V keep[i] = other[1]','keep[#keep + 1], other[1] = V, i','local a, b = V, V keep[i] = {a, b}'])
def loop():
    cost,v=one(); n=max(1,min(c([1,30,300,3000,30000,200000]),int(c([.1,1,3,10,30])*1e6/(cost+30))))
    if 'load(' in v: n=min(n,3000) # a Script keeps each chunk
    s=store()
    return c([f'for i = 1, {n} do local n = {n} {s.replace("V",v)} end']*4+[f'local i, n = 0, {n} while i < n do i = i + 1 {s.replace("V",v)} end',f'local n = {n} local function go(i) if i > n then return end {s.replace("V",v)} return go(i + 1) end go(1)',f'local n = {min(n,150)} local function go(i) if i > n then return 0 end {s.replace("V",v)} return 1 + go(i + 1) end P(go(1))'])
def text(): return c(['("ab"):rep(N)','("a"):rep(N)','(" "):rep(N)','("a b,c;"):rep(N / 6)','("\\n"):rep(N)','("%"):rep(N)','("\\"\\\\"):rep(N / 2)','("\\195\\169"):rep(N / 2)']).replace('N',str(c([K,20*K,200*K,1000*K,3000*K])))
def array(): return c(['ints(N)','texts(N)','mixed(N)','hashed(N, 1)','holes(N)']).replace('N',str(c([100,3*K,30*K,200*K])))
def heavy():
    # Not a load of all of s: when the error quotes it, the array pool of .NET keeps a buffer of that length.
    return c([
        f'local s = {text()} P(#s:upper(), #s:lower(), #s:reverse(), s == s .. "", s < s .. "b", #(s .. s))',
        f'local s = {text()} P(s:find("{c([".-.-.-x","(a*)*x","[^x]*x","%s*$","a-b-a-b-$","%b()","%f[%w]x",".*.*x","(.)(.)%2%1x"])}"))',
        f'local s = {text()} P(#s:gsub("{c(["a",".","%w+","","a*","(a)(b)","[ab]"])}", {c([chr(34)+"%0%0"+chr(34),chr(34)*2,"{a = 1}","string.upper","function(x) return x end"])}))',
        f'local s, n = {text()}, 0 for w in s:gmatch("{c([".","%w+","()","a-b","[^,]*"])}") do n = n + 1 end P(n)',
        f'local s = {text()} P(s:byte(-1), #{{s:byte(1, 5000)}}, #s:format(), pcall(tonumber, s))'.replace('#s:format()','#("%q"):format(s)'),
        f'local s = {text()} local t = {{}} for i = 1, {ri(1,60)} do t[s .. i] = i end P(next(t) ~= nil, t[s .. 3])',
        f'local s = {text()} .. "" local t = {{[s] = 1}} for i = 1, {c([10,300,3000])} do t[s] = t[s] + 1 rawset(t, s, rawget(t, s)) end P(t[s])',
        f'local s = {text()} local k = setmetatable({{}}, {{__index = setmetatable({{}}, {{__index = setmetatable({{}}, {{__index = {{}}}})}})}}) for i = 1, {c([10,300])} do if k[s] then P(1) end end',
        f'local s = {text()} P(pcall(load, s:sub(1, 20000)), load("return " .. ("1 + "):rep({c([10,150,3000])}) .. "1") ~= nil) P(load("--" .. s)) P(#(json.serialize({{s}})))',
        f'local s = {text()} local f, e = load("x = [==[" .. s .. "]==] y = " .. s:sub(1, 1000)) P(type(f), e and #e)',
        f'P(load(("local a = {{1, 2, x = 3}} "):rep({c([10,150,5000])})) ~= nil, load(("f(function() return 1 end) "):rep({c([10,3000,20000])})) ~= nil)',
        f'local t = {array()} pcall(table.sort, t, {c(["nil","function(a, b) return tostring(a) < tostring(b) end","function(a, b) return a > b end","function() return true end"])}) P(#t)',
        f'local t = {array()} P(#t, pcall(function() return #table.concat(t, ", ") end))',
        f'local t = {array()} for i = 1, {c([10,1000])} do table.insert(t, 1, i) end for i = 1, {c([10,500])} do table.remove(t, 1) end P(#t, t[1])',
        f'local t, n = {array()}, 0 for k, v in {c(["pairs","next,"]).replace(",", "")}{c([""])}(t) do n = n + 1 end P(n)'.replace('in next(t)','in next, t'),
        f'local t = {array()} for k in pairs(t) do t[k] = nil end for i = 1, {c([10,2000])} do if next(t) then P("left") end end P(#t)',
        f'local t = {array()} P(pcall(function() return select("#", table.unpack(t, 1, {c([200,20*K,900*K])})) end))',
        f'local t = {array()} P(pcall(function() return #json.serialize(t) end)) local ok, u = pcall(function() return json.parse(json.serialize(t)) end) P(ok, type(u))',
        f'local t = {array()} for i = 1, {c([10,300,3000])} do local x = #t t[x + 1] = 1 t[x + 1] = nil end P(#t)',
        f'local s = {text()} for i = 1, {c([10,200])} do local a = s .. i local b = a:sub(2) if a == b then P(1) end end P(#s)',
        f'local s = "" for i = 1, {c([100,3000])} do s = s .. ("w"):rep({c([1,100,1000])}) end P(#s)',
        f'local t = {{}} for i = 1, {c([100,3000])} do t = {{t}} end P(pcall(json.serialize, t)) P(#(tostring(t)) > 0)',
        f'P(pcall(string.rep, "ab", {c(["1e6","1e7","1e9","1e15"])})) P(pcall(string.rep, "", 1e9)) P(#("x"):rep({c([10,100000])}, ("y"):rep({c([1,50])})))',
        f'for i = 1, {c([10,1000,20000])} do local ok, e = pcall(error, i) if e ~= i then P(e) end end P("errors")',
        f'local function f(...) return select("#", ...) end for i = 1, {c([10,500])} do f(some({c([100,5000])})) end P(f(some(100)))',
        f'local function r(n) return n == 0 and 0 or 1 + r(n - 1) end P(pcall(r, {c([100,5000,100000,1e9])}))',
        f'local function r(n) return (("x"):gsub("x", function() return r(n + 1) end)) end P(pcall(r, 1))',
        f'local n = 0 for i = 1, {c([1000,100000,2000000])} do n = n + i % 7 end P(n)',
        f'P(#{c(["obj(1):Long","text"])}({c([100,100000])}, 1))',
        f'for i = 1, {c([10,300])} do local co = coroutine.wrap(function() for j = 1, 30 do coroutine.yield(j) end end) for j = 1, 30 do co() end end P("co")',
        'collectgarbage() collectgarbage("collect") P("gc")',f'for i = 1, {c([3,40])} do collectgarbage() end P("gc")',
    ])
def inside(b):
    "the block b somewhere that its error, its stop and its memory have to get out of"
    return c([lambda:f'do {b} end',lambda:f'do {b} end',lambda:f'P(pcall(function() {b} end))',lambda:f'P((pcall(function() {b} end)))',lambda:f'for try = 1, 3 do P((pcall(function() {b} end))) end',
        lambda:f'P(xpcall(function() {b} error("x", 0) end, function(m) P("handler") return "h" end))',lambda:f'P(xpcall(function() error("x", 0) end, function(m) {b} return "h" end))',
        lambda:f'do local co = coroutine.wrap(function() coroutine.yield(1) {b} coroutine.yield(2) return 3 end) P(co(), co(), co()) end',lambda:f'do local co = coroutine.create(function() {b} coroutine.yield(1) end) P((coroutine.resume(co))) P(coroutine.status(co)) keep.co = co end',
        lambda:f'do local once local t = {{3, 1, 2}} P(pcall(table.sort, t, function(a, b) if not once then once = true {b} end return a < b end)) end',
        lambda:f'P(("ab"):gsub("a", function() {b} return "c" end))',lambda:f'P(#setmetatable({{}}, {{__len = function() {b} return 4 end}}))',lambda:f'P(setmetatable({{}}, {{__index = function(t, k) {b} return k end}}).x)',
        lambda:f'P(setmetatable({{}}, {{__lt = function() {b} return true end}}) < {{}})',lambda:f'P(1 .. setmetatable({{}}, {{__concat = function() {b} return "c" end}}))',lambda:f'P(tostring(setmetatable({{}}, {{__tostring = function() {b} return "s" end}})))',lambda:f'for k in pairs(setmetatable({{}}, {{__pairs = function() {b} return next, {{7}} end}})) do P(k) end',
        lambda:f'P(call(function(x) {b} return x end, 1))',lambda:f'P(pcall(call, function(x) {b} return x end, 1))',lambda:f'P(call2(function(x) {b} return x end, 1))',lambda:f'P(call(pcall, function() {b} end))',
        lambda:f'P(load(function() if once then once = nil return nil end once = true {b} return "return 5" end)())',lambda:f'P(pcall(load([==[ {b} return 6 ]==], "in", "t", env)))',
        lambda:f'do local function r(n) if n > 0 then return 1 + r(n - 1) end {b} return 0 end P(r({c([10,150,3000])})) end'])()
SETUP='''local env = env keep, other = {}, {} once = nil
local function some(n) return table.unpack(range, 1, n) end
local function hashed(n, i) local t = {} for k = 1, n do t["k" .. k] = i end return t end local function ints(n) local t = {} for i = 1, n do t[i] = (i * 7919) % 10007 end return t end
local function texts(n) local t = {} for i = 1, n do t[i] = "t" .. (i * 7919) % 10007 end return t end local function mixed(n) local t = {} for i = 1, n do t[i] = i % 3 == 0 and "m" .. i or i end return t end
local function holes(n) local t = {} for i = 1, n do t[i] = i end for i = 1, n - 1, 2 do t[i] = nil end return t end
local function deep(n, f) if n == 0 then return f("deep") end local a = deep(n - 1, f) return a end local function nested(n) local t = {} for i = 1, n do t = {t} end return t end
local function varargs(...) local a = ... return function() return a end end
local function suspended(i, n) local function go(d, a) if d == 0 then coroutine.yield(i) else return 1 + go(d - 1, a) end end local co = coroutine.create(go) coroutine.resume(co, n, i) return co end
'''
def finish(o): return SETUP+'\n'.join(o)+'\nlocal n = 0 for k in next, keep do n = n + 1 end P("end", n, #keep) return "done"'
def hold():
    o=[]
    for _ in range(ri(1,3)):
        b=' '.join(f'do {loop()} end' for _ in range(c([1,1,1,2])))
        if p(.3): b=inside(b)
        o.append(inside(b))
        if p(.3): o.append(c(['keep = {}','P("kept", type(keep))','keep = {} collectgarbage()','other = keep keep = {}']))
    return finish(o)
def work(): return finish([inside(heavy() if p(.8) else inside(heavy())) for _ in range(ri(1,3))])
def small(): return deep.K[c([k for k in deep.K])]()
def close():
    "Lua 5.5: work and memory inside __close, which runs at a block's end, for an error and from coroutine.close, and not after a stop"
    def b(): return heavy() if p(.6) else f'do {loop()} end'
    def one():
        n=c([3,5,7])
        return c([
            lambda:f'do local x <close> = setmetatable({{}}, {{__close = function() P("closing") {b()} P("closed") end}}) P("body") end',
            lambda:f'do local x <close> = setmetatable({{}}, {{__close = function() P("closed") end}}) local y <close> = setmetatable({{}}, {{__close = function() {b()} end}}) {b()} end',
            lambda:f'P(pcall(function() local x <close> = setmetatable({{}}, {{__close = function(_, e) P("closing", e) {b()} error("from close", 0) end}}) error("body", 0) end))',
            lambda:f'for i in function(_, i) if i < 3 then return i + 1 end end, nil, 0, setmetatable({{}}, {{__close = function() {b()} P("loop closed") end}}) do P(i) if i == 2 then break end end',
            lambda:f'do local co = coroutine.create(function() local x <close> = setmetatable({{}}, {{__close = function() {b()} P("in close") end}}) coroutine.yield(1) end) P(coroutine.resume(co)) P(coroutine.close(co)) end',
            lambda:f'do local co = coroutine.wrap(function() local x <close> = setmetatable({{}}, {{__close = function() P("dies") {b()} end}}) coroutine.yield(1) error("in co", 0) end) P(co()) P(pcall(co)) end',
            lambda:f'do local function f(d) local x <close> = setmetatable({{}}, {{__close = function() if d < {n} then f(d + 1) end end}}) return (("ab"):gsub(".", function() if d < {n} then f(d + 1) end end)) end P(f(1)) end',
            lambda:f'do local function f(d) local x <close> = setmetatable({{}}, {{__close = function() if d < {n} then pcall(f, d + 1) end end}}) if d < {n} then f(d + 1) end if d == {n} then {b()} end error("deep", 0) end P(pcall(f, 1)) end',
            lambda:f'do local function f(d) local x <close> = setmetatable({{}}, {{__close = function() P("x", d) end}}) if d > 0 then return call(f, d - 1) end {b()} end f({c([3,30])}) end'])()
    return finish([inside(one()) if p(.5) else one() for _ in range(ri(1,3))])
def calls():
    "calls of every kind, deep enough that the call stack or the value stack grows in the middle of one. '--calls' asks limits for many limits"
    def callee():
        "a function or an object that calls: f(n) goes n deep"
        go=lambda:c(['f(n - 1)','f(n - 1)','f(n - 1, n, nil)','f(n - 1, ...)','(f(n - 1))'])
        body=c([lambda:f'return {go()}',lambda:f'return 1 + (tonumber({go()}) or 0)',lambda:f'local x = {go()} return x',lambda:f'local ok, x = pcall(f, n - 1) return x',lambda:f'return id({go()})',lambda:f'return {go()}, n',lambda:f'local t = {{{go()}}} return t[1]',lambda:f'return n .. "", {go()}',
            lambda:f'local s = 0 for x in it, n do s = s + (tonumber(x) or 0) end return s',lambda:f'return setmetatable({{}}, {{__index = function(_, k) return {go()} end}}).x',lambda:f'return -setmetatable({{}}, {{__unm = function() return {go()} end}})',lambda:f'return (setmetatable({{}}, {{__eq = function() return {go()} end}}) == setmetatable({{}}, getmetatable({{}}) or {{}}))',
            lambda:f'return chain({ri(1,3)}, function(...) return {go()} end)(1, 2)',lambda:f'return select(2, 1, {go()})',lambda:f'local a, b = ... f(n - 1, a) return b'])()
        args=c(['','','','local '+', '.join(f'v{i}' for i in range(c([10,60,150])))+' = n, n ','local big = {n, n, n} '])
        end_=c(['if n <= 0 then return 0 end ']*4+['']) # some never end
        return f'function(n, ...) {end_}{args}{body} end'
    o=[]
    for _ in range(ri(1,3)):
        kind=c([0,0,1,2,3,4,5,6]); depth=c([3,40,200,1000,5000,30000,200000])
        o.append('do local f '+[f'f = {callee()} local it = function(n, k) k = (k or 0) + 1 if k < 3 then f(n - 1) return k end end',
            f'local g = {callee()} f = setmetatable({{}}, {{__call = function(self, ...) return g(...) end}}) local it = f',
            f'local g = {callee()} f = chain({ri(1,4)}, function(...) return g((select(-1, 0, ...))) end) local it = chain(2, function() end)',
            f'local t = setmetatable({{}}, {{}}) getmetatable(t).__call = function(f, ...) {c(["return f()","return 1 + f()","local x = f() return x","return f(...)","return f(1, ...)","return pcall(f)","return f, f()","for x in f do end","return (f())","return {f()}"])} end f = t local it = t',
            f'local g = {callee()} f = function(n, ...) return g(n, ...) end local it = g',
            f'local g = {callee()} f = setmetatable({{}}, {{__call = function(self, n, ...) return g(n, ...) end}}) local it = function(n, k) if not k then return f(n - 1) or 1 end end',
            f'local n = 0 f = setmetatable({{}}, {{__call = chain({ri(0,3)}, function(...) n = n + 1 if n < {depth} then return f(...) end return ... end)}}) local it = f'][kind]
            +' '+c([f'P(type((f({depth}))))',f'P(select("#", pcall(f, {depth})))',f'P((pcall(function() for x in f, {depth} do break end end)))',f'local co = coroutine.wrap(function(...) coroutine.yield(1) return f(...) end) co({depth}) P(type((co({depth}))))',f'for i = 1, 3 do P((pcall(f, {depth}))) end',f'P(#{{f({depth}), f(2)}})',f'P(type(tostring(f({depth}))))'])+' end')
    return '--calls\nlocal function id(...) return ... end local function chain(n, f) for i = 1, n do f = setmetatable({}, {__call = f}) end return f end\n'+'\n'.join(inside(x) if p(.2) else x for x in o)
KINDS=dict(hold=hold,work=work,small=small,close=close,calls=calls)
if __name__=='__main__':
    ks=sys.argv[3].split(',') if len(sys.argv)>3 else list(KINDS)
    print('\n--@@@\n'.join(KINDS[c(ks)]() for _ in range(int(sys.argv[2]))))
