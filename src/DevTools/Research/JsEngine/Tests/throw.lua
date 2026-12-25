-- The loops of throw.js in Lua, for the host of ../../Rivals: pcall instead of try. An error with a text gets its place there, one that is a value does not.
local toint = math.tointeger
local cases = {}
local function case(name, n, f) cases[#cases + 1] = {name, n, function(n) return f(toint and toint(n) or n) end} end
local function same(a) return a end
local function fails(a) error("x") end
local function gives(a) error(a) end
local function wrong(a) return a.b.c end
local function deep(n, f) if n == 0 then return f(1) end return deep(n - 1, f) + 1 end
case("no_error", 100000, function(n) local s = 0 for i = 1, n do local ok, v = pcall(same, i) s = v end return s end)
case("error", 10000, function(n) local c = 0 for i = 1, n do if not pcall(fails, i) then c = c + 1 end end return c end)
case("value", 10000, function(n) local c = 0 for i = 1, n do if not pcall(gives, i) then c = c + 1 end end return c end)
case("mistake", 10000, function(n) local c = 0 for i = 1, n do if not pcall(wrong, {}) then c = c + 1 end end return c end)
case("error_deep", 3000, function(n) local c = 0 for i = 1, n do if not pcall(deep, 20, fails) then c = c + 1 end end return c end)
case("value_deep", 3000, function(n) local c = 0 for i = 1, n do if not pcall(deep, 20, gives) then c = c + 1 end end return c end)
case("no_error_deep", 3000, function(n) local c = 0 for i = 1, n do if pcall(deep, 20, same) then c = c + 1 end end return c end)
case("message", 10000, function(n) local c = 0 for i = 1, n do local ok, e = pcall(fails, i) c = c + #e end return c end)
case("stack", 1000, function(n) local c = 0 for i = 1, n do local ok, e = xpcall(fails, debug.traceback, i) c = c + (#e > 10 and 1 or 0) end return c end)
for _, c in ipairs(cases) do
  if CASE then CASE(c[1], c[3], c[2]) else
    local best = math.huge
    for r = 1, 40 do local t = os.clock() c[3](c[2]) best = math.min(best, os.clock() - t) end
    print(string.format("%s\t%.1f", c[1], best / c[2] * 1e9))
  end
end
