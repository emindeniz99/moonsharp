# chunks.py SEED COUNT: random programs of 3 to 8 functions that call each other, one string per function, for chunks.lua,
# which can load each into a chunk of its own: results, varargs, pcall, coroutines, metamethods,
# tail calls, errors of library functions and iterators across chunks.
import random,sys
R=random.Random(int(sys.argv[1])); N=int(sys.argv[2])
def val(ps): return R.choice(ps+['1','2.5','"s"','nil','true','x','#tostring(x)'])
def call(k,ps,d=0):
    j=R.randrange(k) if k else None
    if j is None or R.random()<.08: return R.choice(['next({10, 20}, 1)','string.rep(x)','string.rep("a", {})','select("#",...)','math.max(3,1)','table.unpack({1,2,3})','("abc"):byte(1,-1)','...'])
    a=[val(ps) for _ in range(R.randrange(4))]
    if d<2 and R.random()<.35: a.append(call(k,ps,d+1))
    if R.random()<.15: a.append('...')
    c='f%d(%s)'%(j,', '.join(a)); r=R.random()
    if r<.12: c='pcall(f%d%s)'%(j,''.join(', '+x for x in a))
    elif r<.18: c='xpcall(f%d, h%s)'%(j,''.join(', '+x for x in a))
    elif r<.24: c='coroutine.wrap(f%d)(%s)'%(j,', '.join(a))
    elif r<.28: c='setmetatable({}, {__call=f%d})(%s)'%(j,', '.join(a))
    elif r<.32: c='setmetatable({}, {__index=f%d}).k'%j
    elif r<.44:
        e,x=R.choice([('__add','%s + 1'),('__sub','2 - %s'),('__unm','-%s'),('__len','#%s'),('__concat','%s .. "x"'),('__lt','%s < 1'),('__le','2 <= %s'),('__pow','%s ^ 2'),('__index','%s[1]')])
        c='('+x%('setmetatable({}, {%s=f%d})'%(e,j))+')'
    return c
# Moves the addresses: two functions in chunks of their own must not depend on having different ones.
def padding(): return ' '.join(R.choice(['local p','local p = 1','local p = x','local p = -1 local q = -p','x = x']) for _ in range(R.randrange(8)))
def body(k):
    ps=['a','b'][:R.randrange(3)]; out=[]
    if k and R.random()<.2: out.append('local t = setmetatable({}, {__newindex=f%d}); t.k = %s; out(x, t.k)'%(R.randrange(k),val(ps)))
    out[:0]=[p for p in [padding()] if p]
    for _ in range(R.randrange(1,5)):
        r=R.random(); c=call(k,ps)
        if r<.2: out.append('local p, q, r = %s; x = q'%c)
        elif r<.35: out.append('out(%s)'%c)
        elif r<.5: out.append('local t = { %s }; out(#t, t[1])'%c)
        elif r<.6: out.append('if %s then x = 1 else x = 0 end'%(c if c!='...' else '(...)'))
        elif r<.7: out.append('for i = 1, 3 do x = (%s) end'%c)
        elif r<.78: out.append('if coroutine.running() and coroutine.isyieldable == nil then out(select(2, coroutine.running())) end')
        elif r<.86: out.append('local z = %s; if z == 1 then error({}) elseif z == 2.5 then error("e") end'%c)
        elif r<.89: out.append('x = (%s) + 1'%c)
        elif r<.95: out.append('local n = 0; for p, q, r in %s do n = n + 1; out(p, q, r); if n > 3 then break end end'%(c if R.random()<.5 else 'f%d, %s'%(R.randrange(k),val(ps)) if k else c))
        else: out.append('for k, v in pairs({ %s }) do x = v end'%c)
    r=R.random()
    out.append('return '+(call(k,ps) if r<.45 else ', '.join([val(ps) for _ in range(R.randrange(4))]+([call(k,ps)] if R.random()<.5 else [])) if r<.9 else '"n", ...'))
    out[-1]=out[-1].rstrip(' ')
    return padding()+' function f%d(%s) %s end'%(k,', '.join(ps+['...']),' '.join('do %s end'%s if 'local' in s and R.random()<.3 else s+';' for s in out[:-1])+' '+out[-1])
print('return {')
for n in range(N):
    fs=[body(k) for k in range(R.randrange(3,9))]
    print('{'+', '.join('[=[%s]=]'%f for f in fs)+'},')
print('}')
