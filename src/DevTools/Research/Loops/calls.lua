local floor, type, select, tostring = math.floor, type, select, tostring
local function f(a, b) return a + b end
return function(n) local s = 0 for i = 1, n * 50 do s = s + floor(i / 3) + f(i, 1) + select('#', i, i) + #tostring(i) if type(s) ~= 'number' then s = 0 end end return s end
