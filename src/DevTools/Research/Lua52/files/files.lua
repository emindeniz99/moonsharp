-- random files and random operations on them; every result is printed. Real Lua and MoonSharp must print the same.
local seed, count, dir = tonumber(TESTSEED or 1), tonumber(TESTCOUNT or 3000), TESTDIR or '/tmp'
local function rnd(n) seed = (seed * 16807) % 2147483647 return seed % n + 1 end
local function pick(t) return t[rnd(#t)] end
local function q(v) if type(v) ~= 'string' then return type(v) == 'userdata' and 'file' or tostring(v) end
  return '"' .. v:gsub('[^ -~]', function(c) return '\\' .. c:byte() end) .. '"' end
local function show(...) local t = {} for i = 1, select('#', ...) do t[i] = q((select(i, ...))) end return table.concat(t, ' ') end
local text = { 'a', 'bc', ' ', '\n', '\n', '\r\n', '\r', '12', '-3.5', '0x1F', '1e3', 'x', '.', '\t', '\n\n', 'word word', ('l'):rep(300), '\r\r\n', '+', '\26' }
local bytes = { '\255\254', '\254\255', '\239\187\191', '\200', '\128', '\195\169', '\r', '\n', 'a', 'b\r\n', '7 ', '\255', '\194' }
local function content(bin) local t = {} for i = 1, rnd(9) - 1 do t[i] = (bin and rnd(2) == 1) and pick(bytes) or pick(text) end return bin and table.concat(t) or (table.concat(t):gsub('\r', '')) end
local formats = { '*l', '*L', '*a', '*n', 0, 1, 2, 5, 100, 5000 }
local name = dir .. '/io.tmp'
for case = 1, count do
  local log = {}
  local function out(...) log[#log + 1] = show(...) end
  local bin = rnd(2) == 1
  local b = bin and 'b' or ''
  local start = content(bin)
  local f = assert(io.open(name, 'wb')) f:write(start) f:close()
  local mode = pick { 'r', 'r', 'r', 'r+', 'r+', 'w', 'w+', 'a', 'a+' }
  out('case', case, mode .. b, start)
  local how = rnd(8)
  if how == 1 and mode == 'r' and not bin then
    local fmts = {} for i = 1, rnd(3) - 1 do fmts[i] = pick(formats) end
    out('lines', unpack(fmts)) local n = 0
    out(pcall(function() for x, y in io.lines(name, unpack(fmts)) do out(x, y) n = n + 1 if n > 20 then break end end end))
  else
    f = io.open(name, mode .. b)
    if mode == 'a+' then f:seek('set') end -- where it starts is up to the C library
    local last
    for i = 1, rnd(8) do
      local op = pick { 'read', 'read', 'read', 'write', 'seek', 'lines', 'pos', 'flush', 'vbuf' }
      if (op == 'read' or op == 'lines') and last == 'write' or op == 'write' and last == 'read' then if not NOSYNC then out('sync', f:seek('cur', 0)) end end
      if op == 'read' then local fmts = {} for j = 1, rnd(3) - 1 do fmts[j] = pick(formats) end
        out('read', unpack(fmts)) out(f:read(unpack(fmts))) last = 'read'
      elseif op == 'lines' then local fm = pick(formats) out('flines', fm) local n = 0 local ok, e = pcall(function() for x in f:lines(fm) do out(x) n = n + 1 if n > 6 then break end end end)
        out(ok, e and (e:gsub('^.-:%d+: ', ''))) last = 'read'
      elseif op == 'write' then local s = content(bin) out('write', s) out(f:write(s, rnd(9))) last = 'write'
      elseif op == 'seek' then local w, o = pick { 'set', 'cur', 'end' }, rnd(12) - 4 out('seek', w, o) out(f:seek(w, o)) last = nil
      elseif op == 'pos' then out('pos', f:seek()) last = nil
      elseif op == 'flush' then out('flush', f:flush() and true)
      else out('vbuf', f:setvbuf(pick { 'no', 'full', 'line' })) end
    end
    out('close', f:close()) out(io.type(f))
    f = io.open(name, 'rb') out('after', f:read('*a')) f:close()
  end
  io.write(table.concat(log, ' | '), '\n')
end
os.remove(name)
