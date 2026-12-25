local types = require('tableshape').types
local player = types.shape { name = types.string, level = types.integer, tags = types.array_of(types.string):is_optional(),
  kind = types.one_of { 'warrior', 'mage' } }
print(player({ name = 'a', level = 3, kind = 'mage' }))
print(player({ name = 'a', level = 3.5, kind = 'mage' }))
print(player({ name = 'a', level = 3, kind = 'thief' }))
print(player({ name = 'a', level = 3, kind = 'mage', tags = { 'x', 5 } }))
print(player({ name = 'a', level = 3, kind = 'mage', extra = 1 }))
local trim = types.string / function(s) return (s:gsub('^%s+', ''):gsub('%s+$', '')) end
print(trim:transform('  hi  ') .. '|', (types.number + types.string / tonumber):transform('12'), types.literal(5)(6))
print(types.map_of(types.string, types.number)({ a = 1 }), types.array_of(types.number, { length = types.range(1, 2) })({ 1, 2, 3 }))
