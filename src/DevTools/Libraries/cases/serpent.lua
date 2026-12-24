local serpent = require 'serpent'
local t = { 1, 2, 'three', { x = 1, y = { deep = true } }, name = 'thing', [10] = 'ten', flag = false, ratio = 0.5, big = 2^40 }
t.self = t
print(serpent.line(t, { comment = false }))
print(serpent.block({ list = { 1, 2, 3 }, name = 'a "quoted" name\n' }, { comment = false }))
print(serpent.dump({ a = 1, b = { c = 2 } }, { sortkeys = true }))
local copy = assert((loadstring or load)(serpent.dump(t)))()
print(copy.name, copy[4].y.deep, copy.self == copy, copy.big == 2^40, #copy)
print(serpent.line({ 1, 2, 3, n = 3, f = print }, { comment = false, sparse = false, nocode = true }))
