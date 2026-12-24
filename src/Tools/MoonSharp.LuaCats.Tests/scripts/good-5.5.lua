-- What only a Lua 5.5 script can write (see good.lua).

-- long values are integers, exact beyond 2^53.
local p = Player.__new("ann", 50)
p:AddScore(9007199254740993)
p:AddScore(1)
assert(p.Score == 9007199254740994)
assert(math.type(p.Id) == "integer" and p.Id & 1 >= 0)
assert(math.type(p.Health) == "float")

local item = Item.__new()
item.Quantity = 7
p.Inventory:Add(item)
item.Quantity = item.Quantity // 2
assert(p.Inventory[0].Quantity == 3)
assert(p.Inventory[math.floor(p.Health / 100)] ~= nil)
assert(game.lives << 1 == 6 and game.gravity > 9)

local limit <const> = 2
do
	local guard <close> = setmetatable({}, { __close = function() p:AddScore(limit) end })
	assert(guard)
end
assert(p.Score == 9007199254740996)

assert(math.tointeger(3.0) == 3 and math.maxinteger > 0 and math.ult(1, 2))
assert(utf8.len(utf8.char(233)) == 1 and utf8.codepoint(utf8.char(8364)) == 8364)
assert(string.unpack("<i4", string.pack("<i4", 7)) == 7)
assert(table.move({ 1, 2 }, 1, 2, 2)[3] == 2)
assert(#table.create(4) == 0)
assert(coroutine.isyieldable() == false)
assert(os.time() | 0 > 0)
collectgarbage("incremental")
warn("a", "b")

-- The rest of the file uses only the globals it names.
global assert, Player
assert(Player.MaxLevel == 99)
