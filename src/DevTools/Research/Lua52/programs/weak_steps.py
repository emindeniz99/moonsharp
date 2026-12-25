# Objects that refer to each other, some through weak tables, in steps with a collection after each: for weak/ and weak_steps.lua.
# usage: weak_steps.py SEED COUNT
import random,sys
r=random.Random(int(sys.argv[1])); c=r.choice; ri=r.randint; p=lambda q:r.random()<q
SETUP='''function NAME(x) if type(x) == "table" then return x.n or "?" elseif type(x) == "function" then return "f" .. x(true) elseif type(x) == "thread" then return "co" end return tostring(x) end
function SHOW() for i = 1, #W do local o, count = {}, 0 for k, v in pairs(W[i]) do count = count + 1 o[count] = NAME(k) .. "=" .. NAME(v) end table.sort(o) P(i .. " " .. count .. " " .. table.concat(o, " ")) end end
function CLOSURE(y, s) return function(name) if name then return s end return y end end
function WAITS(y) local co = coroutine.create(function(z) local held = z coroutine.yield() return held end) coroutine.resume(co, y) return co end
O, W, S = {}, {}, {}'''
def program():
    n=ri(3,16); m=ri(1,4); count=[n]; big=c([0,0,0,40,300])
    o=lambda:f'O[{ri(1,n)}]'; w=lambda:f'W[{ri(1,m)}]'
    have=lambda x,s:f'if {" and ".join(x)} then {s} end'
    def new():
        i=ri(1,n); count[0]+=1; return f'if not O[{i}] then O[{i}] = {{ n = "o{count[0]}" }} end'
    def two(s):
        a,b=o(),o(); return have([a,b],s(a,b))
    def value(b): return c([b,b,b,f'{{ n = "to" .. {b}.n, {b} }}',f'CLOSURE({b}, {b}.n)','1','"s"','true'])
    link=lambda:c([lambda:two(lambda a,b:f'{a}.a = {b}'),lambda:two(lambda a,b:f'{a}.b = {b}'),lambda:two(lambda a,b:f'{a}[{b}] = {b}'),lambda:two(lambda a,b:f'{a}.f = CLOSURE({b}, "x")'),lambda:two(lambda a,b:f'{a}.co = WAITS({b})'),
        lambda:two(lambda a,b:f'setmetatable({a}, {{ of = {b} }})'),lambda:(lambda a:have([a],f'{a}.a = nil {a}.b = nil'))(o()),lambda:(lambda a:have([a],f'{a}.w = {w()}'))(o()),lambda:f'S.x = {o()}',lambda:'S.x = nil'])()
    entry=lambda:c([lambda:two(lambda a,b:f'{w()}[{a}] = {value(b)}'),lambda:two(lambda a,b:f'{w()}[{a}] = {value(a)}'),lambda:(lambda a:have([a],f'{w()}[{ri(1,12)}] = {value(a)}'))(o()),lambda:(lambda a:have([a],f'{w()}["k{ri(1,5)}"] = {value(a)}'))(o()),
        lambda:(lambda a:have([a],f'{w()}[{a}] = nil'))(o()),lambda:f'{w()}[{ri(1,12)}] = nil',lambda:two(lambda a,b:f'{w()}[{{ n = "lost" }}] = {a}'),lambda:f'{w()}[{ri(1,m)}] = {w()}',lambda:(lambda a:have([a],f'{w()}[{a}] = CLOSURE({{ {a} }}, "y")'))(o())])()
    mode=lambda i:f'setmetatable(W[{i}], {c(["{ __mode = %s }"%c([chr(34)+"k"+chr(34),chr(34)+"v"+chr(34),chr(34)+"kv"+chr(34)]) for _ in range(6)]+["nil"])})'
    steps=[SETUP+f'\nfor i = 1, {m} do W[i] = {{}} end '+' '.join(mode(i+1) for i in range(m))+(f' for i = 1, {big} do W[1][{{ n = "g" }}] = i W[1]["s" .. i] = {{ n = "h" }} end' if big else '')]
    for _ in range(ri(2,7)):
        s=[new() for _ in range(ri(1,n))]+[c([link,link,entry,entry])() for _ in range(ri(3,20))]
        if p(.15): s.append(mode(ri(1,m)))
        if p(.7): s+=[f'O[{i}] = nil' for i in r.sample(range(1,n+1),ri(1,n))]
        steps+=['\n'.join(s),'SHOW()']
    return '\n--@@\n'.join(steps)
print('\n--@@@\n'.join(program() for _ in range(int(sys.argv[2]))),end='')
