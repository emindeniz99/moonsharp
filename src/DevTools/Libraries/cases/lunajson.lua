local lunajson = require 'lunajson'
print(lunajson.encode({ 1, 2.5, 'three', true, { nested = { 1 } } }), lunajson.encode('a"b\n\0'), lunajson.encode(1e100), lunajson.encode(-0.5))
local t = lunajson.decode('{"a": [1, 2, {"b": null}], "s": "x\\u00e9\\ud83d\\ude00\\n", "n": -1.5e3, "big": 12345678901234, "z": 0.1}')
print(t.a[1], t.a[3].b, #t.s, t.n, t.big, t.z, #t.a)
print(pcall(lunajson.decode, '[1, 2'), pcall(lunajson.decode, '{"a": tru}'))
print(lunajson.decode('[null, 1]', 1, false)[1], lunajson.decode('  [1]  x', 1, nil, true))
