local function count(to, j) if j < to then return j + 1 end end
return function(n) local s = 0 for i = 1, n do for j in count, 50, 0 do s = s + j end end return s end
