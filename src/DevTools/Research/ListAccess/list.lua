-- list.lua: t[i], t[i] = v and appends, in the form of ops.lua (OPS=list.lua VmLoops/count.sh). Subtract the empty loop.
local N = 100000
CASE("empty", function(n) local z for i = 1, n do end return z end, N)
CASE("read_array", function(n) local t, z = {"a", "b", "c"} for i = 1, n do z = t[2] end return z end, N)
CASE("read_numbers", function(n) local t, z = {1, 2, 3} for i = 1, n do z = t[2] end return z end, N)
CASE("read_nil", function(n) local t, z = {"a", "b", "c"} for i = 1, n do z = t[9] end return z end, N)
CASE("write_array", function(n) local t, z = {"a", "b", "c"} for i = 1, n do t[2] = "d" end return z end, N)
CASE("write_numbers", function(n) local t, z = {1, 2, 3} for i = 1, n do t[2] = 5 end return z end, N)
CASE("length", function(n) local t, z = {1, 2, 3} for i = 1, n do z = #t end return z end, N)
CASE("append_array", function(n) local t for i = 1, n do if i % 64 == 1 then t = {"a"} end t[#t + 1] = "d" end return t end, N)
CASE("append_numbers", function(n) local t for i = 1, n do if i % 64 == 1 then t = {1} end t[#t + 1] = 5 end return t end, N)
CASE("append_by_index", function(n) local t for i = 1, n do local k = i % 64 if k == 0 then t = {} end if t then t[k + 1] = "d" end end return t end, N)
CASE("append_new_table", function(n) local t for i = 1, n do t = {} t[1] = "d" end return t end, N)
