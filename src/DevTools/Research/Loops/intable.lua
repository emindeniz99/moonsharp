local map = {}
for i = 1, 25 do map[i] = i map['k' .. i] = i end
return function(n) local s = 0 for i = 1, n do for k, v in map do s = s + v end end return s end
