local L = '' local function c(n) return setmetatable({}, { __close = function(_, e) L = L .. n .. (e and '!' or '') .. ' ' end }) end
do local a <close> = c('a') local b <close> = c('b') L = L .. get('in') .. ' ' end return L .. get('out')
----
local L = '' local function c(n) return setmetatable({}, { __close = function(_, e) L = L .. n .. (e and '!' or '') .. ' ' end }) end
local function f(n) local x <close> = c(n) return get(n) * 2 end return f(1) + f(2) + add(f(3), f(4)), L
----
local L = '' local function c(n) return setmetatable({}, { __close = function(_, e) L = L .. n .. (e and '!' or '') .. ' ' end }) end
local ok, e = pcall(function() local a <close> = c('a') local v = get(1) local b <close> = c('b') fail('broken') end) return ok, e, L, get('still')
----
local L = '' local function c(n) return setmetatable({}, { __close = function(_, e) L = L .. n .. (e and '!' or '') .. ' ' end }) end
local function deep(n) local x <close> = c(n) if n == 0 then return get('bottom') end return (deep(n - 1)) end return deep(6), L
----
local L = '' local function c(n) return setmetatable({}, { __close = function(_, e) L = L .. n .. (e and '!' or '') .. ' ' end }) end
for i = 1, 4 do local x <close> = c(i) if get(i) == 3 then break end L = L .. 'body' .. i .. ' ' end return L
----
local L = '' local function c(n) return setmetatable({}, { __close = function(_, e) L = L .. n .. (e and '!' or '') .. ' ' end }) end
local function pages() return coroutine.wrap(function() local inside <close> = c('inside') for i = 1, 3 do coroutine.yield(get(i)) end end), nil, nil, c('loop') end
local s = 0 for p in pages() do s = s + p end for p in pages() do s = s + p if p == 2 then break end end return s, L
----
local L = '' local function c(n) return setmetatable({}, { __close = function(_, e) L = L .. n .. (e and '!' or '') .. ' ' end }) end
local co = coroutine.create(function() local a <close> = c('a') local v = get(1) coroutine.yield(v) local b <close> = c('b') coroutine.yield(get(2)) return 'never' end)
local r = { coroutine.resume(co) } r[#r + 1] = select(2, coroutine.resume(co)) r[#r + 1] = tostring(coroutine.close(co)) r[#r + 1] = coroutine.status(co) return table.concat(r, ' ', 2), L
----
local L = '' local function c(n) return setmetatable({}, { __close = function(_, e) L = L .. n .. (e and '!' or '') .. ' ' end }) end
local ok, e = pcall(function() local a <close> = c('a') local b <close> = setmetatable({}, { __close = function() error('closer ' .. L, 0) end }) return get(1) end) return ok, e, L
----
local L = '' local function c(n) return setmetatable({}, { __close = function(_, e) L = L .. n .. (e and '!' or '') .. ' ' end }) end
local function f() local a <close> = c('a') return o:Double(get(2)) end local t = setmetatable({}, { __index = function(t, k) local x <close> = c(k) return get(k) end }) return f(), t.key, L
----
local L = '' local function c(n) return setmetatable({}, { __close = function(_, e) L = L .. n .. (e and '!' or '') .. ' ' end }) end
local function g() local a <close> = c('a') goto out do local never <close> = c('never') end ::out:: return get('g') end
local ok, e = pcall(function() local b <close> = c('b') local v = g() local n <close> = nil fail(v) end) return ok, e, L
