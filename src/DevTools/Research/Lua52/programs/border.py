# Programs that go between Lua and C# in every expression: border.py SEED COUNT (KIND is ignored)
# modes/Border.cs has the C# side. LUA_VERSION=5.5 adds integers' operators and <close>.
import os,random,sys
r=random.Random(int(sys.argv[1])); N=int(sys.argv[2]); c=r.choice; ri=r.randint; p=lambda q:r.random()<q
V55=os.environ.get('LUA_VERSION')=='5.5'
V=['a','b','d','e','u','w']                     # locals; u and w are also upvalues of the closures
num=lambda:c(['1','2','3','7','0','-2','10','100','a','b','n','#t','t[1]','t[2]'])
def ex(d=2):
    "an expression with one value or several"
    if d<=0: return c([num(),c(V),'o','q','"s"','nil','true','o.N','o.S','t.x','q.N'])
    e=lambda:ex(d-1); i=lambda:it(d-1); o=lambda:ob(d-1); f=lambda:fn(d-1)
    return c([i,i,o,lambda:f'{o()}.{c(["N","D","Odd","S","O","V","Field","Next","None"])}',lambda:f'{o()}.{c(["N","D","S","O","V","Next"])}',lambda:f'{o()}[{i()}]',lambda:f'{o()}.List[{ri(0,2)}]',lambda:f'#{o()}',
      lambda:f'{o()}.Add({i()}, {i()})',lambda:f'{o()}.Half({i()})',lambda:f'{o()}:Text("t", {ri(1,9)})',lambda:f'{o()}:Text("t")',lambda:f'{o()}:Many({ri(0,5)})',lambda:f'{o()}.Many({c([0,1,2,60,255])})',
      lambda:f'{o()}.Over({e()})',lambda:f'{o()}.Over({i()}, {e()})',lambda:f'{o()}:Try({i()}, nil, "z")',lambda:f'{o()}.Long({i()})',lambda:f'{o()}:Call({f()}, {e()}, {e()})',lambda:f'{o()}:Say({ri(1,9)})',lambda:f'{o()}:Ask({i()})',
      lambda:f'{o()}.Each(function(x) w = x return x * 2 end, {ri(0,5)})',lambda:f'({o()} .. {c([chr(34)+"x"+chr(34),"1",o()])})',lambda:f'({o()} {c(["<","<=","==","~=",">"])} {o()})',lambda:f'{o()}({i()})',lambda:f'tostring({o()})',
      lambda:f'fi({i()})',lambda:f'fd({i()}, {i()})',lambda:f'fs({c([chr(34)+"q"+chr(34),"o.S",i()])})',lambda:f'fb({e()})',lambda:f'fv({i()})',lambda:'nothing()',lambda:f'(nothing())',lambda:f'same({e()}, {e()})',lambda:f'same({e()})',lambda:f'(same({e()}, {e()}))',lambda:'same()',
      lambda:f'count({e()}, {e()})',lambda:f'count({e()})',lambda:f'last({e()}, {e()})',lambda:f'tail({f()}, {e()}, {e()})',lambda:f'tail(same, {e()})',
      lambda:f'pcall({c(["same","fi","fail","tail","o.Add","last","nothing"])}, {e()})',lambda:f'pcall(function(...) return {e()} end, {e()})',lambda:f'select({ri(1,3)}, {e()}, {e()}, {e()})',lambda:f'({e()} and {e()})',lambda:f'({e()} or {e()})',lambda:f'not {e()}',
      lambda:f'{{{e()}, {e()}}}',lambda:f'{{x = {e()}, {e()}}}',lambda:f'#{{{e()}}}',lambda:f'({f()})({e()})',lambda:'...',lambda:f't.x',lambda:f't[{i()}]',lambda:f'u',lambda:f'mt.k',lambda:f'(mt + {i()})',lambda:f'#mt',lambda:f'({e()} == {e()})']
      +([lambda:f'({i()} // 3)',lambda:f'({i()} & 7)',lambda:f'({i()} << 2)',lambda:f'~{i()}'] if V55 else []))()
def it(d):
    "a number, mostly"
    if d<=0: return num()
    i=lambda:it(d-1); o=lambda:ob(d-1)
    return c([num,num,lambda:f'({i()} {c("+-*")} {i()})',lambda:f'fi({i()})',lambda:f'{o()}.N',lambda:f'{o()}.Field',lambda:f'{o()}.Add({i()}, {i()})',lambda:f'({o()} * {i()})',lambda:f'({o()}[{ri(1,3)}] + {i()})',lambda:f'({o()}.N + {o()}.N)',lambda:f'#{o()}',lambda:f'(fd({i()}, 2) - {i()})',lambda:f'{o()}({i()})'])()
def ob(d):
    if d<=0: return c(['o','o','q'])
    o=lambda:ob(d-1)
    return c([lambda:'o',lambda:'q',lambda:f'{o()}.Next',lambda:f'{o()}:Self()',lambda:f'({o()} + {it(d-1)})',lambda:f'(-{o()})',lambda:f'({o()} + {o()})',lambda:f'(last({o()}))',lambda:f'obj({it(d-1)})'])()
def fn(d): return c([lambda:f'function(...) return {ex(d)} end',lambda:f'function(x, y) u = x return {ex(d)}, y end',lambda:f'function(x) {c(V[4:])} = {ex(d)} end',lambda:'f',lambda:f'function(...) local x, y = ... return {ex(d)}, x, ... end'])()
def vs(n): return ', '.join(r.sample(V,n))
def st(d=2):
    e=lambda:ex(2); b=lambda:' ; '.join(st(d-1) for _ in range(ri(1,2))) if d>0 else f'P({ex(1)})'
    return c([lambda:f'P({e()})',lambda:f'P({e()}, {e()})',lambda:f'{c(V)} = {e()}',lambda:f'{vs(2)} = {e()}',lambda:f'{vs(3)} = {e()}, {e()}',lambda:f'local {vs(2)} = {e()} P({c(V)}, {c(V)})',
      lambda:f'{ob(1)}.{c(["N","Field"])} = {it(1)}',lambda:f'{ob(1)}.V = {e()}',lambda:f'{ob(1)}.S = "{c("xyz")}"',lambda:f'{ob(1)}[{ri(1,4)}] = {it(1)}',lambda:f't.x, o.V, {c(V)} = {e()}, {e()}, {e()}',lambda:f't[{ri(1,3)}] = {e()}',lambda:f'mt.k = {e()}',
      lambda:f'{ob(1)}:Do({fn(1)})',lambda:f'fv({it(1)})',lambda:'nothing()',lambda:f'{ob(1)}.Say({ri(1,5)})',lambda:f'if {e()} then {b()} else {b()} end',lambda:f'for i = {ri(0,2)}, {it(1) if p(.3) else ri(2,5)} do if i > 6 then break end n = i {b()} end',
      lambda:f'for k, v in same(next, {{{e()}, {ri(1,9)}}}) do P(k, v) {b()} end',lambda:f'P(pcall(function(...) {b()} ; return {e()} end, {e()}))',lambda:f'P((function(...) {b()} ; return {e()} end)({e()}, {e()}))',lambda:f'do local h = function(n, s) w = n u = s {b()} end o.Said.add(h) P(o:Say({ri(1,5)})) o.Said.remove(h) end',
      lambda:f'do local h = function(x) u = x return {it(1)} end o.Asked.add(h) P(pcall(o.Ask, {ri(1,5)})) o.Asked.remove(h) end',lambda:f'for a in o.List do {b()} end' if 0 else f'P(o.List.Count, {e()})',
      lambda:f'do local co = coroutine.wrap(function(...) {b()} local x = coroutine.yield({e()}) {b()} ; return x, {e()} end) P(pcall(co, {e()})) P(pcall(co, {e()})) end',lambda:f'P(select("#", {e()}))',lambda:f'P(pcall(function() return o.Bad end))',lambda:f'hook(g, {ri(1,5)})',lambda:f'while o.N < {ri(1,4)} do o = o.Next B() end']
      +([lambda:f'do local z <close> = setmetatable({{}}, {{__close = function() {b()} end}}) {b()} end',lambda:f'do gx = nil global * global gx = {e()} {vs(2)} = {e()}, gx P(gx, {c(V)}) ; {b()} end',lambda:f'do gx, gy = nil global * global gx, gy = {e()}, {e()} {c(V)} = {ri(1,9)} P(gx, {c(V)}, gy) end'] if V55 else []))()
def program():
    return f'''local a, b, d, e, n = ...
local u, w, o, q = {ri(1,9)}, "w", obj({ri(0,5)}), obj({ri(-3,9)}) b, n = {ri(1,5)}, 1 a = {ri(1,5)}
local function grow(d) if d == 0 then return 0 end local a, b, c = d, d, d return 1 + grow(d - 1) end
local function g(name, k) {c(['grow(30)','grow(k % 60)','grow(120)','local x = grow(20) w = name','u = k grow(8)','grow(5) t = same(nil, k)' if 0 else 'grow(200)'])} end
local t = {{4, 5, 6, x = "x"}} local mt = setmetatable({{}}, {{__index = o.{c(["Self","Add"]) if 0 else "Self"}, __add = same, __len = count, __newindex = function(t, k, v) rawset(t, k, v) end}})
mt = setmetatable({{}}, {{__index = function(_, k) return fi(4), k end, __add = last, __len = count, __newindex = fail}})
local f = function(...) return {ex(1)}, ... end
hook(g, {ri(1,4)})
'''+'\n'.join('P(pcall(function(...) '+' ; '.join(st() for _ in range(ri(1,3)))+f' ; return {ex()} end, {ex(1)}, {ex(1)}))' for _ in range(ri(3,7)))+'\nreturn o.N, a, b, d, e, u, w'
print('\n--@@@\n'.join(program() for _ in range(N)))
