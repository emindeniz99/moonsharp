local vstruct = require 'vstruct'
local function hex(s) return (s:gsub('.', function(c) return ('%02x'):format(c:byte()) end)) end
print(hex(vstruct.write('< u4 i2 s3 b1', { 1000000, -2, 'abc', true })), hex(vstruct.write('> u2 f8 z', { 258, 1.5, 'hi' })))
local t = vstruct.read('< u4 i2 s3 b1', vstruct.write('< u4 i2 s3 b1', { 1000000, -2, 'abc', true }))
print(t[1], t[2], t[3], t[4], #t)
local record = vstruct.compile('< id:u2 name:s4 pos:{ x:i1 y:i1 } 3*u1')
local r = record:read('\1\2Rex \255\5\7\8\9')
print(r.id, r.name, r.pos.x, r.pos.y, r[1], r[2], r[3], hex(record:write({ id = 513, name = 'Rex ', pos = { x = -1, y = 5 }, 7, 8, 9 })))
print(vstruct.read('> m2', '\129\1')[1][1], vstruct.read('< u3 x2 u1', '\1\0\0\9\9\7')[2], pcall(vstruct.read, '< u4', '\1'))
