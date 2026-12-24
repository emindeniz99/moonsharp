-- random calls of every library function; results and odd values feed later calls. Deterministic for a seed.
local seed, rounds, trace = SEED, ROUNDS, TRACE
local rnd = function(n) seed = (seed * 16807) % 2147483647 return seed % n + 1 end
local pcall, type, tostring, select, setmetatable, pairs, rawget, unpack, rep, cw, cc, clock = pcall, type, tostring, select, setmetatable, pairs, rawget, table.unpack, string.rep, coroutine.wrap, coroutine.create, os.clock
local bad = {}
for _, f in pairs{os.exit, os.execute, os.remove, os.rename, os.tmpname, io.tmpfile, io.popen, io.open, io.read, io.lines, io.output, io.input, io.close, debug and debug.debug, os.setlocale, dofile, loadfile, io.write, print} do bad[f] = true end
local fns, seen = {}, {}
local function walk(t, name, d)
  if seen[t] or d > 4 then return end seen[t] = true
  local ks = {} for k in pairs(t) do if type(k) == 'string' then ks[#ks + 1] = k end end table.sort(ks)
  for _, k in pairs(ks) do local v = rawget(t, k)
    if type(v) == 'function' and not bad[v] and k ~= 'arm' and k ~= 'TRACEF' and k ~= 'load' or k == 'load' then fns[#fns + 1] = { v, name .. k } elseif type(v) == 'table' then walk(v, name .. k .. '.', d + 1) end end
end
walk(_G, '', 0)
local inf = 1/0
local base = { false, true, 0, -0, 1, 2, 3, -1, -2, 0.5, 10, 16, 36, 255, 256, 1000, 2^31, 2^31-1, -2^31, 2^32, 2^53, 2^63, -2^63, 1e300, -1e300, inf, -inf, inf-inf,
  '', 'a', 'abc', '10', '0x10', '%', '%d', '%s%s', '%99.99f', '%q', '(.*)', '%b()', '%f[%w]', '[a-z]*', '^(a*)$', '%1', '\0', 'x\0y', '*a', 'r', 'k', 'count', 'collect', 'n',
  'return 1', 'return ...', 'x = = 1', '{"a":[1,2,{"b":null}]}', '[1,2', '1 + 1', 'x.y', 'MoonSharp_dump_b64::', 'MoonSharp_dump_b64::AAAA', 'MoonSharp_dump_b64::!!', rep('a', 300), rep('(', 250), '#', '\255\254', '\u{0}', 'int64', '__index' }
local pool, np = {}, 0
local function put(v) if v == nil then return end if np < 400 then np = np + 1 pool[np] = v else pool[rnd(400)] = v end end
local depth = 0
local function call(...) end
local function any()
  local r = rnd(20)
  if r <= 7 then return base[rnd(#base)] end
  if r <= 13 and np > 0 then return pool[rnd(np)] end
  if r == 14 then return nil end
  if r == 15 then return fns[rnd(#fns)][1] end
  if r == 16 then return {} end
  if r == 17 then local t = {} for i = 1, rnd(6) do t[i] = pool[rnd(np + 1)] end return t end
  if r == 18 then return function(...) depth = depth + 1 if depth < 3 then call() end depth = depth - 1 return ... end end
  if r == 19 then local a = any() return function() return a end end
  return cc(fns[rnd(#fns)][1])
end
local events = { '__index', '__newindex', '__call', '__tostring', '__len', '__eq', '__lt', '__le', '__concat', '__add', '__sub', '__mul', '__div', '__mod', '__pow', '__unm', '__pairs', '__ipairs', '__metatable', '__mode', '__gc', '__iterator' }
local ops = {
  function(a, b) return a + b end, function(a, b) return a .. b end, function(a, b) return a < b end, function(a, b) return a <= b end, function(a, b) return a == b end,
  function(a, b) return #a end, function(a, b) return -a end, function(a, b) return a[b] end, function(a, b) a[b] = 1 end, function(a, b) a[b] = nil end, function(a, b) return a(b) end, function(a, b) return a:b(b) end,
  function(a, b) for k, v in a, b do return k, v end end, function(a, b) for k, v in pairs(a) do return k, v end end, function(a, b) for i = 1, a do if i > 100 then return end end end, function(a, b) return { a, b, [a] = b } end,
  function(a, b) return a % b end, function(a, b) return a ^ b end, function(a, b) return (a.x).y end, function(a, b) return cw(a)(b) end, function(a, b) local c = cc(a) coroutine.resume(c, b) return c end,
}
local function show(v) local ok, s = pcall(function() if type(v) == 'string' then return string.format('%q', #v > 60 and v:sub(1, 60) or v) elseif type(v) == 'number' then return tostring(v) end return type(v) end) return s end
local count = 0
call = function()
  count = count + 1
  local k = rnd(10)
  local f, name
  if k <= 7 then local e = fns[rnd(#fns)] f, name = e[1], e[2] elseif k <= 9 then local i = rnd(#ops) f, name = ops[i], 'op' .. i
  else
    f, name = function(t, m) local mt = {} for i = 1, rnd(4) do mt[events[rnd(#events)]] = any() end return setmetatable({}, mt) end, 'mt'
  end
  local n = rnd(5) - 1
  local a, b, c, d = any(), any(), any(), any()
  -- keep memory in bounds
  if name == 'string.rep' and type(b) == 'number' and b > 1000 then b = 1000 end
  if type(a) == 'string' and #a > 1e5 then a = 'big' end
  if trace then TRACEF(count .. ' ' .. depth .. ' ' .. name .. '(' .. (n > 0 and show(a) or '') .. (n > 1 and ', ' .. show(b) or '') .. (n > 2 and ', ' .. show(c) or '') .. (n > 3 and ', ' .. show(d) or '') .. ')') end
  local ok, r1, r2
  if n == 0 then ok, r1, r2 = pcall(f) elseif n == 1 then ok, r1, r2 = pcall(f, a) elseif n == 2 then ok, r1, r2 = pcall(f, a, b) elseif n == 3 then ok, r1, r2 = pcall(f, a, b, c) else ok, r1, r2 = pcall(f, a, b, c, d) end
  if rnd(3) == 1 then put(r1) end if rnd(6) == 1 then put(r2) end
  return r1
end
arm()
for i = 1, rounds do call() end
return count, #fns
