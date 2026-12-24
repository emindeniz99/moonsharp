local argparse = require 'argparse'
local parser = argparse('game', 'A game launcher.'):epilog('See the manual.')
parser:argument('level', 'Level file.')
parser:argument('mods', 'Mods.'):args('*')
parser:option('-d --difficulty', 'Difficulty.', 'normal'):choices { 'easy', 'normal', 'hard' }
parser:option('-s --seed', 'Seed.'):convert(tonumber)
parser:flag('-v --verbose', 'More output.'):count('0-2')
parser:flag('--fullscreen')
local function show(ok, r) if not ok then return 'error: ' .. tostring(r) end
  return ('level=%s mods=%s difficulty=%s seed=%s verbose=%s fullscreen=%s'):format(r.level, table.concat(r.mods, '+'), r.difficulty, tostring(r.seed), r.verbose, tostring(r.fullscreen)) end
print(show(parser:pparse({ 'a.lvl', 'm1', 'm2', '-vv', '--seed', '42', '-d', 'hard' })))
print(show(parser:pparse({ 'b.lvl', '--fullscreen' })))
print(show(parser:pparse({})), show(parser:pparse({ 'x', '-d', 'silly' })), show(parser:pparse({ 'x', '--sed', '1' })))
print(parser:get_usage())
print(parser:get_help())
