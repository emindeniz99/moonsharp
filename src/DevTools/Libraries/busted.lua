-- A small stand-in for busted, which needs C modules: describe, it and the hooks, with luassert as assert.
-- busted.lua SPEC.lua ... prints one line per test, so that two interpreters can be compared line by line.
local luassert = require 'luassert'
local unpack = table.unpack or unpack
local levels, passed, failed = {}, 0, 0

local function hook(kind)
  return function(f) local level = levels[#levels] level[kind][#level[kind] + 1] = f end
end

local function describe_(name, body)
  levels[#levels + 1] = { name = name, before = {}, after = {}, teardown = {} }
  local ok, err = pcall(body)
  for _, f in ipairs(levels[#levels].teardown) do pcall(f) end
  levels[#levels] = nil
  if not ok then failed = failed + 1 print('FAIL ' .. name .. ' (in describe): ' .. tostring(err):gsub('%s*\n%s*', ' / ')) end
end

local function it_(name, body)
  -- busted's tags: "#slow" in a name. lua-lru copies 100 GB of strings in two such tests.
  if name:find('#slow', 1, true) then print('skip ' .. name) return end
  local path, finals = {}, {}
  for _, level in ipairs(levels) do path[#path + 1] = level.name end
  path[#path + 1] = name
  _G.finally = function(f) finals[#finals + 1] = f end
  local ok, err = pcall(function()
    for _, level in ipairs(levels) do for _, f in ipairs(level.before) do f() end end
    body()
  end)
  for _, f in ipairs(finals) do pcall(f) end
  for i = #levels, 1, -1 do for _, f in ipairs(levels[i].after) do pcall(f) end end
  if ok then passed = passed + 1 else failed = failed + 1 end
  if type(err) == 'table' then err = err.message or tostring(err) end
  print((ok and 'ok   ' or 'FAIL ') .. table.concat(path, ' / ') .. (ok and '' or ': ' .. tostring(err):gsub('%s*\n%s*', ' / ')))
end

local env = {
  describe = describe_, context = describe_, insulate = describe_, expose = describe_, it = it_, test = it_, spec = it_,
  before_each = hook('before'), after_each = hook('after'), teardown = hook('teardown'), lazy_teardown = hook('teardown'),
  setup = function(f) f() end, lazy_setup = function(f) f() end, randomize = function() end,
  pending = function(name) print('skip ' .. tostring(name)) end,
  assert = luassert, spy = require 'luassert.spy', stub = require 'luassert.stub', mock = require 'luassert.mock',
  match = require 'luassert.match',
}
-- The names that older specs use (i18n, ansicolors).
for old, new in pairs({ equal = 'equal', not_equal = 'not_equal', same = 'same', ['true'] = 'is_true', ['false'] = 'is_false',
    ['nil'] = 'is_nil', not_nil = 'is_not_nil', error = 'has_error', not_error = 'has_no_error' }) do
  env['assert_' .. old] = function(...) return luassert[new](...) end
end
for k, v in pairs(env) do _G[k] = v end
package.preload['busted'] = function() return env end
package.preload['busted.runner'] = function() return function() end end

levels[1] = { name = '', before = {}, after = {}, teardown = {} }
for _, file in ipairs(arg) do
  levels[1].name = file:match('[^/]*$')
  local chunk, err = loadfile(file)
  local ok, why = pcall(chunk or error, chunk and nil or err)
  if not ok then failed = failed + 1 print('FAIL ' .. file .. ' (while loading): ' .. tostring(why):gsub('%s*\n%s*', ' / ')) end
end
print(passed .. ' passed, ' .. failed .. ' failed')
