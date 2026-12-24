# weak.py SEED COUNT: random graphs of objects with weak tables, some of the objects held, and what is left after collectgarbage().
import random,sys
r=random.Random(int(sys.argv[1])); n=int(sys.argv[2])
print('''local function run(case, f)
  local list, tables = f()
  for i = 1, 2 do collectgarbage() end
  local out = {}
  for i, t in ipairs(tables) do
    local l = {}
    for k, v in pairs(t) do l[#l + 1] = (type(k) == "table" and "o" .. rawget(k, 1) or type(k) == "function" and "f" .. k() or tostring(k)) .. "=" .. (type(v) == "table" and "o" .. tostring(rawget(v, 1)) or type(v) == "function" and "f" .. v() or tostring(v)) end
    table.sort(l) out[i] = "{" .. table.concat(l, " ") .. "}"
  end
  print(case, table.concat(out, " "))
end''')
for c in range(n):
    N=r.randrange(3,10); W=r.randrange(1,5); L=['run(%d, function()'%c]
    for i in range(N): L.append(r.choice(['local o%d = { %d }','local o%d = { %d }','local o%d = function() return %d end'])%(i,i+100))
    funcs={i for i in range(N) if 'function' in L[i+1]}
    for w in range(W): L.append('local w%d = setmetatable({ %d }, { __mode = "%s" })'%(w,w+500,r.choice(['k','v','kv','k','k',''])))
    def obj():
        x=r.random(); return 'o%d'%r.randrange(N) if x<.75 else 'w%d'%r.randrange(W)
    def key(): return obj() if r.random()<.75 else r.choice(['"s"','"a" .. "b"','2.5','true','7','8'])
    def val(): return obj() if r.random()<.8 else r.choice(['"v"','1','false'])
    for _ in range(r.randrange(3,22)):
        x=r.random()
        if x<.62: L.append('w%d[%s] = %s'%(r.randrange(W),key(),val()))
        elif x<.70: L.append('w%d[%s] = nil'%(r.randrange(W),key()))
        else:
            o=r.choice([i for i in range(N) if i not in funcs] or [None])
            if o is not None: L.append('o%d[%s] = %s'%(o,key(),val()))
            if x>.95 and o is not None: L.append('o%d[%s] = nil'%(o,key()))
    held=r.sample(range(N),r.randrange(0,N//2+1)); tabs=[w for w in range(W)] if r.random()<.6 else r.sample(range(W),r.randrange(1,W+1))
    L.append('return { %s }, { %s } end)'%(', '.join('o%d'%i for i in held),', '.join('w%d'%w for w in tabs)))
    print('\n'.join(L))
