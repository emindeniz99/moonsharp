-- Functions of a script that run over many frames. The game calls routines.update(dt) once in each frame; a
-- function that routines.start runs may wait, and the others go on meanwhile:
--
--     routines.start(function(door)
--         wait(2)                                         -- two seconds
--         wait_until(function() return door.Open end)     -- asked once in each frame
--         wait()                                          -- the next frame
--     end, door)
--
-- wait_for(function(done) loader:Load("level2", done) end) waits for work that C# reports with a callback.
--
-- Nothing here makes garbage in a frame: a routine that waits costs one comparison of two numbers, a condition
-- one call, and a function that has ended leaves its coroutine to the next start.

routines = {}

-- One routine is one index in these lists. No owner and no condition are false, not nil: a nil in the middle of a
-- list that is filled again later costs memory each time.
local threads, owners, wakes, conditions = {}, {}, {}, {}
local count, now = 0, 0

local idle, idle_count = {}, 0     -- coroutines whose function has ended
local next_function, next_owner    -- for the coroutine that a start resumes
local finished = idle              -- what a coroutine yields when its function has ended
local close = rawget(coroutine, "close") -- Lua 5.5; nil in Lua 5.2
local stepping = false             -- true while a routine runs: only there a wait has a meaning

--- Called with the message when a routine or a condition fails. The routine has ended then; the others go on.
routines.on_error = print

local function worker()
	while true do
		local f, owner = next_function, next_owner
		next_function, next_owner = nil, nil
		f(owner or nil)
		coroutine.yield(finished)
	end
end

local function remove(i)
	threads[i], owners[i], wakes[i], conditions[i] = threads[count], owners[count], wakes[count], conditions[count]
	threads[count], owners[count], wakes[count], conditions[count] = nil, nil, nil, nil
	count = count - 1
end

-- Runs routine i to its next wait.
local function step(i)
	local thread = threads[i]
	local before = stepping -- a routine may start another one
	stepping = true
	local ok, wait = coroutine.resume(thread)
	stepping = before

	if threads[i] ~= thread then
		-- stopped by itself or by a routine that it started: see routines.stop
		if close then close(thread) end
		remove(i)
	elseif not ok then
		remove(i)
		routines.on_error(wait)
	elseif wait == finished then
		idle_count = idle_count + 1
		idle[idle_count] = thread
		remove(i)
	elseif type(wait) == "function" then
		conditions[i] = wait
	else
		conditions[i] = false
		wakes[i] = now + (wait or 0)
	end
end

--- Starts f(owner) and runs it to its first wait. The owner is what routines.stop takes; it may be nil.
function routines.start(f, owner)
	if type(f) ~= "function" then error("routines.start needs a function and got a " .. type(f), 2) end
	local thread

	if idle_count > 0 then
		thread = idle[idle_count]
		idle[idle_count] = nil
		idle_count = idle_count - 1
	else
		thread = coroutine.create(worker)
	end

	next_function, next_owner = f, owner or false
	count = count + 1
	threads[count], owners[count], wakes[count], conditions[count] = thread, owner or false, now, false
	step(count)
end

--- Ends the routines of an owner where they wait. In Lua 5.5 their variables to be closed are closed.
function routines.stop(owner)
	if owner == nil then return end -- routines without an owner end with routines.stop_all
	for i = 1, count do
		if owners[i] == owner and threads[i] then
			local thread = threads[i]
			threads[i] = false -- update takes it out; the lists must not move while it goes through them
			if close and coroutine.status(thread) == "suspended" then close(thread) end
		end
	end
end

--- Ends all routines.
function routines.stop_all()
	for i = 1, count do
		local thread = threads[i]
		threads[i] = false
		if thread and close and coroutine.status(thread) == "suspended" then close(thread) end
	end
end

--- How many routines there are.
function routines.count()
	return count
end

--- Once in each frame, with the seconds since the last one.
function routines.update(dt)
	now = now + dt

	-- Downwards: a routine that ends gives its place to the last one, which has had its turn.
	for i = count, 1, -1 do
		if not threads[i] then
			remove(i)
		else
			local condition = conditions[i]

			if not condition then
				if wakes[i] <= now then step(i) end
			else
				local ok, met = pcall(condition, owners[i] or nil)

				if not ok then
					local thread = threads[i]
					remove(i)
					if close then close(thread) end
					routines.on_error(met)
				elseif met then
					step(i)
				end
			end
		end
	end
end

--- Waits for a number of seconds, or without one for the next frame.
function wait(seconds)
	if not stepping then error("wait outside of a function that routines.start runs", 2) end
	coroutine.yield(seconds)
end

--- Waits until condition(owner) returns true. It is asked once in each frame, in routines.update.
function wait_until(condition)
	if not stepping then error("wait_until outside of a function that routines.start runs", 2) end
	if type(condition) ~= "function" then
		error("wait_until needs a function, as in wait_until(function() return door.Open end), and got a " .. type(condition), 2)
	end
	coroutine.yield(condition)
end

--- Waits for work of C#, or of anything else that says when it is done: begin(done) starts the work, and the work
--- calls done(result) once, in any frame. Returns the result.
function wait_for(begin)
	if not stepping then error("wait_for outside of a function that routines.start runs", 2) end
	local finished, result = false, nil
	begin(function(value) finished, result = true, value end)
	if not finished then wait_until(function() return finished end) end
	return result
end

