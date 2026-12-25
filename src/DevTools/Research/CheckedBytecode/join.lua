local a, b, c, d = 'a', 'b', 3, 4.5 return a .. b .. c .. d
----
local t = {} for i = 1, 4 do t[#t + 1] = i .. ':' .. i * 2 .. ';' end return table.concat(t), #t
----
local function f(x) return x .. x end local s = f('p') .. f('q') .. f(1) .. f(2) .. 'e' return s, #s
----
local a = 'x' local s = a .. a .. a .. a .. a .. a .. a .. a .. a .. a .. a .. a .. a return s
----
local m = setmetatable({}, { __concat = function(l, r) return 'M' end }) local ok, e = pcall(function() return 'a' .. 'b' .. m .. 'c' .. 1 end) return ok, e
----
local ok, e = pcall(function() local n return 'a' .. 'b' .. n .. 'c' end) return ok, type(e)
----
local s, n = 'p', 0 for i = 1, 3 do if i == 2 then goto skip end s = s .. i .. s .. n n = n + 1 ::skip:: end return s
----
local t = { name = 'n', 1, 2 } local s = t.name .. t[1] .. (t[2] or 'z') .. #t return s .. s
