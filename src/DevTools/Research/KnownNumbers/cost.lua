-- cost.lua: what one instruction costs, in the form of ops.lua (OPS=cost.lua VmLoops/count.sh). Subtract the empty loop.
local filter = arg and arg[1]
local N = 100000
CASE("empty", function(n) local x = 1 for i = 1, n do end return x end, N)
CASE("move", function(n) local x, y = 1, 2 for i = 1, n do x = y end return x end, N)
CASE("add_integers", function(n) local x, y = 1, 2 local z for i = 1, n do z = x + y end return z end, N)
CASE("add_floats", function(n) local x, y = 1.5, 2.5 local z for i = 1, n do z = x + y end return z end, N)
CASE("add_mixed", function(n) local x, y = 1.5, 2 local z for i = 1, n do z = x + y end return z end, N)
CASE("mul_float_k", function(n) local x = 1.5 local z for i = 1, n do z = x * 0.016 end return z end, N)
CASE("add_integer_k", function(n) local x = 1 local z for i = 1, n do z = x + 1 end return z end, N)
CASE("less_integers", function(n) local x = 1 local z for i = 1, n do if x < 0 then z = 1 end end return z end, N)
CASE("less_floats", function(n) local x = 1.5 local z for i = 1, n do if x < 0.0 then z = 1 end end return z end, N)
CASE("less_mixed", function(n) local x = 1.5 local z for i = 1, n do if x < 0 then z = 1 end end return z end, N)
