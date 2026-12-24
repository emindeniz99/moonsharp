-- Calls every library function with odd arguments, in sixteen ways (a statement, a tail call, pcall, a
-- coroutine, a metamethod, an iterator, a function that table.sort or string.gsub calls, ...) and prints the
-- error or "ok" of each. compare.py compares the output of two interpreters. Half a million lines.
local unpack = table.unpack
local V = {
  {'nil', nil}, {'1', 1}, {'-1', -1}, {'1.5', 1.5}, {'0', 0}, {"'x'", 'x'}, {"'3'", '3'}, {"'%'", '%'}, {"'('", '('}, {"'%d'", '%d'}, {'{}', {}}, {'{1,2}', {1, 2}}, {'f', function() end}, {'true', true}, {'nan', 0/0}, {'mt', setmetatable({}, {__index = function() error('idx') end})}, {'co', coroutine.create(function() end)},
}
local skip = {['os.exit'] = 1, ['debug.debug'] = 1, ['io.read'] = 1, ['io.lines'] = 1, ['io.write'] = 1, ['io.close'] = 1, ['io.output'] = 1, ['io.input'] = 1, ['io.popen'] = 1, ['io.open'] = 1, ['io.tmpfile'] = 1, ['io.flush']=1, ['os.remove'] = 1, ['os.rename'] = 1, ['os.execute'] = 1, ['os.tmpname'] = 1, ['os.setlocale'] = 1, ['debug.sethook'] = 1, ['debug.setmetatable'] = 1, ['debug.getregistry'] = 1, ['coroutine.yield'] = 1, print = 1, ['collectgarbage'] = 1, ['os.getenv']=1, dofile=1, loadfile=1, ['debug.gethook']=1, ['debug.upvalueid']=1,['debug.upvaluejoin']=1,['debug.getuservalue']=1,['debug.setuservalue']=1,['package.loadlib']=1}
local real = {'string', 'table', 'math', 'bit32', 'os', 'io', 'coroutine', 'debug'}
local fns = {}
for _, n in ipairs {'assert', 'error', 'getmetatable', 'ipairs', 'load', 'next', 'pairs', 'pcall', 'rawequal', 'rawget', 'rawlen', 'rawset', 'require', 'select', 'setmetatable', 'tonumber', 'tostring', 'type', 'xpcall'} do fns[#fns + 1] = {n, _G[n]} end
local want = {string = 'byte char dump find format gmatch gsub len lower match rep reverse sub upper', table = 'concat insert pack remove sort unpack', math = 'abs acos asin atan atan2 ceil cos cosh deg exp floor fmod frexp ldexp log max min modf pow rad random randomseed sin sinh sqrt tan tanh', bit32 = 'arshift band bnot bor btest bxor extract lrotate lshift replace rrotate rshift', os = 'clock date difftime time', io = 'type', coroutine = 'create resume running status wrap', debug = 'getinfo getlocal getmetatable getupvalue setlocal traceback'}
for _, lib in ipairs(real) do for f in want[lib]:gmatch('%S+') do if not skip[lib .. '.' .. f] and _G[lib] and _G[lib][f] then fns[#fns + 1] = {lib .. '.' .. f, _G[lib][f]} end end end
local function show(ok, e)
  if ok then return 'ok' end
  if type(e) ~= 'string' then return 'ERR ' .. type(e) end
  return 'ERR ' .. e:gsub('0x%x+', 'PTR'):gsub('(%a+): %x%x%x%x%x%x%x%x+', '%1: PTR'):gsub('\n.*', '')
end
local kinds = {
  {'call', 'local a = NAME(ARGS) return a'}, {'tail', 'return NAME(ARGS)'}, {'stat', 'NAME(ARGS)'}, {'pcall', false}, {'two', 'local a, b = NAME(ARGS) return b, a'}, {'arg', 'type(NAME(ARGS))'},
  {'co', 'local ARGN = ARGS local ok, e = coroutine.resume(coroutine.create(function() local a = NAME(ARGN) return a end)) if not ok then error(e, 0) end'},
  {'cotop', 'local ARGN = ARGS local ok, e = coroutine.resume(coroutine.create(NAME), ARGN) if not ok then error(e, 0) end'},
  {'mt', 'local t = setmetatable({}, {__index = NAME}) local a = t[P1] return a'}, {'it', 'for _ in NAME, P1 do break end'},
  {'cat', 'return #tostring(NAME(ARGS)) + 1'}, {'par', 'return (NAME(ARGS))'}, {'xp', 'local ARGN = ARGS local ok, e = xpcall(NAME, function(m) return m end, ARGN) if not ok then error(e, 0) end'},
  {'wrap', 'local ARGN = ARGS return coroutine.wrap(NAME)(ARGN)'}, {'sort', 'table.sort({1, 2, 3}, NAME)'}, {'gsub', "string.gsub('abc', '%w', NAME)"},
}
local cache = {}
local function get(name, k, n)
  local key = name .. k[1] .. n
  if cache[key] then return cache[key] end
  local ps, ns = {}, {} for i = 1, n do ps[i] = 'P' .. i ns[i] = 'q' .. i end
  local body = k[2]
  if n == 0 then body = body:gsub('local ARGN = ARGS', '') body = body:gsub(', ARGN', '') end
  body = body:gsub('NAME', name):gsub('ARGN', table.concat(ns, ', ')):gsub('ARGS', table.concat(ps, ', '))
  local f = assert(load('local P1, P2, P3 = ... ' .. body, '=c'))
  cache[key] = f
  return f
end
local function try(name, f, argn, n, ...)
  for _, k in ipairs(kinds) do
    if k[2] then io.write(name, '(', argn, ') ', k[1], ' ', show(pcall(get(name, k, n), ...)), '\n')
    else io.write(name, '(', argn, ') ', k[1], ' ', show(pcall(f, ...)), '\n') end
  end
end
for _, p in ipairs(fns) do
  local name, f = p[1], p[2]
  try(name, f, '', 0)
  for _, a in ipairs(V) do
    try(name, f, a[1], 1, a[2])
    for _, b in ipairs(V) do
      try(name, f, a[1] .. ',' .. b[1], 2, a[2], b[2])
    end
  end
  for _, c in ipairs {{'x', 1, {}}, {'x', {}, 1}, {{}, 1, 'x'}, {{}, 'x', 1}, {'x', 'x', {}}, {'x', 'x', '%9'}, {'x', '.', '%'}, {{1}, ',', {}}, {{{}}, ','}, {1, 2, 3}, {'x', 1, nil}, {{3, 'x', 1}}, {{1, 2, 3}, function() error('cmp') end}, {'%d', 'x'}, {'%d %d', 1}, {'%y', 1}, {'%', 1}, {'%100d', 1}, {'%s'}, {'x', 'x', function() error('cb') end}, {'x', '(', 'x'}, {'x', '%f', 'x'}, {'x', '[a', 'x'}, {'x', '%b', 'x'}} do
    local s = {} for i = 1, 3 do s[i] = type(c[i]) == 'string' and ("'" .. c[i] .. "'") or type(c[i]) end
    try(name, f, 'X' .. table.concat(s, ','), 3, c[1], c[2], c[3])
  end
end
