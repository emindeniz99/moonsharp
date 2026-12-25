local json = require 'dkjson'
local value = { name = 'thing', list = { 1, 2.5, 'three', true, json.null }, nested = { a = { b = {} } }, count = 3 }
print(json.encode(value, { keyorder = { 'name', 'count', 'list', 'nested' } }))
print(json.encode(value, { indent = true, keyorder = { 'name', 'count', 'list', 'nested' } }))
local t, pos, err = json.decode('{"a": [1, 2, {"b": null}], "s": "x\\u00e9\\n", "n": -1.5e3, "big": 12345678901234}')
print(t.a[1], t.a[3].b, #t.s, t.n, t.big, pos, err)
print(json.decode('[1, 2', 1, nil))
print(json.encode({ 1, 2, 3 }), json.encode({}), json.encode('a"b'), json.encode(1e100), json.encode(setmetatable({}, { __jsontype = 'object' })))
