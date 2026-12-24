local s = 0 for i = 1, 10 do s = s + i end return s
----
local t = { 1, 2, x = 3, [4] = 5 } local n = 0 for k, v in pairs(t) do n = n + v end for i, v in ipairs(t) do n = n + i end return n, #t
----
local function f(a, b, ...) local x, y = ... return a + b, select('#', ...), x, y, ... end return f(1, 2, 3, 4, 5)
----
local function counter() local c = 0 return function() c = c + 1 return c end end local a, b = counter(), counter() a() a() return a() + b()
----
local a, b = 3, 4 if a < b and b >= a or a == b then a = b elseif a ~= 2 then b = -a end return a <= b, not a, #'abc' .. 'x', a % 2 ^ 2 / 3
----
local t = setmetatable({}, { __index = function(t, k) return k * 2 end, __call = function(self, x) return x end }) return t[4] + t(5), tostring(t ~= nil)
----
local s = '' local i = 0 while i < 5 do i = i + 1 if i == 2 then goto continue end if i == 4 then break end s = s .. i ::continue:: end repeat i = i - 1 until i < 1 return s, i
----
local co = coroutine.wrap(function(a) local b = coroutine.yield(a + 1) return b * 2 end) return co(1), co(10)
----
local ok, e = pcall(function(...) local t = { ... } error({ code = #t }) end, 1, 2) return ok, type(e), e.code
----
local t = {} t.a = { b = { c = 1 } } t.a.b.c = t.a.b.c + 1 local o = { v = 2 } function o:m(x) return self.v + x end return t.a.b.c, o:m(3), ('x'):rep(3)
----
local function va(...) return ... end local a, b, c = va(1, 2) local t = { va(1, 2), va(3, 4) } return a, b, c, #t, (va(7, 8))
----
local r = {} for i = 10, 1, -3 do r[#r + 1] = i end for i = 1, 3 do for j = 1, 2 do r[#r + 1] = i * j end end return #r, r[1], r[#r]
----
local x <const> = 5 local t <close> = setmetatable({}, { __close = function() end }) local n = 7 // 2 + (3 & 5) + (1 << 4) + ~0 return x + n, 10 // 3.0, 7 % -3, math and 1 or 2
----
local function f(...t) return t.n, t[1], ... end return f(4, 5, 6)
----
global g1, next g1 = 5 local s = 0 for k, v, x in next, { 10, 20 } do s = s + v end return s + g1
