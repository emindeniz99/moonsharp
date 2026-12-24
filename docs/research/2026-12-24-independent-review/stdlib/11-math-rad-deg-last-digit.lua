-- math.rad and math.deg multiply and divide in another order than Lua (x * (pi / 180) and x / (pi / 180)),
-- so some results differ in the last bit.
-- Expected (Lua 5.2.4):  0.05235987755982989    5.7295779513082319e+101
-- Actual (this fork):    0.052359877559829883   5.7295779513082331e+101
print(string.format("%.17g  %.17g", math.rad(3), math.deg(1e100)))
