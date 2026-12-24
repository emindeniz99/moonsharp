local assert = require 'luassert'
local spy = require 'luassert.spy'
assert.is_true(true) assert.are.same({ 1, { a = 2 } }, { 1, { a = 2 } }) assert.are_not.equal(1, 2)
assert.has_error(function() error('boom') end, 'boom') assert.is.truthy('x') assert.is_nil(nil) assert.near(0.3, 0.1 + 0.2, 1e-9)
local function message(...) local ok, e = pcall(...) return ok, (type(e) == 'table' and e.message or tostring(e)):gsub('\n', ' / ') end
print(message(assert.are.equal, 1, 2))
print(message(assert.are.same, { 1, 2, x = 'a' }, { 1, 3, x = 'a' }))
print(message(assert.is_true, 'yes', 'with my message'))
local s = spy.new(function(a, b) return a + b end)
print(s(1, 2), s(3, 4), #s.calls)
assert.spy(s).was.called(2) assert.spy(s).was.called_with(3, 4)
print(message(function() assert.spy(s).was.called(3) end))
