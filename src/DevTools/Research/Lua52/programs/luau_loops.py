# Luau's loops over tables and __iter, with what changes a table while a loop goes over it, for the real luau (luau_harness.lua) and for modes with LUAU=1.
# The order of 1, 2 and so on is compared, and of the other keys only which they are. usage: luau_loops.py SEED COUNT
import random,sys
r=random.Random(int(sys.argv[1])); c=r.choice; p=lambda q:r.random()<q; ri=r.randint
def table():
    "text that makes the table t, and whether it has only positional values"
    n=ri(0,9); v=lambda:str(ri(1,99)); k=r.random()
    items=[v() if p(.9) else 'nil' for _ in range(n)]; names=[f'{x} = {v()}' for x in r.sample('abcdefgh',ri(0,5))]; odd=[f'[{x}] = {v()}' for x in r.sample(['0','-1','2.5','true','100','1000','"1"','-5'],ri(0,3))]
    if k<.35: return f't = {{{", ".join(items)}}}',True
    if k<.6: x=names+odd; r.shuffle(x); return f't = {{{", ".join(items+x)}}}',False
    if k<.7: return f't = {{}} for i = 1, {ri(1,40)} do t[i] = i * 2 end',True
    if k<.8: return f't = {{{", ".join(items+names)}}} for i = 1, {ri(1,20)} do t["x" .. i] = i end for i = 1, {ri(1,20)} do t["x" .. i] = nil end',False
    if k<.9:
        items=[x for x in items if x!="nil"]; return f't = {{{", ".join(items)}}} table.insert(t, 7) table.insert(t, 1, 8) table.remove(t)',True
    return f't = {{{", ".join(items+names)}}} for k in pairs(t) do if type(k) == "string" then t[k] = nil end end t.z = 1',False
def body(arr,d=0):
    o=[]
    for _ in range(ri(1,3)):
        o.append(c([lambda:'t[k] = nil',lambda:'t[k] = v',lambda:'t[k] = nil t[k] = v',lambda:'if n % 2 == 0 then continue end' if arr else 'sum += 1',lambda:'if n % 3 == 0 then t[k] = nil end' if arr else 'sum += 1',lambda:'sum += (tonumber(v) or 0)',lambda:'F[#F + 1] = function() k = k return k, v end',lambda:'if v % 2 == 0 then continue end',lambda:'if v % 3 == 0 then t[k] = nil end',lambda:'y(k)',lambda:'if v == 7 then t[k] = 8 continue end',
            lambda:'local s = 0 for _, w in t do s += (tonumber(w) or 0) end sum += s' if d<1 else 'sum += 1',lambda:'local s = 0 for q, w in t do if q == k then t[q] = nil else s += (tonumber(w) or 0) end end sum += s' if d<1 else 'sum += 1',lambda:'for a, b in {k, v} do sum += a end' if arr else 'sum += 1',lambda:'pcall(function() for a in t do error("x") end end)',lambda:'v = nil',lambda:'k = nil v = 3',
            lambda:'if t[(tonumber(k) or 0) + 1] then t[k + 1] = nil end' if arr else 'sum += 1',lambda:'if n > 4 then break end' if arr else 'sum += 1',lambda:'local w = coroutine.wrap(function() for a, b in t do coroutine.yield(a) end end) w() w()'])())
    return ' '.join(o)
def loop():
    mk,arr=table(); b=body(arr); it='t'
    if 'break' in b or 'nil else' in b: arr=arr
    k=r.random(); pre=''; raw=False # next has an order of its own here
    if k<.12: raw=True; pre='setmetatable(t, {__iter = function(self) return next, self end})'
    elif k<.2: pre='setmetatable(t, {__iter = function(self) local i = 0 return function() i += 1 if self[i] ~= nil then return i, self[i] end end end})'
    elif k<.26: pre='setmetatable(t, {__iter = function(self) return function(s, i) i += 1 if i < 4 then return i, s end end, "st", 0 end})'; b='sum += k'
    elif k<.32: pre='setmetatable(t, {__index = {zz = 1}, __len = function() return 1 end, __pairs = function() error("pairs") end})'
    elif k<.37: pre='setmetatable(t, {__metatable = "locked"})'
    elif k<.41: it='t, nil'
    elif k<.45: raw=True; it='next, t'
    elif k<.48: pre='setmetatable(t, {__call = function(self, s, i) i = (i or 0) + 1 if i < 4 then return i, i * 2 end end})'; b='sum += k'; it=c(['t','t, 5, 1'])
    vars_=c(['k, v','k, v','k, v','k, v, extra'])
    s=f'L(k, v) n += 1 {b}'
    s=s.replace('if n % 2 == 0 then continue end','if n % 2 == 0 then continue end')
    return f'do local {mk} {pre}\nlocal log, n, sum, F = {{}}, 0, 0, {{}} local function L(k, v) log[#log + 1] = {{k, v}} end\nlocal ok = pcall(function() for {vars_} in {it} do {s} end end)\nP(ok, n, {"sum" if arr and not raw else 0}, {"any" if raw else "order"}(log)) P(copy(t)) for i = 1, #F do {"P(F[i]())" if arr else "F[i]()"} end end'
def bad(): return f'P(pcall(function() for k, v in {c(["nil","5",chr(34)+"s"+chr(34),"true","setmetatable({}, {__iter = 5})","setmetatable({}, {__iter = function() return 5 end})","setmetatable({}, {__iter = function() error(1) end})","setmetatable({}, {__iter = function() end})"])} do break end end) and 1 or 0)'
PRE='''local function y(v) if coroutine.isyieldable and coroutine.isyieldable() or INCO then coroutine.yield(v) end end
local function copy(t) local x = {} for k, v in next, t do x[k] = v end return x end
local function order(log, any)
  local o, i = {}, any and 0 or 1
  while log[i] and log[i][1] == i do o[i] = i .. "=" .. tostring(log[i][2]) i += 1 end
  local rest = {}
  for j = math.max(i, 1), #log do rest[#rest + 1] = type(log[j][1]) .. tostring(log[j][1]) .. "=" .. tostring(log[j][2]) end
  if not ORDERED then table.sort(rest) end
  return table.concat(o, " "), table.concat(rest, " ")
end
local function any(log) return order(log, true) end
'''
def program():
    ls=[bad() if p(.1) else loop() for _ in range(ri(2,5))]; b='\n'.join(ls)
    if p(.5): b=f'INCO = true local co = coroutine.create(function()\n{b}\nend)\nfor i = 1, 400 do local ok, v = coroutine.resume(co) if coroutine.status(co) == "dead" then P(ok, i) break end end'
    return PRE+b
if __name__=='__main__': sys.stdout.write('\n--@@@\n'.join(program() for _ in range(int(sys.argv[2])))+'\n')
