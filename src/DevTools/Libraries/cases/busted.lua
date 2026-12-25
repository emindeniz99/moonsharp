-- busted's core as its runner drives it, without the command line and the search for files. luasystem and
-- LuaFileSystem are C modules: a clock that stands still and what Penlight's path module asks at load stand in.
package.loaded.system = { gettime = function() return 0 end, monotime = function() return 0 end, sleep = function() end }
package.loaded.lfs = { attributes = function() end, currentdir = function() return '.' end, symlinkattributes = function() end,
  dir = function() return function() end end, mkdir = function() end, rmdir = function() end, chdir = function() end }

local busted = require 'busted.core'()
require 'busted'(busted)

local function name(element)
  local names = {}
  while element and element.descriptor ~= 'file' do
    table.insert(names, 1, element.name)
    element = busted.context.parent(element)
  end
  return table.concat(names, ' / ')
end
local function message(m) return (tostring(m):gsub('%s*\n%s*', ' / '):gsub('table: 0x%x+', 'table')) end

busted.subscribe({ 'test', 'end' }, function(element, parent, status) print(status, name(element)) return nil, true end)
-- The trace: busted asks debug.getinfo for the line of the test that failed.
local function failed(kind) return function(element, parent, m, trace) print('  ' .. kind, element.descriptor, message(m), 'line ' .. tostring(trace and trace.currentline)) return nil, true end end
busted.subscribe({ 'failure' }, failed('failure'))
busted.subscribe({ 'error' }, failed('error'))

-- Three of its output handlers at once; the others need C modules (term) or its command line.
for _, output in ipairs { 'TAP', 'plainTerminal', 'json' } do
  local options = { language = 'en', verbose = false, arguments = {} }  -- verbose adds debug.traceback, whose words are each version's own
  require('busted.outputHandlers.' .. output)(options):subscribe(options)
end

local spec = function()
  describe('a stack', function()
    local stack, log = nil, {}
    setup(function() log[#log + 1] = 'setup' end)
    teardown(function() log[#log + 1] = 'teardown' print('  log', table.concat(log, ' ')) end)
    before_each(function() stack = { 1, 2 } log[#log + 1] = 'before' end)
    after_each(function() log[#log + 1] = 'after' end)

    it('pushes', function()
      stack[#stack + 1] = 3
      assert.are.same({ 1, 2, 3 }, stack)
      assert.is_true(#stack == 3)
      assert.is_not.equal(stack, { 1, 2, 3 })
    end)

    it('starts anew each time', function() assert.equals(2, #stack) end)

    it('fails with a message', function() assert.are.same({ 1, { a = 2 } }, { 1, { a = 3 } }) end)
    it('ends with an error', function() local t = nil return t.x end)
    it('ends with a table as error', function() error({ code = 7 }) end)
    pending('is not written yet')
    it('is pending by a call', function() pending('later') end)

    describe('with spies and stubs', function()
      it('counts calls', function()
        local t = { greet = function(name) return 'hello ' .. name end }
        local s = spy.on(t, 'greet')
        t.greet('ann') t.greet('bob')
        assert.spy(s).was.called(2)
        assert.spy(s).was.called_with('bob')
        assert.spy(s).was_not.called_with('eve')
        stub(t, 'greet').returns('stubbed')
        assert.equals('stubbed', t.greet('x'))
        t.greet:revert()
        assert.equals('hello x', t.greet('x'))
        local m = mock({ a = function() return 1 end }, true)
        assert.is_nil(m.a())
        assert.stub(m.a).was.called(1)
      end)

      it('checks errors and matchers', function()
        assert.has_error(function() error('boom') end, 'boom')
        assert.error_matches(function() error('code 42 here') end, 'code %d+')
        assert.has_no.errors(function() end)
        assert.is.truthy(1) assert.is.falsy(nil) assert.is_string('s') assert.is.near(0.3, 0.1 + 0.2, 1e-9)
        local s = spy.new(function() end)
        s(1, 'x', { k = 1 })
        assert.spy(s).was.called_with(match.is_number(), match.is_string(), match.is_table())
      end)

      it('runs finally also after a failure', function()
        finally(function() print('  finally ran') end)
        assert.is_true(false)
      end)
    end)

    insulate('insulated from globals', function()
      it('sets a global', function() _G.leak = 1 assert.equals(1, leak) end)
    end)
    it('does not see it', function() assert.is_nil(rawget(_G, 'leak')) end)

    it('#tagged runs in a coroutine', function()
      local co = coroutine.wrap(function() coroutine.yield(1) coroutine.yield(2) end)
      assert.same({ 1, 2 }, { co(), co() })
    end)
  end)

  describe('a describe that fails', function() error('in describe') end)
end

busted.executors.file('spec', setmetatable({ getTrace = function(_, info) return info end }, { __call = spec }))
busted.subscribe({ 'suite', 'end' }, function() print('suite end') return nil, true end)
require 'busted.execute'(busted)(1, {})
