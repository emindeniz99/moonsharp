-- A small game as a tutorial writes it. Each part can run alone: frame(dt) calls the ones that are on.
parts = {}
local enemies, bullets, timers, running, handlers = {}, {}, {}, {}, {}
local score, time, frames = 0, 0, 0

local Enemy = {}
Enemy.__index = Enemy

for i = 1, 60 do
	enemies[i] = setmetatable({ thing = world:Spawn(i), speed = 1 + i / 100, hp = 100 }, Enemy)
end

-- 60 calls from C#, one for the Update of each object.
objects = enemies
function Enemy:empty(dt) end
empty = Enemy.empty

-- Position = Position + velocity * dt
function parts.move(dt)
	for i, e in ipairs(enemies) do
		local p = e.thing.Position
		e.thing.Position = Vec3.__new(p.X + e.speed * dt, p.Y, p.Z)
	end
end

-- Who is near the player?
function parts.near(dt)
	local near = 0
	for i, e in ipairs(enemies) do
		local d = e.thing.Position - world.Player.Position
		if d.Length < 3 then near = near + 1 end
	end
end

-- Three events of C# in a frame, and each goes on through an event bus of Lua, with its data in a table.
function on(name, f)
	handlers[name] = handlers[name] or {}
	table.insert(handlers[name], f)
end
function fire(name, data)
	for _, f in ipairs(handlers[name] or {}) do f(data) end
end
on("hit", function(data) score = score + data.amount end)
function parts.events(dt) world:HitSome(3) end
function start_events()
	world.Hit.add(function(sender, args) fire("hit", { who = sender, amount = args.Amount }) end)
end

-- The score and the clock, written in every frame.
function parts.text(dt)
	world.Label.Text = "Score: " .. score .. "  " .. string.format("%.1f", time)
end

-- Ten coroutines that wait half a second again and again, and one more started each second.
function wait(seconds)
	local t = 0
	while t < seconds do t = t + coroutine.yield() end
end
function start(f)
	table.insert(running, coroutine.create(f))
end
for i = 1, 10 do
	start(function() while true do wait(0.5) score = score + 1 end end)
end
function parts.coroutines(dt)
	if frames % 60 == 0 then start(function() wait(1) score = score + 1 end) end
	for i = #running, 1, -1 do
		coroutine.resume(running[i], dt)
		if coroutine.status(running[i]) == "dead" then table.remove(running, i) end
	end
end

-- "Do this in half a second", ten times a second.
function after(seconds, f)
	table.insert(timers, { at = time + seconds, f = f })
end
function parts.timers(dt)
	if frames % 6 == 0 then
		local n = frames
		after(0.5, function() score = score + n % 2 end)
	end
	for i = #timers, 1, -1 do
		if timers[i].at <= time then
			timers[i].f()
			table.remove(timers, i)
		end
	end
end

-- Twenty bullets a second, each a table that lives one second.
function parts.bullets(dt)
	if frames % 3 == 0 then
		table.insert(bullets, { x = 0, y = 0, vx = 5.5, vy = 1.25, life = 1 })
	end
	for i = #bullets, 1, -1 do
		local b = bullets[i]
		b.x = b.x + b.vx * dt
		b.y = b.y + b.vy * dt
		b.life = b.life - dt
		if b.life <= 0 then table.remove(bullets, i) end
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
