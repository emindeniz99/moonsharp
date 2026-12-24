local basexx = require 'basexx'
local text = 'Hello, world! \0\1\255'
print(basexx.to_base64(text), basexx.from_base64(basexx.to_base64(text)) == text, basexx.to_url64(text))
print(basexx.to_hex(text), basexx.from_hex('48656C6C6F'), basexx.to_base32(text), basexx.from_base32('JBSWY3DP'))
print(basexx.to_bit('Az'), basexx.from_bit('0100000101111010'), basexx.to_crockford('Hello'), basexx.from_crockford('91JPRV3F'))
print(basexx.to_z85('HelloWorld!!'), basexx.from_z85('nm=QNz.92jz/PV8'), basexx.from_base64('!!'), basexx.from_hex('zz'))
