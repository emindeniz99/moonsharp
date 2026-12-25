local lu = require 'luaunit'
TestMath = {}
function TestMath:testAdd() lu.assertEquals(1 + 1, 2) lu.assertAlmostEquals(0.1 + 0.2, 0.3, 1e-9) end
function TestMath:testTables() lu.assertEquals({ 1, { a = 2 } }, { 1, { a = 2 } }) lu.assertItemsEquals({ 1, 2, 3 }, { 3, 1, 2 }) end
function TestMath:testFails() lu.assertEquals({ 1, 2 }, { 1, 3 }) end
function TestMath:testError() lu.assertErrorMsgContains('boom', function() error('boom') end) lu.assertStrContains('hello', 'ell') end
local runner = lu.LuaUnit.new()
runner:setOutputType('nil')
print(runner:runSuite('--pattern', 'Test'), runner.result.passedCount, runner.result.failureCount, runner.result.failedTests[1].msg:match('[^:]*$'))
print(lu.prettystr({ 1, 'a', { x = true } }), select(2, pcall(lu.assertIsNumber, 'x')) ~= nil, lu.assertNotNil ~= nil)
