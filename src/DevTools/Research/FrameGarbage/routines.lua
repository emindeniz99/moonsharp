-- The coroutines of careful.lua with the scheduler of the Unity sample (src/Unity/Samples/Routines/routines.lua),
-- which the program loads into 'routines' before this file. Parts: 'coroutines' is the same work as in the other
-- two scripts; 'conditions' is ten routines that wait for a condition, asked in each frame and met twice a second, and then for the next frame.
parts = {}
objects = {}
function empty() end

local score, frames = 0, 0
local started

local function forever() while true do wait(0.5) score = score + 1 end end
local function once() wait(1) score = score + 1 end

function parts.coroutines(dt)
	if not started then
		started = true
		for i = 1, 10 do routines.start(forever) end
	end
	if frames % 60 == 0 then routines.start(once) end
end

local function met() return frames % 30 == 0 end
-- and then the next frame: a function that changes between the two kinds of wait
local function watcher() while true do wait_until(met) score = score + 1 wait() end end
local watching

function parts.conditions(dt)
	if not watching then
		watching = true
		for i = 1, 10 do routines.start(watcher) end
	end
end

local on_parts = {}
function use(names)
	for name in names:gmatch("%a+") do
		if parts[name] then table.insert(on_parts, parts[name]) end
	end
end
function frame(dt)
	frames = frames + 1
	for i = 1, #on_parts do on_parts[i](dt) end
	routines.update(dt)
end
function result() return score end
