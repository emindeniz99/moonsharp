# Little garbage in each frame

What a script allocates, the garbage collector has to find again, and while it does the game stands still. Calls between Lua
and C# with numbers, strings and tables allocate nothing when their [bindings are generated](source-generator.md). What is left
is in how the script is written.

The same small game, once as a tutorial writes it and once with the rules below: 60 objects that move, three events in a
frame, a score, ten coroutines, timers, 20 bullets a second. Over 10,000 frames, with 200 KB of other Lua code loaded:

| | As usual | With the rules |
|---|---:|---:|
| Garbage in a frame | 50 KB | 1.3 KB |
| Collections | 46 | 1 |
| A usual frame | 0.5 to 0.8 ms | 0.06 ms |
| Frames that took over 1 ms longer | 49 to 112 | 1 to 3 |

IL2CPP code from Unity 6000.0's own tools, on a Linux x64 desktop. **Not measured on a phone**, where a collection takes longer,
and without Unity's engine. How: [research/2026-12-24-frame-garbage.md](research/2026-12-24-frame-garbage.md).

## The rules, by what they save

### 1. Numbers instead of structs

A `Vector3` that comes from C# is two objects for Lua: 95 bytes each time, also for the result of `a - b`. This was two
thirds of all garbage. Let C# do the step and pass numbers.

```lua
-- 287 bytes: two positions and their difference
if (enemy.Position - player.Position).Length < 3 then near = near + 1 end

-- 0 bytes: a method of your C# class
if enemy:DistanceTo(player) < 3 then near = near + 1 end
```

| Instead of | Bytes | Write | Bytes |
|---|---:|---|---:|
| `t.Position = Vec3.__new(x, y, z)` | 95 | `t:SetPosition(x, y, z)` | 0 |
| `local x = t.Position.X` | 94 | a property `X` of your class | 0 |
| `local p = world.Player` in each frame | 63 | read it once and keep it in a local | 0 |

A C# object that Lua gets from C# costs 63 bytes each time, the same object too. So keep what you use often. Writing a
struct that you kept, `t.Position = home`, is free; changing a field of it, `home.X = 1`, costs 67 bytes for a struct like
Unity's `Vector3`.

### 2. One call from C# in a frame

`script.Call` with an object and `Time.deltaTime` costs 95 to 188 bytes each time. A delegate costs nothing. Get it once,
and let Lua go over the objects:

```csharp
[assembly: MoonSharpUserDataTypes(typeof(Action<float>))]

public class Game
{
	Action<float> update;

	public void Start(Script script)
	{
		update = script.Globals.Get("update").Function.ToDelegate<Action<float>>();
	}

	public void Update(float deltaTime)
	{
		update(deltaTime);
	}
}
```

### 3. Coroutines that sleep

`coroutine.resume(co, dt)` costs 419 bytes. Do not wake a coroutine in each frame to ask whether its time has come. Let it say
how long it waits:

```lua
local running, wake, time = {}, {}, 0

function wait(seconds) coroutine.yield(seconds) end

function start(f)
	running[#running + 1] = coroutine.create(f)
	wake[#running] = time
end

function update_coroutines(dt)
	time = time + dt
	for i = #running, 1, -1 do
		if wake[i] <= time then
			local ok, seconds = coroutine.resume(running[i])
			if ok and seconds then
				wake[i] = time + seconds
			else
				if not ok then print(seconds) end -- the error
				table.remove(running, i)
				table.remove(wake, i)
			end
		end
	end
end
```

`coroutine.create` takes 3.4 KB. For a delay, a list of times and functions is enough.

### 4. Values instead of tables

`{ x = 1, y = 2 }` takes 464 bytes, a table with four fields 719. An event that passes `who, amount` as arguments
passes them for nothing.
What comes and goes, like a bullet, can be used again:

```lua
local free, bullets = {}, {}

function shoot(x, y)
	local b = table.remove(free) or {}
	b.x, b.y, b.life = x, y, 1
	bullets[#bullets + 1] = b
end

function update_bullets(dt)
	for i = #bullets, 1, -1 do
		local b = bullets[i]
		b.life = b.life - dt
		if b.life <= 0 then
			free[#free + 1] = b
			bullets[i] = bullets[#bullets]
			bullets[#bullets] = nil
		end
	end
end
```

A table that is filled again costs nothing. Do this for what is made many times in a second, not for all tables.

### 5. Text when it changes

`"Score: " .. score` costs 111 bytes. Remember what the label shows, and write it when the score is another one.

### 6. Functions made once

`after(0.5, function() ... end)` makes a new function in each call, 207 bytes and more with what it captures. Write the
function outside and pass it a value.

## What is free

Arithmetic, reading and writing fields of tables, `for i = 1, #list`, calls between Lua functions, `local a, b = f()`,
`math.max`, `pcall` of a Lua function, and C# methods, properties and events with numbers, strings, booleans and tables. A
`for ... in pairs(t)` or `ipairs(t)` costs 304 to 352 bytes once, however long the table is.

## Find it in your game

In Unity's Profiler, look at the column "GC Alloc" of the call that runs your script, and turn parts of the script off. The first
seconds allocate more, while lists grow and code runs for the first time.
