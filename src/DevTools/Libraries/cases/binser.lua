local binser = require 'binser'
local function hex(s) return (s:gsub('.', function(c) return ('%02x'):format(c:byte()) end)) end
print(hex(binser.serialize(1)), hex(binser.serialize(-300)), hex(binser.serialize(1.5)), hex(binser.serialize('hi', true, nil)))
local data = binser.serialize({ 1, 2, name = 'x', nested = { 1.25, { deep = false } } }, 'second', 2^40, -0.0)
local values, count = binser.deserialize(data)
print(count, values[1][1], values[1].name, values[1].nested[1], values[1].nested[2].deep, values[2], values[3] == 2^40, 1 / values[4])
local shared = {} local back = binser.deserializeN(binser.serialize({ shared, shared }), 1)
print(back[1] == back[2], pcall(binser.deserialize, '\255\255'))
print(binser.deserializeN(binser.serialize(math.huge, -math.huge, 123456789012), 3))
