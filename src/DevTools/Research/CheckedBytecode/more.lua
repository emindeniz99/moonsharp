--luau
local n, t = 0, { k = 2 } local function key() n += 1 return 'k' end t[key()] *= 5 t.k -= 1 t.k //= 2 local s = 'a' s ..= n return t.k, n, s
----
--luau
local out = {} for i = 1, 5 do if i % 2 == 0 then continue end out[#out + 1] = i end local t = setmetatable({}, { __tostring = function() return 'T' end }) return `\{{1.5}|{nil}|{true}|{t}|{`in {1 + 1}`}}`, #out
----
--luau
local t = { n = 'x' } t[2] = 'b' t[1] = 'a' local out = {} for k, v in t do out[#out + 1] = `{k}={v}` end for k, v in setmetatable({}, { __iter = function(self) return next, { 7, 8 } end }) do out[k] = v end return #out, if #out > 2 then 1 else 2
----
local function fib(n) if n < 2 then return n end return fib(n - 1) + fib(n - 2) end local memo = {} local function mf(n) local v = memo[n] if v then return v end v = n < 2 and n or mf(n - 1) + mf(n - 2) memo[n] = v return v end return fib(10), mf(30)
----
local Account = {} Account.__index = Account function Account.new(b) return setmetatable({ balance = b }, Account) end function Account:deposit(v) self.balance = self.balance + v return self end function Account:get() return self.balance end local a = Account.new(10) return a:deposit(5):deposit(1):get(), a.balance
----
local s, parts = 'hello world from lua', {} for w in s:gmatch('%a+') do parts[#parts + 1] = w:upper() end table.sort(parts, function(a, b) return a > b end) return table.concat(parts, ','), s:sub(1, 5), s:find('wor'), ('%d-%s'):format(3, 'x'), #s
----
local t = {} for i = 1, 3 do t[i] = function() return i end end local s = 0 for i = 1, 3 do s = s + t[i]() end local function outer() local a = 1 local function mid() local b = 2 return function() a = a + b return a end end return mid() end local f = outer() return s, f(), f()
----
local r = {} for i = 1, 3 do for j = 3, 1, -1 do if i == j then goto next end r[#r + 1] = i * 10 + j end ::next:: end for x = 1.0, 2.0, 0.5 do r[#r + 1] = x end for i = 3, 1 do r[#r + 1] = i end return #r, r[1], r[#r]
----
local ok, e = pcall(error, { code = 1 }) local ok2, e2 = pcall(function() local x = nil return x.y end) local ok3, e3 = xpcall(function() error('boom', 0) end, function(m) return 'h:' .. m end) return ok, e.code, ok2, type(e2), ok3, e3, select('#', pcall(pcall, error))
----
local a, b, c = 1, 2 local x, y = (function() return 1, 2, 3 end)() local t = { (function() return 1, 2 end)(), (function() return 3, 4 end)() } a, b = b, a c = c or a + b return a, b, c, x, y, #t, not not c, a ~= b and a or b, nil == false, 1 < 2 == true, 'a' < 'b', 2 ^ 10, 7 % 3, -2 ^ 2
----
local mt = { __add = function(a, b) return 'add' end, __eq = function() return true end, __lt = function() return true end, __le = function() return false end, __len = function() return 7 end, __concat = function() return 'cat' end, __unm = function() return 'neg' end, __newindex = function(t, k, v) rawset(t, k, v) end } local a, b = setmetatable({}, mt), setmetatable({}, mt) a.z = 1 return a + b, a == b, a < b, a <= b, #a, a .. b, -a, a > b, a >= b, a ~= b
----
local i, n = 0, 0 while true do i = i + 1 if i > 10 then break elseif i % 2 == 0 then n = n + i else n = n - 1 end end repeat local z = i i = i - 3 until z < 5 or i < 0 do local q = n n = q * 2 end return i, n
----
local x = 10 local y <const> = 3 local function f(a, b) return a // b, a % b, a & b, a | b, a ~ b, a << 1, a >> 1, ~a, a / b, 3.0 // 2, 2^53 | 0, math.type(1), math.type(1.0), 1 == 1.0, 7 // 0.0 end return f(x, y)
----
local log = {} do local a <close> = setmetatable({}, { __close = function() log[#log + 1] = 'a' end }) local b <close> = setmetatable({}, { __close = function() log[#log + 1] = 'b' end }) for i = 1, 2 do local c <close> = setmetatable({}, { __close = function() log[#log + 1] = 'c' .. i end }) if i == 2 then break end end end return table.concat(log, ',')
----
local function gen(n) return coroutine.wrap(function() for i = 1, n do coroutine.yield(i) end end) end local s = 0 for v in gen(4) do s = s + v end local co = coroutine.create(function(a, b) local c = coroutine.yield(a + b) local d, e = coroutine.yield(c * 2) return d + e end) local r = { coroutine.resume(co, 1, 2) } r[#r + 1] = select(2, coroutine.resume(co, 10)) r[#r + 1] = select(2, coroutine.resume(co, 3, 4)) return s, r[2], r[3], r[4], coroutine.status(co)
----
local t = { 10, 20, 30, nil, 50, n = 5, [1.5] = 'f', ['k'] = { 1, { 2, { 3 } } }, [true] = false } local c = 0 for k in pairs(t) do c = c + 1 end t[#t + 1] = 60 t.k[2][2][1] = t.k[2][2][1] + 1 local u = { table.unpack(t, 1, 3) } return c, #u, t.k[2][2][1], t[1.5], t[true], rawlen(t), next({}), type(next)
