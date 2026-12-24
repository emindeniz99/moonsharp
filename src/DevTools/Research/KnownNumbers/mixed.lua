-- mixed.lua: what an operation costs with two integers, two floats and one of each, in the form of ops.lua
-- (OPS=mixed.lua VmLoops/count.sh). Subtract the empty loop.
local N = 100000
local function case(name, body, x, y)
  CASE(name, assert(load("local x, y = " .. x .. ", " .. (y or 1) .. " local t = {1, 2, 3, 4} local floor, max, abs, fmod = math.floor, math.max, math.abs, math.fmod "
    .. "return function(n) local x, y, t = x, y, t local z for i = 1, n do " .. body .. " end return z end"))(), N)
end
case("empty", "", 1)
for _, o in ipairs{{"lt", "if x < y then z = nil end"}, {"le", "if x <= y then z = nil end"}, {"eq", "if x == y then z = nil end"},
    {"add", "z = x + y"}, {"sub", "z = x - y"}, {"mul", "z = x * y"}, {"div", "z = x / y"}, {"mod", "z = x % y"}, {"idiv", "z = x // y"}, {"pow", "z = x ^ y"},
    {"max", "z = max(x, y)"}, {"fmod", "z = fmod(x, y)"}} do
  case(o[1] .. "_int", o[2], "5", "2")
  case(o[1] .. "_float", o[2], "5.5", "2.5")
  case(o[1] .. "_float_int", o[2], "5.5", "2")
  case(o[1] .. "_int_float", o[2], "5", "2.5")
end
case("lt_float_k", "if x < 2 then z = nil end", "5.5")
case("eq_float_k", "if x == 2 then z = nil end", "5.5")
case("add_float_k", "z = x + 2", "5.5")
case("mul_float_k", "z = x * 2", "5.5")
case("mod_float_k", "z = x % 2", "5.5")
case("mod_negative", "z = x % y", "-5", "3")
case("unm_int", "z = -x", "5")
case("unm_float", "z = -x", "5.5")
for _, o in ipairs{{"int", "2"}, {"float", "2.0"}} do
  case("get_" .. o[1], "z = t[x]", o[2])
  case("set_" .. o[1], "t[x] = y", o[2])
  case("floor_" .. o[1], "z = floor(x)", o[2])
  case("abs_" .. o[1], "z = abs(x)", o[2])
end
CASE("for_float", function(n) local z for i = 1.0, n do end return z end, N)
-- The start of a loop that runs once.
for _, o in ipairs{{"loop_step1", "1, 1"}, {"loop_step2", "1, 1, 2"}, {"loop_down", "1, 1, -1"}, {"loop_float_limit", "1, 1.5"}, {"loop_float_start", "1.5, 2"}, {"loop_float_step", "1, 1, 0.5"}, {"loop_none", "2, 1"}, {"loop_none_down", "1, 2, -1"}} do
  case(o[1], "for j = " .. o[2] .. " do end", "1")
end
