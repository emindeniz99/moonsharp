-- What a game of middle size keeps. Each part is a function that adds it to `held`; the program calls them in order.
held = {}

local kinds = { 'sword', 'axe', 'bow', 'potion', 'ring', 'boots' }

return {
	-- 5,000 items of 8 fields with a list of 3 effects each
	{ "items", function()
		local items = {}
		for i = 1, 5000 do
			items[i] = { id = i, name = 'item ' .. i, kind = kinds[i % 6 + 1], level = i % 50, price = i * 10, weight = i % 7 + 0.5,
				stackable = i % 3 == 0, effects = { { kind = 'damage', value = i }, { kind = 'speed', value = 1 }, { kind = 'luck', value = 2 } } }
		end
		held.items = items
	end },
	-- 500 lists of 100 numbers: waves, curves, a map
	{ "numbers", function()
		local lists = {}
		for i = 1, 500 do local t = {} for k = 1, 100 do t[k] = i * k end lists[i] = t end
		held.lists = lists
	end },
	-- 1,000 objects of a class with position, state and three closures
	{ "objects", function()
		local class = {} class.__index = class
		local objects = {}
		for i = 1, 1000 do
			local o = setmetatable({ x = i, y = 0, hp = 100, state = 'idle' }, class)
			o.on_hit = function(n) o.hp = o.hp - n end
			o.on_click = function() return i end
			o.on_end = function() o.state = 'gone' end
			objects[i] = o
		end
		held.objects = objects
	end },
	-- 10,000 texts, as a language file
	{ "texts", function()
		local texts = {}
		for i = 1, 10000 do texts['text_' .. i] = 'The words of text number ' .. i end
		held.texts = texts
	end },
	-- 100 coroutines that wait
	{ "coroutines", function()
		local list = {}
		for i = 1, 100 do
			local co = coroutine.create(function(a) local b = coroutine.yield(a) return b end)
			coroutine.resume(co, i)
			list[i] = co
		end
		held.coroutines = list
	end },
	-- 1,000 objects of C#
	{ "userdata", function()
		local list = {}
		for i = 1, 1000 do list[i] = new_thing() end
		held.userdata = list
	end },
}
