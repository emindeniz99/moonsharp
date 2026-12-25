# tracebacks.py SEED COUNT: coroutines that die of an error below random calls, pcalls, yields, metamethods and library
# functions that call back, each with debug.traceback(co) afterwards. Lua 5.2.4 prints the same, but for a line of yield:
#   python3 tracebacks.py 1 400 > t.lua; f() { sed "/in function 'yield'/d; s/CLR-call/C-call/"; }
#   diff <(lua5.2 t.lua | f) <(LUA_LOCATIONS=1 dotnet msrun.dll t.lua | f)
import random,sys
r=random.Random(int(sys.argv[1])); n=int(sys.argv[2])
def body(d):
    k=r.randrange(13) if d<6 else r.randrange(5)
    if k==0: return "error('e')"
    if k==1: return "local t = nil t.x = 1"
    if k==2: return "local t = {} local v = t.x.y"
    if k==3: return "string.rep()"
    if k==4: return "local v = {} + 1"
    b=body(d+1); f="local function g%d(a, b)\n%s\nend\n"%(d,b); g="g%d"%d
    pre="pcall(function()\n%s\nend)\n"%body(d+2) if r.random()<.3 else ""
    if r.random()<.2: pre+="coroutine.yield(1)\n"
    c={5:"%s() local z = 1"%g,6:"local t = { m = %s } t:m() local z = 1"%g,7:"table.sort({ 1, 2 }, %s) local z = 1"%g,8:"local v = ('ab'):gsub('a', %s)"%g,
       9:"local v = setmetatable({}, { __index = %s }).x"%g,10:"local v = setmetatable({}, { __add = %s }) + 1"%g,11:"for i in %s do end"%g,12:"setmetatable({}, { __newindex = function(t, k) %s() local z = 1 end }).x = 1"%g}[k]
    return f+pre+c
for i in range(n):
    print("do local co = coroutine.create(function()\n%s\nend)\nlocal ok, e repeat ok, e = coroutine.resume(co) until coroutine.status(co) == 'dead'\nprint(%d, ok, e) print(debug.traceback(co)) end"%(body(0),i))
