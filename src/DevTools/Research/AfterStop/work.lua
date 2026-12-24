-- Random work that calls Lua from C# and C# from Lua in every way, for Program.cs to stop in the middle. rnd(n), boom() and
-- host(f) are C#: a number from 1 to n, a function that throws when it is told to, and one that calls f.
local work = function(n) local t = 0 for i = 1, n do t = t + i % 7 end return t end
local w = function() local k = rnd(6) if k == 1 then boom() print(k) elseif k == 2 then work(rnd(40000)) elseif k == 3 then work(rnd(400)) elseif k == 4 and rnd(8) == 1 then error({ 'e' }) else work(rnd(9000)) end return 1 end
local ops
local function any(d) if d <= 0 then return w() end return ops[rnd(#ops)](d - 1) end
local mt = { __index = function(t, k) return any(2) end, __add = function(a, b) return any(2) end, __eq = function() any(1) return true end, __lt = function() any(1) return true end, __call = function(self, d) return any(d) end,
  __concat = function() any(1) return 'c' end, __len = function() return any(1) end, __tostring = function() any(1) return 's' end, __newindex = function() any(1) end, __pairs = function(t) any(1) return next, {1, 2}, nil end }
KEEP = {}
ops = {
 function(d) return any(d) end,
 function(d) local ok, e = pcall(any, d) return 1 end,
 function(d) local ok, e = xpcall(function() return any(d) end, function(m) any(1) return m end) return 1 end,
 function(d) local c = coroutine.create(function(x) any(d) coroutine.yield(1) any(d) return 2 end) THREADS[rnd(9)] = c coroutine.resume(c) any(d) coroutine.resume(c) return 1 end,
 function(d) local c = coroutine.wrap(function() for i = 1, 3 do any(d) coroutine.yield(i) end end) c() c() KEEP[rnd(5)] = c return 1 end,
 function(d) for i = 1, 3 do if KEEP[i] then pcall(KEEP[i]) end end return any(d) end,
 function(d) table.sort({ 3, 1, 2, 5, 4 }, function(a, b) any(d) return a < b end) return 1 end,
 function(d) return #string.gsub('abc', '.', function() any(d) return 'x' end) end,
 function(d) for a in string.gmatch('a b', '%a') do any(d) end return 1 end,
 function(d) local t = setmetatable({}, mt) local x = t.a + 1 t.b = 2 x = t + t x = t == setmetatable({}, mt) x = t < t x = t .. 'a' x = #t x = tostring(t) for k in pairs(t) do end return t(d) end,
 function(d) return host(function() return any(d) end) end,
 function(d) return host(coroutine.wrap(function() any(d) return host(function() any(d) return 1 end) end)) end,
 function(d) package.loaded.m, package.preload.m = nil, function() any(d) return { 1 } end return #require('m') end,
 function(d) return load('local a = ... return a(' .. d .. ')')(any) end,
 function(d) local function f(...) local a, b, c = ... return any(d), select('#', ...) end return (f(1, nil, 3, nil)) end,
 function(d) local s = ('ab'):rep(rnd(3000)) s = s:gsub('a', 'bb') return #s end,
 function(d) local t = {} for i = 1, rnd(4000) do t[i] = { i } end return #t end,
 function(d) local r = {} for k, v in pairs({ a = 1, 2, 3 }) do r[k] = any(d) end return ({ any(d), x = { any(d) }, any(d) })[1] end,
 function(d) return #table.concat({ ('x'):rep(rnd(2000)), tostring(setmetatable({}, mt)), any(d) }, ',') end,
 function(d) return #string.format('%s %s', setmetatable({}, mt), any(d)) end,
 function(d) local c c = coroutine.create(function() any(d) return coroutine.resume(c) end) THREADS[rnd(9)] = c coroutine.resume(c) return 1 end,
 function(d) local f = setmetatable({}, { __index = mt.__index, __call = function(_, ...) any(d) return ... end }) return (pcall(f, 1)) and 1 end,
 function(d) return #json.parse('[' .. ('[1],'):rep(rnd(30000)) .. '1]') end,
 function(d) local t = {} for i = 1, rnd(9000) do t[i] = i * 7919 % 1000 end table.sort(t) return #t end,
 function(d) return json.parse(json.serialize({ a = { any(d) } })).a[1] end,
}
function go() return any(6) end
-- How many tables fit into a megabyte.
function room() local n = 0 pcall(function() local t = {} while true do n = n + 1 t[n] = { n } end end) return n end
-- No coroutine may still look as if it ran.
THREADS = {}
function forget() for i, c in pairs(THREADS) do local st = coroutine.status(c) if st ~= 'dead' and st ~= 'suspended' then error('a coroutine is ' .. st) end end THREADS = {} KEEP = {} package.loaded.m = nil package.preload.m = nil end
function probe()
  local out = {}
  local function add(...) for i = 1, select('#', ...) do out[#out + 1] = tostring((select(i, ...))) end end
  local n = 0 local function deep() n = n + 1 return 1 + deep() end add(pcall(deep)) add(n)
  n = 0 local function pc() n = n + 1 local a, b = pcall(pc) return b end add(pc(), n)
  n = 0 local function gs() n = n + 1 return (string.gsub('a', 'a', gs)) end add(pcall(gs)) add(n)
  n = 0 local function ho() n = n + 1 return host(ho) end add(pcall(ho)) add(n)
  local co, main = coroutine.running() add(main, coroutine.status(co), debug.traceback('t'))
  add(coroutine.resume(coroutine.create(function(...) add(select('#', ...)) add(coroutine.yield(5)) return 6, 7 end), 1, nil, 3))
  add(pcall(coroutine.yield, 1)) add(pcall(error, { 1 }) == false) add(select(2, pcall(function() local x = nil + 1 end)))
  add(select('#', (function(...) return ... end)(1, nil, nil)))
  return table.concat(out, ' ')
end
