local List, tablex, stringx = require 'pl.List', require 'pl.tablex', require 'pl.stringx'
local pretty, OrderedMap, class, seq = require 'pl.pretty', require 'pl.OrderedMap', require 'pl.class', require 'pl.seq'
local l = List { 5, 3, 8, 1 }
print(l:sort(), l:map(function(x) return x * 2 end), l:slice(2, 3), l:reduce('+'), l:contains(8), #l:filter(function(x) return x > 2 end))
print(pretty.write({ a = 1, b = { 1, 2 }, c = 'x' }, ''), tablex.deepcompare({ 1, { 2 } }, { 1, { 2 } }), tablex.size({ a = 1, b = 2 }))
print(stringx.split('a,b,,c', ','), stringx.strip('  x  ') .. '|', stringx.startswith('hello', 'he'), stringx.join('-', { 'a', 'b' }), ('%s=%d'):format('n', 3))
local m = OrderedMap() m:set('z', 1) m:set('a', 2) m:set('m', 3)
print(m:keys(), m:values(), tablex.keys(tablex.index_map({ 'x', 'y' }))[1] ~= nil)
class.Animal() function Animal:_init(name) self.name = name end function Animal:__tostring() return self.name end
class.Dog(Animal) function Dog:speak() return 'woof' end
print(tostring(Dog('rex')), Dog('rex'):speak(), Dog('rex'):is_a(Animal), seq.sum(seq.list { 1, 2, 3 }), List(seq.copy(seq.range(1, 4))))
