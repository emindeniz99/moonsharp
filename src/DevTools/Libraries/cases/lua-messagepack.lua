local mp = require 'MessagePack'
local function hex(s) return (s:gsub('.', function(c) return ('%02x'):format(c:byte()) end)) end
print(hex(mp.pack(1)), hex(mp.pack(-33)), hex(mp.pack(70000)), hex(mp.pack(1.5)), hex(mp.pack('hello')), hex(mp.pack(true)), hex(mp.pack(nil)))
print(hex(mp.pack({ 1, 2, 3 })), hex(mp.pack({ a = 1 })), hex(mp.pack(('x'):rep(40))))
local t = mp.unpack(mp.pack({ 1, 'two', { three = 3 }, false, 2^40, -1.25 }))
print(t[1], t[2], t[3].three, t[4], t[5] == 2^40, t[6], #t)
mp.set_number('float') mp.set_array('with_hole') mp.set_string('string')
print(hex(mp.pack(1.5)), hex(mp.pack({ 1, nil, 3 })), pcall(mp.unpack, '\xc1'))
