local inspect = require 'inspect'
local t = { 1, 2, 'three', { x = 1, y = { deep = true } }, name = 'thing', [10] = 'ten', [1.5] = 'float', [true] = 'yes' }
print(inspect(t))
print(inspect(t, { depth = 1 }))
print(inspect({ a = 1, b = 'x\ny"z', c = {} }, { newline = ' ', indent = '' }))
print(inspect(setmetatable({ 1 }, { __index = { parent = true } })))
print(inspect('text'), inspect(12), inspect(1.25), inspect(nil), inspect(false))
print(inspect({ 1, 2, 3 }, { process = function(item, path) if item ~= 2 then return item end end }))
