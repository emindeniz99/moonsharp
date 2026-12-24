local base64 = require 'base64'
local text = 'Hello, world! \0\1\255'
print(base64.encode(text), base64.decode(base64.encode(text)) == text, base64.encode(''), base64.encode('a'), base64.encode('ab'))
local url = base64.makeencoder('-', '_', '')
print(base64.encode('\251\255\254', url), base64.decode('-__-', base64.makedecoder('-', '_', '')) == '\251\255\254', base64.decode('aGVsbG8='))
print(base64.encode(('xyz'):rep(20), nil, true) == base64.encode(('xyz'):rep(20)), #base64.decode(base64.encode(('q'):rep(1001))))
