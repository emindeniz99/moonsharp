-- math.ldexp computes m * 2^e with Math.Pow: 2^e overflows or underflows before the product is formed,
-- and the exponent is rounded instead of truncated.
-- Expected (Lua 5.2.4):
--   true true true
--   0   8.9884656743116e+307   true   2
-- Actual (this fork):
--   false false false
--   nan   inf   false   4
local function roundtrips(x) return math.ldexp(math.frexp(x)) == x end
print(roundtrips(1e308), roundtrips(2^1023), roundtrips(1.7976931348623157e308))
print(math.ldexp(0, 1024), math.ldexp(0.5, 1024), math.ldexp(2^60, -1100) == 2^-1040, math.ldexp(1, 1.5))
