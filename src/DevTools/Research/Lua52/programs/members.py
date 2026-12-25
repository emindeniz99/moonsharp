# Programs that use C# objects: methods, properties, indexers, events, structs, typed delegates, and getters that call Lua.
# usage: members.py SEED COUNT, for members/ and members.lua
import random,sys
r=random.Random(int(sys.argv[1])); c=r.choice; ri=r.randint; p=lambda q:r.random()<q
class Gen:
    def __init__(s): s.v=0
    def name(s): s.v+=1; return f'v{s.v}'
    def o(s,d=0): return c(['a','b','q','t.o','t[1]','a','b']+([] if d>2 else [f'{s.o(d+1)}:Self()',f'same({s.o(d+1)})',f'({s.o(d+1)}.Next or b)',f'{s.o(d+1)}:With({s.i(d+1)})']))
    def i(s,d=0): # a small whole number; the results of Lua functions too
        if d>2 or p(.35): return c([str(ri(-9,30)),'n','n','up','#a'])
        o=s.o(d+1); i=lambda:s.i(d+1)
        return c([lambda:f'{o}.N',lambda:f'{o}.N',lambda:f'{o}.Field',lambda:f'{o}[{ri(0,9)}]',lambda:f'{o}:Add({i()})',lambda:f'{o}:Add({i()}, {i()})',lambda:f'{o}:Sum({", ".join(i() for _ in range(ri(0,5)))})',lambda:f'{o}:Sum({o}:Many({ri(0,4)}))',
            lambda:f'(num({o}.Asked))',lambda:f'{o}.Sent',lambda:f'{o}.P.X',lambda:f'{o}:Make({i()}, {i()}):Dot({o}.P)',lambda:f'add({i()}, {i()})',lambda:f'Static.Twice({i()})',lambda:f'(select({ri(1,3)}, {o}:Many(3)))',lambda:f'(select(2, {o}:TryGet({i()})))',
            lambda:f'{o}:Map({ri(0,3)}, {s.fn(d+1)})',lambda:f'apply({s.fn(d+1)}, {i()})',lambda:f'{o}:Total({{{i()}, {i()}, {i()}}})',lambda:f'{o}:Size({{{o}:Many({ri(0,4)})}})',lambda:f'num({o}:Pass({s.fn(d+1)}, {i()}))',lambda:f'({i()} + {i()}) % 1000',lambda:f'num((select(2, pcall({s.fn(d+1)}, {i()}))))',
            lambda:f'({o}.B and {i()} or {i()})',lambda:f'call({s.fn(d+1)}, {i()})',lambda:f'num((tail({s.fn(d+1)}, {i()})))',lambda:f'num(co({s.fn(d+1)}, {i()}))',lambda:f'num(sel({i()}, {o}:Add({i()}), {o}:Many(2)))'])()
    def s_(s,d=0):
        if d>2 or p(.3): return c(['"x"','"abc"','q.S'])
        return c([lambda:f'{s.o(d+1)}.S',lambda:f'join({s.s_(d+1)}, {s.s_(d+1)}):sub(1, 20)',lambda:f'{s.o(d+1)}:Over({c([s.i,s.s_,s.o])(d+1)})',lambda:f'{s.o(d+1)}:Over({s.i(d+1)}, {s.s_(d+1)})',lambda:f'tostring({s.o(d+1)})',lambda:f'({s.o(d+1)}:Texts(function(x, i) return x .. {s.i(d+2)} end)):sub(1, 30)',lambda:f'tostring({s.o(d+1)}.P + {s.o(d+1)}:Make({s.i(d+1)}, 2) * {ri(0,3)})',lambda:f'({s.s_(d+1)} .. {s.i(d+1)})'])()
    def fn(s,d=1): # number to number; may fail
        e=lambda:s.i(d+1)
        return c([lambda:f'function(n) return {e()} end',lambda:f'function(n) up = (up + 1) % 50 return n end',lambda:f'deep',lambda:f'function(n) return down({c([10,200,900])}) end',lambda:f'function(n) local x <const> = {e()} return x end' if V else f'function(n) local x = {e()} return x end',
            lambda:f'function(n) {s.st(d+1)} return {e()} end',lambda:f'function(n) if n == {ri(0,5)} then error("bad fn", 0) end return n end',lambda:f'function(...) local n = ... return ... end',lambda:f'function(n) return {s.o(d+1)}:Add(n) end',lambda:f'function(n) return add(n, 1) end',lambda:'num'])()
    def hook(s): return c([lambda:f'function(o, n) n = num(n) {s.st(2)} return {s.i(2)} end',lambda:f'function(o, n) return down({c([50,900,3000])}) end',lambda:f'function(o, n) error("bad hook", 0) end',lambda:f'function(o, n) o.Field = o.Field + 1 return o.Field end',lambda:f'function(o, n) if depth < 5 then depth = depth + 1 local ok, x = pcall(function() return o.Asked end) depth = depth - 1 return num(x) + 1 end return 0 end',
        lambda:f'function(o, n) o.Hook = nil return {s.o(2)}.N end',lambda:'function(o) return end',lambda:'nil'])()
    def st(s,d=0):
        o=s.o(d+1); i=lambda:s.i(d+1)
        l=[lambda:f'{o}.N = {i()}',lambda:f'{o}.Field = {i()}',lambda:f'{o}[{ri(0,9)}] = {i()}',lambda:f'{o}.S = {s.s_(d+1)}',lambda:f'{o}.B = {i()} > {i()}',lambda:f'{o}.Next = {s.o(d+1)}',lambda:f'{o}.Next = nil',lambda:f'{o}.P = {o}:Make({i()}, {i()})',lambda:f'do local x = {o}.P x.X = {i()} ;{o}.P = x end',
            lambda:f'{o}.Asked = {i()}',lambda:f'{o}:Nothing()',lambda:f'nothing()',lambda:f'{o}:Raise({i()})',lambda:f'{o}:Each({ri(0,3)}, function(x) up = (up + x) % 50 end)',lambda:f'up = {i()} % 50',lambda:f'P({i()}, {s.s_(d+1)})',lambda:f'P({i()})']
        return c(l)()+' '
    def top(s,d=0):
        i=lambda:s.i(0); o=s.o()
        return c([s.st,s.st,lambda:f'P({i()}, {i()}, {s.s_()})',lambda:f'P(pcall(function() {s.st()} return {i()}, {i()} end))',lambda:f'P(pcall(function() return {i()} end))',lambda:f'{o}.Hook = {s.hook()}',lambda:f'{o}.Hook = {s.hook()}',lambda:f'{o}.Typed = {s.fn()}',
            lambda:f'P(pcall(function() return {o}.{c(["Bad","Asked","Sent"])} end))',lambda:f'P(pcall(function() {o}.{c(["Bad","Asked"])} = {i()} end))',lambda:f'P(pcall(function() return {o}:Fail({i()}) end))',lambda:f'P(pcall(fail, {i()}))',lambda:f'P(pcall(function() return {o}[{ri(9,12)}] end))',
            lambda:f'for n = 1, {c([2,5,30])} do {s.st()} up = (up + {i()}) % 50 end P(up)',lambda:f'do local f = {s.fn()} {o}.Changed.add(f) {o}:Raise(2) if up % 2 == 0 then {o}.Changed.remove(f) end end' if 0 else f'do local x = {o} local f = function(n) up = (up + n) % 50 end x.Changed.add(f) x:Raise(2) x:Raise({i()}) x.Changed.remove(f) end P(up)',
            lambda:f't[{s.o()}] = {i()} P(t[{s.o()}], a == {s.o()}, {s.o()} ~= {s.o()})',lambda:f'P({o}:Many({ri(0,5)}))',lambda:f'P({o}:TryGet({i()}))',lambda:f'P({o}:Many(2), {o}:Many(3), {i()})',lambda:f'do local f = function() return {o}:Many({ri(0,4)}) end P(f()) P((f())) end',lambda:f'do local f = function(x) return {o}:Add(x) end P(f({i()}), f(1)) end',
            lambda:f'do local {", ".join(s.name() for _ in range(ri(2,6)))} = {o}:Many({ri(0,6)}) P(v{s.v}, v{s.v-1}) end',lambda:f'q = {o}',lambda:f't.o = {o}',lambda:f'if {o}.B or {i()} < {i()} then {s.st()} else {s.st()} end',lambda:f'do local ok, x = pcall(function() local z = {i()} return {o}.Asked end) P(ok, x) end',
            lambda:f'do local x, y = {o}.P, {o}:Make({i()}, {i()}) P(x + y, -x, x * 2, x == y, x:Dot(y)) end',lambda:f'do local big = {{{", ".join(i() for _ in range(ri(3,8)))}, {o}:Many(3)}} P(#big, big[1], big[#big]) end',lambda:f'P(co(function(n) coroutine.yield() return {i()} end, {i()}))'])()
V=True
def program():
    g=Gen()
    return '''local a, b, q, t, up, n, depth = Node(1), Node(2), Node(3), {}, 0, 4, 0 t.o, t[1] = Node(5), Node(6)
local function num(x) if type(x) == "number" then return x end return 7 end local function sel(...) return (select(-1, ...)) end
local function down(n) if n == 0 then return 0 end return 1 + down(n - 1) end local function deep(n) return down(300) + n end
local function co(f, x) local c = coroutine.create(f) local ok, y = coroutine.resume(c, x) if ok and coroutine.status(c) == "suspended" then ok, y = coroutine.resume(c) end return y end
P(pcall(function()
'''+'\n'.join(g.top() for _ in range(ri(5,25)))+'\nend)) P(a, b, q, a.N, b.N, q.Field, up)'
if len(sys.argv)>3 and sys.argv[3]=='5.2': V=False
print('\n--@@@\n'.join(program() for _ in range(int(sys.argv[2]))),end='')
