local sha1 = require 'sha1'
print(sha1.sha1(''), sha1.sha1('hello'), sha1.sha1(('x'):rep(1000)))
print(sha1.hmac('key', 'The quick brown fox jumps over the lazy dog'), #sha1.binary('abc'), sha1.sha1('\0\255\128'))
print(sha1.hmac(('k'):rep(100), 'message'), sha1.version)
