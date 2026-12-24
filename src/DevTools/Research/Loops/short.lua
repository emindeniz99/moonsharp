local map, list = { a = 1, b = 2, c = 3 }, { 1, 2, 3 }
return function(n) local s = 0 for i = 1, n do for k, v in pairs(map) do s = s + v end for j, v in ipairs(list) do s = s + v end end return s end
