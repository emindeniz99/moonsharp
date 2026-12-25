local log = {} local function mk(n) return setmetatable({}, { __close = function() log[#log + 1] = n end }) end
local function f(...) local x <close> = mk('a') return ... end
local function g(...) local x <close> = mk('b') local y <close> = mk('c') return f(...) end
return select('#', g(1, nil, 3)), #log, (g(4))
----
local t = { 5, 6 } local function first() for k, v in pairs(t) do return k, v, type(k) end end
local function all(...) for i = 1, select('#', ...) do if i > 1 then return ... end end return 'none' end
return first(), all(1, 2, 3)
----
local function gen(n) local i = 0 return function() i = i + 1 if i <= n then return i, i * i end end end
local s = 0 for i, sq in gen(5) do local d = sq - i s = s + d end
local x = s > 10 and 'big' or 'small'
local a, b, c = x, s
return s, x, a, b, c
----
local function pack2(...) return { ... }, select('#', ...) end
local function pass(...) local t, n = pack2(...) return n, t[1], ... end
local t = { pass(1, 2, 3) } local u = { 'a', pass(), x = 1 }
return #t, #u, t[1], u[2]
----
--luau
local n, s = 0, ''
repeat
	n += 1
	if n % 2 == 0 then continue end
	local a, b = n, n * 2
	s = s .. `{a}:{b} `
until n > 5
return s, n
----
local function f(a, b) local c = a + b local d = c * 2 if d > 10 then local e = d - 1 return e, c end return d end
local function g(...) local a, b = ... return f(a or 1, b or 2) end
local r = {} for i = 1, 4 do r[i] = g(i, i * 2) end
return r[1], r[4], (g())
----
local function g(z) return |a| a + z end local f = |x, y, z| x * (y + z)
return g(3)(2), f(2, 3, 4), (|...| select('#', ...))(1, 2, 3)
----
local out = {} for i = 2, 6 do if i % 2 == 0 then goto continue end local x = i * 10 out[#out + 1] = x ::continue:: end
local function f(n) do goto done end local a, b = n, n + 1 n = a + b ::done:: end
return table.concat(out, ','), f(3)
----
--luau
local t, n = { 1, 2, 3, 4 }, 0
for k, v in pairs(t) do n += 1 if n % 2 == 0 then continue end local w = k n += w end
for k = 1, 5 do if k % 2 == 0 then continue end local w = function() return k end n += w() end
while n < 40 do n += 1 if n % 2 == 0 then continue end local a, b = n, 2 n += a * b end
repeat n += 1 local stop = n >= 60 if not stop then continue end local unused = 1 until stop
return n
