-- Loops beside ops.lua, in its format. The text differs in each load: NovaSharp keeps compiled scripts by their text.
local cases = {}
local function case(name, n, f) cases[#cases + 1] = {name, n, f} end
local text = ("local function f(a, b) local t = { x = a, y = b, 1, 2 } for i = 1, #t do t.x = t.x + t[i] * i end if t.x > 10 and b then return t.x, 'big' else return -t.y end end "):rep(30)
local count = 0
case("load_5kb_new", 20, function(n) for i = 1, n do count = count + 1 assert(load(text .. "--" .. count)) end end)
case("load_tiny_new", 500, function(n) for i = 1, n do count = count + 1 assert(load("local t = {} for i = 1, 10 do t[i] = i * 2 end return t --" .. count)) end end)
for _, c in ipairs(cases) do CASE(c[1], c[3], c[2]) end
