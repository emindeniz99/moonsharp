return get(1)
----
local a = get(1) local b = get(2) return a + b
----
return get(1, 2, 3)
----
local a, b, c = get(1, 2, 3) return c, b, a
----
return (get(1, 2, 3))
----
local t = { get(1, 2), get(3, 4) } return #t, t[1], t[2], t[3]
----
return add(get(1), get(2)), add(get(3), 4)
----
local s = 0 for i = 1, 10 do s = s + get(i) end return s
----
local s = '' for i = 1, 5 do s = s .. get(i) .. ',' end return s
----
local function f(n) if n == 0 then return get('bottom') end return f(n - 1) end return f(20)
----
local function f(n) if n == 0 then return 0 end return get(n) + f(n - 1) end return f(15)
----
return pcall(get, 5)
----
return pcall(function() return get(1) + get(2) end)
----
local ok, e = pcall(function() local x = get(1) error('after ' .. x) end) return ok, e
----
local ok, e = pcall(fail, 'direct') return ok, e, get('still')
----
local r = {} for i = 1, 4 do local ok, e = pcall(function() if i % 2 == 0 then return fail('f' .. i) end return get(i) end) r[#r + 1] = tostring(ok) .. ':' .. tostring(e) end return table.concat(r, ' ')
----
return xpcall(function() return get(1) + fail('x') end, function(m) return 'handled ' .. tostring(m) end)
----
return xpcall(function() error('e') end, function(m) return 'handler waited ' .. get('h') end)
----
return pcall(pcall, get, 7)
----
return select('#', get()), select('#', get(nil)), select('#', get(nil, nil))
----
local t = setmetatable({}, { __index = function(t, k) return get(k .. '!') end }) return t.a, t.b
----
local t = setmetatable({}, { __newindex = function(t, k, v) rawset(t, k, get(v) * 2) end }) t.x = 4 return t.x
----
local t = setmetatable({}, { __call = function(self, a, b) return get(a) + get(b) end }) return t(1, 2)
----
local mt = { __add = function(a, b) return get(a.v) + get(b.v) end } local a, b = setmetatable({ v = 1 }, mt), setmetatable({ v = 2 }, mt) return a + b
----
local mt = { __eq = function(a, b) return get(true) end, __lt = function(a, b) return get(a.v < b.v) end, __le = function(a, b) return get(false) end } local a, b = setmetatable({ v = 1 }, mt), setmetatable({ v = 2 }, mt) return a == b, a < b, a <= b, a ~= b, a > b
----
local mt = { __concat = function(a, b) return get('cat') end, __len = function() return get(9) end, __unm = function() return get(-1) end } local a = setmetatable({}, mt) return a .. 'x', 'x' .. a, #a, -a
----
local a = setmetatable({}, { __tostring = function() return get('shown') end }) return tostring(a)
----
local function iter(s, i) i = i + 1 if i > s then return nil end return get(i), get(i * i) end local r = {} for i, sq in iter, 4, 0 do r[#r + 1] = i .. '=' .. sq end return table.concat(r, ' ')
----
local r = {} for k, v in pairs({ a = 1, b = 2, c = 3 }) do r[#r + 1] = k .. get(v) end table.sort(r) return table.concat(r, ' ')
----
local co = coroutine.wrap(function(a) local b = coroutine.yield(get(a) + 1) local c = coroutine.yield(get(b) + 1) return get(c) + 1 end) return co(1), co(10), co(100)
----
local co = coroutine.create(function() return get(1), get(2) end) return coroutine.resume(co)
----
local co = coroutine.create(function() local x = get(1) fail('in co ' .. x) end) local ok, e = coroutine.resume(co) return ok, e, coroutine.status(co)
----
local gen = coroutine.wrap(function() for i = 1, 3 do coroutine.yield(get(i)) end end) local s = 0 for v in gen do s = s + v end return s
----
local outer = coroutine.wrap(function() local inner = coroutine.wrap(function() coroutine.yield(get('in1')) return get('in2') end) return inner() .. inner() .. get('out') end) return outer()
----
local co = coroutine.create(function() return get(1) end) local st0 = coroutine.status(co) local ok, v = coroutine.resume(co) return st0, ok, v, coroutine.status(co), coroutine.resume(co)
----
local up = 0 local function inc() up = up + get(1) return up end inc() inc() return inc(), up
----
local function va(...) return select('#', ...), get(...) end return va(1, nil, 3)
----
local function tail(n) if n == 0 then return get('done') end return tail(n - 1) end return tail(500)
----
return o:Double(21), o:Text('t'), o:Nothing(), o:Double(o:Double(1))
----
local ok, e = pcall(o.Throw, o, 'from method') return ok, e, o:Double(2)
----
return o:Double(get(4)), get(o:Double(5)), add(o:Double(1), o:Double(2))
----
local n = 0 while n < 20 do n = n + get(1) if n == 7 then n = n + get(3) end end return n
----
local t = {} for i = 1, 6 do t[get(i)] = get(i * 2) end local s = 0 for k, v in pairs(t) do s = s + k * v end return s
----
local s = 0 for i = 1, 3 do for j = 1, 3 do if get(j) == 2 then goto cont end s = s + get(i * j) ::cont:: end end return s
----
do local a = get(1) do local b = get(a + 1) do local c = get(b + 1) return a, b, c end end end
----
local f = function(...) local a, b = ... return get(b), get(a) end return f(get(1, 2))
----
return get(get(get(get(5))))
----
return string.format('%s-%s', get('a'), get('b')), #get('four'), get('x'):rep(3), (get(10) > get(9)) and get('gt') or get('le')
----
return not get(false), get(nil) == nil, get(2) ^ get(3), get(7) % get(4), -get(1), get('1') + 0
----
local ok1, e1 = pcall(function() return get(1) + nil end) local ok2, e2 = pcall(function() return get(nil)() end) local ok3, e3 = pcall(function() local t = get(nil) return t.x end) return ok1, e1, ok2, e2, ok3, e3
----
return pcall(error, get({ code = 7 }).code)
----
local ok, e = pcall(function() error(get({ 1 })) end) return ok, type(e)
----
local r = {} for i = 1, 3 do r[i] = function() return get(i) * 10 end end return r[1]() + r[2]() + r[3]()
----
local str = get('hello world') local words = {} for w in str:gmatch('%a+') do words[#words + 1] = get(w):upper() end return table.concat(words, '_')
