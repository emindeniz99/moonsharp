-- Lua 5.2 in a Lua 5.5 script, and fractions where C# takes an int (see bad.lua).

local p = Player.__new("ann")
p:AddScore(2.5) -- expect: param-type-mismatch
p:AddScore(p.Health) -- expect: param-type-mismatch
print(bit32.band(6, 3)) -- expect: undefined-global
print(unpack({ 1, 2 })) -- expect: undefined-global
print(loadstring) -- expect: undefined-global
print(math.pow(2, 3)) -- expect: deprecated
print(int64) -- expect: undefined-global
collectgarbage("setpause", 100) -- expect: param-type-mismatch
