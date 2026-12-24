local map = {}
for i = 1, 50 do map['k' .. i] = i end
return function(n) local s = 0 for i = 1, n do for k, v, w in pairs(map) do s = s + v end end return s end
