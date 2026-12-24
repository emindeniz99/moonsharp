-- Six workloads after the descriptions on WaaS's performance page, written here. Runs on Lua 5.1 to 5.5.
local ONLY = arg and arg[1]
local W = {}
local function fib(n) if n < 2 then return n end return fib(n-1) + fib(n-2) end
W[1] = {"fib30", function() return fib(30) end}
W[2] = {"sieve1M", function()
  local n, c = 1000000, 0
  local t = {}
  for i = 2, n do t[i] = true end
  for i = 2, n do
    if t[i] then c = c + 1 for j = i*i, n, i do t[j] = false end end
  end
  return c end}
W[3] = {"mandel200", function()
  local n, s = 200, 0
  for y = 0, n-1 do
    local ci = 2.0*y/n - 1.0
    for x = 0, n-1 do
      local cr, zr, zi, k = 2.0*x/n - 1.5, 0.0, 0.0, 0
      while k < 50 do
        local a, b = zr*zr, zi*zi
        if a + b > 4.0 then break end
        zi = 2.0*zr*zi + ci
        zr = a - b + cr
        k = k + 1
      end
      s = s + k
    end
  end
  return s end}
W[4] = {"strings20k", function()
  local h = 0
  for i = 1, 20000 do
    local s = string.format("%d,%s,%d", i, "item", i*7)
    for p in s:gmatch("[^,]+") do
      for k = 1, #p do h = (h*31 + p:byte(k)) % 1000003 end
    end
  end
  return h end}
W[5] = {"sort200k", function()
  local t, x = {}, 12345
  for i = 1, 200000 do x = (x*16807) % 2147483647 t[i] = x end
  table.sort(t)
  local s = 0
  for i = 1, 200000, 1000 do s = (s + t[i]) % 1000003 end
  return s end}
W[6] = {"map500k", function()
  local t, x, c = {}, 12345, 0
  for i = 1, 500000 do
    x = (x*16807) % 2147483647
    local k = x % 100003
    local v = t[k]
    if v then t[k] = v + 1 else t[k] = 1 c = c + 1 end
  end
  return c end}
local clock = os.clock
for _, w in ipairs(W) do
  if not ONLY or ONLY == "" or w[1] == ONLY then
    local r = w[2]() w[2]() w[2]()
    if PAUSE then PAUSE() end
    w[2]()
    local best, all = 1e9, {}
    for i = 1, 9 do
      collectgarbage()
      local t0 = clock() local r2 = w[2]() local t = (clock() - t0)*1000
      assert(r2 == r) all[i] = t if t < best then best = t end
    end
    table.sort(all)
    print(string.format("%s\t%.2f\t%.2f\t%d", w[1], best, all[5], r))
  end
end
