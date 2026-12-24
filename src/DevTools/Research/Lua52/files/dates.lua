local seed = 7
local function rnd(n) seed = (seed * 16807) % 2147483647 return seed % n end
local fmts = {}
for c in ("aAbBcdDeFgGHIjmMnprRStTuUVwWxXyYzZ%hC"):gmatch('.') do fmts[#fmts+1] = '%' .. c end
local function show(...) local t = {...} for i = 1, select('#', ...) do t[i] = tostring(t[i]) end return table.concat(t, ' ') end
for i = 1, 1500 do
  local t = i <= 200 and (i - 100) * 86400 * 97 + rnd(86400) or rnd(2147483647) * (i % 3 == 0 and -1 or 1) + (i % 5) * 1e9
  for _, u in ipairs{'!', ''} do for _, f in ipairs(fmts) do io.write(t, ' ', u, f, ' ', show(pcall(os.date, u .. f, t)), '\n') end
    local ok, d = pcall(os.date, u .. '*t', t)
    if ok and d then io.write(t, u, ' *t ', d.year, ' ', d.month, ' ', d.day, ' ', d.hour, ' ', d.min, ' ', d.sec, ' ', d.wday, ' ', d.yday, ' ', tostring(d.isdst), '\n')
      if u == '' then io.write('back ', show(pcall(os.time, d)), '\n') d.isdst = nil io.write('nodst ', show(pcall(os.time, d)), '\n') end
    else io.write(t, u, ' *t ', show(ok, d), '\n') end end
end
for i = 1, 4000 do
  local d = { year = 1900 + rnd(300), month = rnd(40) - 12, day = rnd(100) - 40, hour = rnd(100) - 40, min = rnd(300) - 100, sec = rnd(300) - 100 }
  if rnd(6) == 0 then d.hour = nil end if rnd(6) == 0 then d.min = nil end if rnd(6) == 0 then d.sec = nil end
  local x = rnd(4) if x == 0 then d.isdst = true elseif x == 1 then d.isdst = false end
  io.write(show('T', d.year, d.month, d.day, d.hour, d.min, d.sec, d.isdst, pcall(os.time, d)), '\n')
end
