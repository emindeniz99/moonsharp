local function two(a) return a, a + 1 end
local function none() end
local t = { two(1), x = two(5), two(7), y = two(9) }
local u = { none(), x = two(2), [two(3)] = 'k' }
return #t, t[1], t[3], t.x, t.y, #u, u.x, u[3]
----
local function pick(...) local t = { ..., n = select('#', ...), last = (select(-1, ...)) } return #t, t.n, t.last end
local s = 0 for k = 1, 4 do local a, b = pick(k, k * 2, 'z') s = s + a + b end
return s, pick(8)
