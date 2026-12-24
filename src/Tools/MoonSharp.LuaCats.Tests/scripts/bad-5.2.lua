-- Lua 5.5 in a Lua 5.2 script (see bad.lua).

local p = Player.__new("ann")
print(p.Health // 2) -- expect: unsupport-symbol
print(utf8.char(233)) -- expect: undefined-global
warn("x") -- expect: undefined-global
print(p:AddScore("1")) -- expect: param-type-mismatch
