-- Storing a value into the first empty slot of a large array costs time in proportion to the
-- number of elements after it, every time. The table keeps #t up to date on every store
-- (Table.ExtendLength walks from the refilled key to the next nil). Clearing a cell and
-- filling it again is then O(n) per pair instead of O(1).
--
-- Expected (Lua 5.2.4, same machine): each line well under 0.01 s
--   n = 100000    2000 x (t[i] = nil; t[i] = 1)    0.000 s
--   n = 200000    2000 x (t[i] = nil; t[i] = 1)    0.000 s
--   n = 400000    2000 x (t[i] = nil; t[i] = 1)    0.000 s
-- Actual (this fork, .NET 8): the time doubles with n
--   n = 100000    2000 x (t[i] = nil; t[i] = 1)    about 0.3 s
--   n = 200000    2000 x (t[i] = nil; t[i] = 1)    about 0.6 s
--   n = 400000    2000 x (t[i] = nil; t[i] = 1)    about 1.2 s
for _, n in ipairs { 100000, 200000, 400000 } do
  local t = {}
  for i = 1, n do t[i] = 0 end
  local c = os.clock()
  for i = 1, 2000 do
    t[i] = nil
    t[i] = 1
  end
  print(string.format("n = %d    2000 x (t[i] = nil; t[i] = 1)    %.3f s", n, os.clock() - c))
end
