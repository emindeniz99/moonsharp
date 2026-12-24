-- What only a Lua 5.2 script can write (see good.lua).

-- long parameters take numbers and int64; long values come back as int64.
local p = Player.__new("ann", 50)
p:AddScore(int64("9007199254740993"))
p:AddScore(1)
assert(int64.tostring(p.Score) == "9007199254740994")
assert(int64.is(p.Id))

-- A C# int takes any number, and drops the fraction.
local item = Item.__new()
item.Quantity = 5
p.Inventory:Add(item)
assert(p.Inventory[p.Health / 100].Quantity == 5)

assert(bit32.band(6, 3) == 2)
assert(unpack({ 1, 2 }) == 1)
assert(math.pow(2, 3) == 8)
assert(math.log10(100) == 2)
