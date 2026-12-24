local t, n = {}, 0
local function fib(n) if n < 2 then return n end return fib(n - 1) + fib(n - 2) end
for i = 1, 10 do t[i] = { v = i, s = 'x' .. i } n = n + t[i].v end
for k, v in pairs(t) do if k % 2 == 0 then goto next end n = n + #v.s ::next:: end
local mt = setmetatable({}, { __index = function(_, k) return k end, __add = function(a, b) return 1 end })
local function va(...) local a, b = ... return select('#', ...), { ... } end
while n > 0 do n = n - 7 if n == 3 then break end end
repeat local z = n n = n + 1 until z > 2 or false
g = { a = 1, [2] = 'b', va(1, 2, 3) }
local co = coroutine.wrap(function(x) for i = 1, 3 do x = coroutine.yield(x + i) end end)
return fib(8), mt.x, mt + 1, co(1), co(2), va(g.a, -n, not n, #t), string.format('%d', 3)
