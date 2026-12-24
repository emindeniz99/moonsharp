local list = {}
for i = 1, 50 do list[i] = i end
return function(n) local s = 0 for i = 1, n do for j, v in ipairs(list) do s = s + v end end return s end
