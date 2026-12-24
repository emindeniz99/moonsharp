local a = get(1) return a
----
local a, b, c = get(1), get(2), get(3) return c, b, a
----
local a, b, c = many() return c, b, a
----
local a, b, c, d = get(0), many() return a, b, c, d
----
local a, b = many(), get(9) return a, b
----
local a, b = 1, 2 a, b = b, get(3) return a, b
----
local a, b, c = 1, 2, 3 a, b, c = get(c), get(a), get(b) return a, b, c
----
local u local function f() u = get(2) end f() return u
----
local u = 1 local function f() u = u + get(2) return function() u = u * get(3) return u end end return f()(), u
----
g = get(3) g2, g3 = many() return g, g2, g3
----
local t = {} t.x = get(4) t[get(5)] = get(6) t[get('k')], t.y = many() return t.x, t[5], t.k, t.y
----
local t = { get(1), get(2), x = get(3), [get(4)] = get(5), many() } return #t, t[1], t[2], t.x, t[4], t[3], t[5]
----
local t = { n = { m = {} } } t.n.m.v = get(1) t.n.m[get(2)] = t.n.m.v + get(3) return t.n.m.v, t.n.m[2]
----
return add(get(1), get(2)), add(get(3), 4), add(5, get(6))
----
return select('#', get(1), many()), select('#', many(), get(1)), select(2, many())
----
local function f(a, b, c, ...) return a, b, c, select('#', ...), ... end return f(get(1), get(2), many())
----
local o = { v = 10 } function o:m(a, b) return self.v + a + (b or 0) end return o:m(get(1)), o:m(get(1), get(2)), o.m(get(o), get(3))
----
return (get('abc')):upper(), (get('x')):rep(get(3)), #get('four')
----
if get(true) then return 'yes' end return 'no'
----
if get(false) then return 1 elseif get(nil) then return 2 elseif get(0) then return 3 end return 4
----
local n = 0 while get(n) < 3 do n = n + get(1) end return n
----
local n = 0 repeat n = n + get(1) until get(n) >= 3 return n
----
return get(false) or get(7), get(nil) and get(1), get(1) and get(2), not get(nil), get(false) == false
----
return get(1) + get(2) * get(3) - get(8) / get(4), get(7) % get(4), get(2) ^ get(3), -get(5)
----
return get('a') .. get('b') .. get('c') .. get(1), get(1) < get(2), get(2) <= get(2), get('a') == get('a'), get(1) ~= get(1)
----
return get(1)
----
return many()
----
return (many())
----
return get(1), many()
----
return many(), get(1)
----
local function f() return many() end local function g() return f() end return g()
----
local function f(n) if n == 0 then return get('bottom') end return f(n - 1) end return f(30)
----
local function f(n) if n == 0 then return 0 end return get(n) + f(n - 1) end return f(20)
----
local s = 0 for i = get(1), get(4), get(1) do s = s + get(i) end return s
----
local s = 0 for i = 3, 1, -1 do s = s * 10 + get(i) end for i = 1.5, get(3) do s = s + i end return s
----
local s = '' for k, v in ipairs({ get('a'), get('b'), get('c') }) do s = s .. get(k) .. get(v) end return s
----
local function iter(t, i) i = get(i) + 1 if t[i] then return i, get(t[i]) end end local s = 0 for i, v in iter, { 5, 6, 7 }, 0 do s = s + i * v end return s
----
local function gen(n) return coroutine.wrap(function() for i = 1, n do coroutine.yield(get(i)) end end) end local s = 0 for v in gen(4) do s = s + get(v) end return s
----
local t = setmetatable({}, { __index = function(t, k) return get(k .. '!') end }) return t.a, t.b .. t.c, t[get('d')]
----
local log = {} local t = setmetatable({}, { __newindex = function(t, k, v) log[#log + 1] = get(k) .. '=' .. get(v) end }) t.a = 1 t.b = get(2) t.c, t.d = many() return table.concat(log, ' ')
----
local mt = {} mt.__add = function(a, b) return setmetatable({ v = get(a.v) + get(b.v) }, mt) end local a, b = setmetatable({ v = 1 }, mt), setmetatable({ v = 2 }, mt) return (a + b + a).v, (get(a) + get(b)).v
----
local mt = { __call = function(self, x, y) return get(x) + self.v, y end } local f = setmetatable({ v = 5 }, mt) return f(1), f(get(2), get(3))
----
local mt = { __eq = function(a, b) return get(a.v == b.v) end, __lt = function(a, b) return get(a.v) < b.v end, __le = function(a, b) return a.v <= get(b.v) end } local a, b = setmetatable({ v = 1 }, mt), setmetatable({ v = 2 }, mt) return a == b, a < b, a <= b, a > b, a ~= b
----
local mt = { __concat = function(a, b) return get('<') .. (type(a) == 'table' and a.v or a) .. (type(b) == 'table' and b.v or b) .. '>' end, __len = function(a) return get(42) end, __unm = function(a) return get(-a.v) end } local a = setmetatable({ v = 7 }, mt) return a .. 'x', 'y' .. a, a .. a, #a, -a
----
local t = setmetatable({}, { __index = function(t, k) return get(k) end }) local s = 0 for i = 1, 5 do s = s + t[i] end if t[1] == 1 and t.x == 'x' then s = s + 100 end return s
----
local function f(...) return get(select('#', ...)), ... end local function g(...) local a, b = ... return get(a), f(b, ...) end return g(1, 2, 3)
----
local fs = {} for i = 1, 3 do local v = get(i * 10) fs[i] = function() v = v + get(1) return v end end return fs[1](), fs[2](), fs[3](), fs[1]()
----
local a = get(1) do local b = get(2) do local c = get(3) a = a + b + c end local d = get(4) a = a + d end local e = get(5) return a + e
----
local ok, e = pcall(function() local x = get(1) error('after ' .. x) end) return ok, e
----
local ok, a, b, c = pcall(many) local ok2, v = pcall(get, 5) return ok, a, b, c, ok2, v
----
local ok, e = pcall(function() return get(1) + get({}) end) return ok, type(e), get('still')
----
local ok, e = pcall(function() local t = get(nil) return t.x end) return ok, e ~= nil, select(2, pcall(function() return pcall(function() error(get('inner'), 0) end) end))
----
local r = { xpcall(function() return get(1), error(get('boom'), 0) end, function(m) return 'handled ' .. m end) } return r[1], r[2]
----
local co = coroutine.create(function(a) local b = coroutine.yield(get(a) + 1) local c = coroutine.yield(get(b) + 1) return get(c) + 1 end) local r = {} for i = 1, 4 do r[#r + 1] = tostring(select(2, coroutine.resume(co, i * 10))) end return table.concat(r, ' '), coroutine.status(co)
----
local function producer() return coroutine.wrap(function() for i = 1, 3 do coroutine.yield(get(i), get(-i)) end return 'end' end) end local p = producer() local a, b = p() local c, d = p() return a, b, c, d, p(), p()
----
local i = 0 ::again:: i = i + get(1) if i < 3 then goto again end do goto skip end i = 100 ::skip:: return get(i)
----
local t = {} for i = 1, 10 do t[#t + 1] = get(i) end table.sort(t, function(a, b) return a > b end) return table.concat(t, ','), #t, select('#', table.unpack(t, get(2), get(4)))
----
local a <const> = get(5) local b = a // get(2) return b, get(7) // 2.0, get(1) << get(4), get(6) & get(3), get(6) | 1, ~get(0), math.type(get(1)), math.type(get(1.0)), get(3) / get(2), 7 // get(2) * 1.0
----
local log = '' local function c(n) return setmetatable({}, { __close = function(_, e) log = log .. n .. (e and '!' or '') .. ' ' end }) end do local a <close> = c('a') local v = get(1) local b <close> = c('b') log = log .. get('in') .. ' ' end local ok = pcall(function() local d <close> = c('d') local w = get(2) error('x') end) return log .. get('out'), ok
----
local log = '' local function c(n) return setmetatable({}, { __close = function(_, e) log = log .. n .. ' ' end }) end local function f(n) local x <close> = c(n) if n == 0 then return get('z') end return (f(n - 1)) end for i = 1, 3 do local y <close> = c('l' .. i) if get(i) == 2 then break end end return f(3), log
----
local h1 <close> = handle('h1') local a = get(1) local l1 <close> = closer('l1') local function inner() local h2 <close> = handle('h2') local b = get(2) local l2 <close> = closer('l2') return get(3) + b end local ok, v = pcall(inner) local h3 <close> = handle('h3') return a + (ok and v or 0) + get(4)
----
local t = {} local n = 0 for i = 1, 40 do local a, b, c = get(i), get(i + 1), get(i + 2) n = n + a + b + c t[i] = { a, b, c } end return n, #t, t[40][3]
----
local function deep(n, ...) if n == 0 then return get(select('#', ...)) end return deep(n - 1, n, ...) end return deep(60), deep(5, 'a', 'b')
----
local s = string.format('%d %s %5.2f', get(1), get('x'), get(2.5)) local a, b = string.find(get('hello world'), get('o w')) return s, a, b, math.max(get(1), get(9), get(3)), tostring(get(nil)), type(get(print))
----
local objs = {} for i = 1, 5 do objs[i] = setmetatable({ id = i }, { __index = { hp = function(self) return get(self.id * 10) end } }) end local s = 0 for _, o in ipairs(objs) do s = s + o:hp() + o.hp(o) end return s
----
local log = '' local function c(n) return setmetatable({}, { __close = function() log = log .. n end }) end for i = 1, 3 do local a <close> = c('a' .. i) local v = get(i) do local b <close> = handle('hb' .. i) local w = get(v) if w == 2 then goto next end local d <close> = closer('d' .. i) log = log .. get('.') end ::next:: end return log
----
local function it() local i = 0 return function() i = i + 1 if i <= 3 then return get(i) end end, nil, nil, handle('iterator') end local s = 0 for v in it() do local h <close> = handle('body' .. v) s = s + get(v) end return s
----
local w = coroutine.wrap(function() local h <close> = handle('in coroutine') local l <close> = closer('lua in coroutine') local a = get(1) coroutine.yield(a) local b = get(2) coroutine.yield(b) return get(3) end) local o <close> = handle('outer') return w() + w() + w()
----
local function f(n) local h <close> = handle('level ' .. n) local l <close> = closer('lua ' .. n) if n == 3 then return get(n) end local ok, v = pcall(f, n + 1) return get(n) + v end return f(1)
----
local ok, e = pcall(function() local h <close> = handle('a') local t = setmetatable({}, { __index = function(_, k) local i <close> = handle('index') return get(k) end }) local x = t.one local y = t.two error(x .. y) end) return ok, get(e)
----
local t = {} local r1, r2 = pcall(get, 1), pcall(many) t.a, t.b = pcall(function() return get('x') .. get(nil) end) local ok, a, b, c = pcall(pcall, many) return r1, r2, t.a, type(t.b), ok, a, b, c, select('#', pcall(many))
----
local a, b, c, d, e, f, g, h = get(1), get(2), get(3), get(4), get(5), get(6), get(7), get(8) local function use(...) local t = { ... } return #t + get(a + h) end return use(a, b, c, d, e, f, g, h, many()), a + b + c + d + e + f + g + h
----
local up = 0 local function counter() return function() up = up + get(1) return up end end local c1, c2 = counter(), counter() local t = { c1(), c2(), c1() } for i = 1, 3 do local keep = get(i) t[#t + 1] = function() return keep + up end end return t[1] + t[2] + t[3] + t[4]() + t[5]() + t[6]()
----
local s = 0 for i = 1, 3 do for j = get(1), get(2) do if get(i) == get(j) then s = s + 10 else s = s + get(1) end end end local k = 0 while true do k = k + 1 if get(k) > 2 then break end end return s, k
----
local x = get(1) == 1 and get('a') or get('b') local y = get(nil) == nil and get(false) or get('c') local z = (get(2) > get(1)) == get(true) return x, y, z, get(1) == get(1.0), get('1') == get(1), not (get(1) < get(2)), get(3) >= get(3)
----
local t, k = {}, get('k') t[k], t.y = many() t.a, t.b, t.c = get(1), many() return t.k, t.y, t.a, t.b, t.c
