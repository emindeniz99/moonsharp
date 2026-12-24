-- The same game as normal.lua, written so that it makes little garbage. Each part can run alone: frame(dt) calls the ones that are on.
parts = {}
local enemies, bullets, timers, running, handlers = {}, {}, {}, {}, {}
local score, time, frames = 0, 0, 0
local player = world.Player

local Enemy = {}
Enemy.__index = Enemy

for i = 1, 60 do
	enemies[i] = setmetatable({ thing = world:Spawn(i), speed = 1 + i / 100, hp = 100 }, Enemy)
end

-- 60 calls from C#, one for the Update of each object.
objects = enemies
function Enemy:empty(dt) end
empty = Enemy.empty

-- C# adds: numbers go in, no struct comes out.
function parts.move(dt)
	for i, e in ipairs(enemies) do
		e.thing:Translate(e.speed * dt, 0, 0)
	end
end

-- Who is near the player?
function parts.near(dt)
	local near = 0
	for i, e in ipairs(enemies) do
		if e.thing:DistanceTo(player) < 3 then near = near + 1 end
	end
end

-- The event bus passes values, not a table.
function on(name, f)
	handlers[name] = handlers[name] or {}
	table.insert(handlers[name], f)
end
function fire(name, who, amount)
	local list = handlers[name]
	if list then for i = 1, #list do list[i](who, amount) end end
end
on("hit", function(who, amount) score = score + amount end)
function parts.events(dt) world:HitSome(3) end
function start_events()
	world.OnHit = function(who, amount) fire("hit", who, amount) end
end

-- The text is made when what it shows has changed: the clock shows tenths.
local shown_score, shown_time = -1, -1
function parts.text(dt)
	local tenths = math.floor(time * 10)
	if score ~= shown_score or tenths ~= shown_time then
		shown_score, shown_time = score, tenths
		world.Label.Text = "Score: " .. score .. "  " .. string.format("%.1f", time)
	end
end

-- A coroutine says when it wants to go on, and nobody wakes it before.
local wake = {}
function wait(seconds)
	coroutine.yield(seconds)
end
function start(f)
	running[#running + 1] = coroutine.create(f)
	wake[#running] = 0
end
for i = 1, 10 do
	start(function() while true do wait(0.5) score = score + 1 end end)
end
function parts.coroutines(dt)
	if frames % 60 == 0 then start(function() wait(1) score = score + 1 end) end
	for i = #running, 1, -1 do
		if wake[i] <= time then
			local ok, seconds = coroutine.resume(running[i])
			if seconds then
				wake[i] = time + seconds
			else
				local last = #running
				running[i], wake[i] = running[last], wake[last]
				running[last], wake[last] = nil, nil
			end
		end
	end
end

-- "Do this in half a second", ten times a second.
-- The function exists once and gets its number. The times stand beside, in a list of their own.
local timer_at, timer_arg = {}, {}
function after(seconds, f, arg)
	local n = #timers + 1
	timers[n], timer_at[n], timer_arg[n] = f, time + seconds, arg
end
local function add_score(n) score = score + n % 2 end
function parts.timers(dt)
	if frames % 6 == 0 then
		after(0.5, add_score, frames)
	end
	for i = #timers, 1, -1 do
		if timer_at[i] <= time then
			timers[i](timer_arg[i])
			local last = #timers
			timers[i], timer_at[i], timer_arg[i] = timers[last], timer_at[last], timer_arg[last]
			timers[last], timer_at[last], timer_arg[last] = nil, nil, nil
		end
	end
end

-- A bullet that is gone is used again for the next one.
local free = {}
function parts.bullets(dt)
	if frames % 3 == 0 then
		local b = table.remove(free) or {}
		b.x, b.y, b.vx, b.vy, b.life = 0, 0, 5.5, 1.25, 1
		bullets[#bullets + 1] = b
	end
	for i = #bullets, 1, -1 do
		local b = bullets[i]
		b.x = b.x + b.vx * dt
		b.y = b.y + b.vy * dt
		b.life = b.life - dt
		if b.life <= 0 then
			free[#free + 1] = b
			bullets[i] = bullets[#bullets]
			bullets[#bullets] = nil
		end
	end
end

local on_parts = {}
function use(names)
	for name in names:gmatch("%a+") do
		if name == "events" then start_events() end
		if parts[name] then table.insert(on_parts, parts[name]) end
	end
end
function frame(dt)
	frames = frames + 1
	time = time + dt
	for i = 1, #on_parts do on_parts[i](dt) end
end
function result() return score end
