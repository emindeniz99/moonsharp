-- One line of a script each, in a loop. Program.cs prints the bytes of one round.
local thing, player, label = world:Spawn(1), world.Player, world.Label
local pos, list, map, numbers = thing.Position, {}, {}, {}
for i = 1, 10 do list[i] = {} map["k" .. i] = i numbers[i] = i end
local field = {}
local function two() return 1.5, 2.5 end
local function nothing() end
local function add(x) return x + 1 end
local co = coroutine.create(function() while true do coroutine.yield(1.5) end end)
local next_value = coroutine.wrap(function() while true do coroutine.yield(1.5) end end)

idioms = {
	{ "local p = thing.Position", function(n) for i = 1, n do local p = thing.Position end end },
	{ "local x = thing.Position.X", function(n) for i = 1, n do local x = thing.Position.X end end },
	{ "local x = thing.X", function(n) for i = 1, n do local x = thing.X end end },
	{ "local _, x, y, z = thing:GetPosition()", function(n) for i = 1, n do local _, x, y, z = thing:GetPosition() end end },
	{ "thing.Position = Vec3.__new(i, 2, 3)", function(n) for i = 1, n do thing.Position = Vec3.__new(i, 2, 3) end end },
	{ "pos.X = i", function(n) for i = 1, n do pos.X = i end end },
	{ "thing.Position = pos", function(n) for i = 1, n do thing.Position = pos end end },
	{ "thing:SetPosition(i, 2, 3)", function(n) for i = 1, n do thing:SetPosition(i, 2, 3) end end },
	{ "local d = (thing.Position - player.Position).Length", function(n) for i = 1, n do local d = (thing.Position - player.Position).Length end end },
	{ "local d = thing:DistanceTo(player)", function(n) for i = 1, n do local d = thing:DistanceTo(player) end end },
	{ "local p = world.Player", function(n) for i = 1, n do local p = world.Player end end },
	{ "for i, v in ipairs(list) do end", function(n) for i = 1, n do for k, v in ipairs(list) do end end end },
	{ "for k, v in pairs(map) do end", function(n) for i = 1, n do for k, v in pairs(map) do end end end },
	{ "for i = 1, #list do end", function(n) for i = 1, n do for k = 1, #list do local v = list[k] end end end },
	{ "local t = {}", function(n) for i = 1, n do local t = {} end end },
	{ "local t = { x = i, y = 2 }", function(n) for i = 1, n do local t = { x = i, y = 2 } end end },
	{ "local t = { x = i, y = 2 } t.z = 3", function(n) for i = 1, n do local t = { x = i, y = 2 } t.z = 3 end end },
	{ "local t = { a = i, b = 2, c = 3, d = 4 }", function(n) for i = 1, n do local t = { a = i, b = 2, c = 3, d = 4 } end end },
	{ "local t = { i, 2, 3 }", function(n) for i = 1, n do local t = { i, 2, 3 } end end },
	{ "field.x = i", function(n) for i = 1, n do field.x = i end end },
	{ "table.insert(list, i) table.remove(list)", function(n) for i = 1, n do table.insert(list, i) table.remove(list) end end },
	{ "local f = function() return i end", function(n) for i = 1, n do local f = function() return i end end end },
	{ "local x, y = two()", function(n) for i = 1, n do local x, y = two() end end },
	{ "field.x, field.y = two()", function(n) for i = 1, n do field.x, field.y = two() end end },
	{ "local s = 'Score: ' .. i", function(n) for i = 1, n do local s = "Score: " .. i end end },
	{ "local s = string.format('%d gold', i)", function(n) for i = 1, n do local s = string.format("%d gold", i) end end },
	{ "label.Text = 'ready'", function(n) for i = 1, n do label.Text = "ready" end end },
	{ "local v = math.max(i, 5)", function(n) for i = 1, n do local v = math.max(i, 5) end end },
	{ "local ok, v = pcall(add, i)", function(n) for i = 1, n do local ok, v = pcall(add, i) end end },
	{ "local ok, v = coroutine.resume(co, i)", function(n) for i = 1, n do local ok, v = coroutine.resume(co, i) end end },
	{ "local s = coroutine.status(co)", function(n) for i = 1, n do local s = coroutine.status(co) end end },
	{ "local v = next_value(i)", function(n) for i = 1, n do local v = next_value(i) end end },
	{ "local c = coroutine.create(nothing)", function(n) for i = 1, n do local c = coroutine.create(nothing) end end },
}
