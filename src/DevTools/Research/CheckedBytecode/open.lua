local function two(a) return a, a + 1 end
local function none() end
local t = { two(1), x = two(5), two(7), y = two(9) }
local u = { none(), x = two(2), [two(3)] = 'k' }
return #t, t[1], t[3], t.x, t.y, #u, u.x, u[3]
----
local function pick(...) local t = { ..., n = select('#', ...), last = (select(-1, ...)) } return #t, t.n, t.last end
local s = 0 for k = 1, 4 do local a, b = pick(k, k * 2, 'z') s = s + a + b end
return s, pick(8)
----
local function two(a) return a, a + 1 end
local t, u, a = {}, { 7, 8 }
a, t[two(1)], u[two(2)], t.x = two(3), 5, two(6)
u[two(1)], t[two(8)] = t[1], a
return a, t[1], t[8], t.x, u[1], u[2]
----
--luau
local function two(a) return a, a + 1 end
local t = { 5, 6 }
t[two(1)] += 2 t[two(2)] *= t[1]
return t[1], t[2]
----
local function two(a) return a, a + 1 end
local ok, e = pcall(function(t) return t[two(1), 2, two(3)] end, {})
local no, f = pcall(function(t, a) a, t[1, 2], t[two(4)] = 5, 6, 7 end, {})
return ok, e, no, f
