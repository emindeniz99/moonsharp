# Little garbage in each frame

What a script allocates, the garbage collector has to find again, and while it does the game stands still. Calls between Lua
and C# with numbers, strings and tables allocate nothing when their [bindings are generated](source-generator.md). What is left
is in how the script is written.

The same small game, once as a tutorial writes it and once with the rules below: 60 objects that move, three events in a
frame, a score, ten coroutines, timers, 20 bullets a second. Over 10,000 frames, with 240 KB of other Lua code loaded.
"Before" is MoonSharp without the free calls of rules 1, 2 and 3. Both are from before the [register engine](register-code.md), which makes the
same garbage and needs less time for a frame:

<!-- LEAD: new numbers of the final engine for the rows about frames (src/DevTools/Research/FrameGarbage). -->

| | As usual, before | As usual, now | With the rules, now |
|---|---:|---:|---:|
| Garbage in a frame | 50 KB | 37 KB | 1.2 KB |
| Collections | 17 | 13 to 14 | 0 |
| A usual frame | 0.5 ms | 0.4 to 0.8 ms | 0.05 to 0.09 ms |
| Longest frame | 10 to 13 ms | 12 to 20 ms | 0.3 to 1.6 ms |
| Frames that took over 1 ms longer | 21 to 28 | 15 to 22 | 0 to 1 |

A library can make fewer collections, not shorter ones: how long one takes depends on what the game keeps. Unity's incremental
collector splits them, and Lua takes about 1.2 times as long with it: [which setting to take](unity-setup.md#the-incremental-garbage-collector).

IL2CPP code from Unity 6000.0's own tools, on a Linux x64 desktop. **Not measured on a phone**, where a collection takes longer,
and without Unity's engine. How: [research/2026-12-24-frame-garbage.md](research/2026-12-24-frame-garbage.md).

## The rules, by what they save

### 1. Numbers instead of structs

A `Vector3` that comes from C# is two objects for Lua: 95 bytes each time, also for the result of `a - b`. This is nearly nine
tenths of what is left. Let C# do the step and pass numbers.

```lua
-- 287 bytes: two positions and their difference
if (enemy.Position - player.Position).Length < 3 then near = near + 1 end

-- 0 bytes: a method of your C# class
if enemy:DistanceTo(player) < 3 then near = near + 1 end
```

When Lua needs the position itself, let a method give its three numbers. With a
[generated binding](source-generator.md), up to five results of a method cost nothing:

```csharp
[MoonSharpUserData]
public class Enemy
{
	public float X, Y, Z;

	public float GetPosition(out float y, out float z)
	{
		y = Y;
		z = Z;
		return X;
	}
}
```

```lua
local x, y, z = enemy:GetPosition()
```

A method that returns `void` gives nil first: `local _, x, y, z = enemy:GetPosition()`. A callback writes
`return context.Return(x, y, z);`. A method that is bound by reflection still makes garbage here.

| Instead of | Bytes | Write | Bytes |
|---|---:|---|---:|
| `t.Position = Vec3.__new(x, y, z)` | 95 | `t:SetPosition(x, y, z)` | 0 |
| `local p = t.Position` | 95 | `local x, y, z = t:GetPosition()` | 0 |
| `local x = t.Position.X` | 94 | a property `X` of your class | 0 |
| `local p = world.Player` in each frame | 63 | read it once and keep it in a local | 0 |

A C# object that Lua gets from C# costs 63 bytes each time, the same object too. So keep what you use often. Writing a
struct that you kept, `t.Position = home`, is free; changing a field of it, `home.X = 1`, costs 78 bytes for a struct like
Unity's `Vector3`.

### 2. One call from C# in a frame

A call from C# takes time, so let Lua go over the objects. `script.Call(update, self, deltaTime)` with up to four
numbers, strings, booleans or Lua tables makes no garbage when `update` is a function that you keep; `script.Globals["update"]` in each frame costs 48 bytes. A
delegate is the fastest:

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

`coroutine.resume` with at most one value in and one out makes no garbage. It still takes time, so do not wake a coroutine in
each frame to ask whether its time has come. Let it say how long it waits:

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

`coroutine.create` takes 3.5 KB. For a delay, a list of times and functions is enough.

[frames.md](frames.md) has this scheduler grown up, as a file of a sample: it also waits for a condition, stops the
coroutines of an object that is destroyed, and uses the coroutine of a function that has ended for the next one, so
that a start takes nothing either.

### 4. Values instead of tables

`{ x = 1, y = 2 }` takes 401 bytes, one with four fields the same, one with five 713. An event that passes `who, amount` as arguments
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

`"Score: " .. score` costs 65 bytes. Remember what the label shows, and write it when the score is another one.

### 6. Functions made once

`after(0.5, function() ... end)` makes a new function in each call, 207 bytes and more with what it captures. Write the
function outside and pass it a value.

## What is free

Arithmetic, reading and writing fields of tables, `for i = 1, #list`, calls between Lua functions, `local a, b = f()`,
`math.max`, `pcall` of a Lua function, and C# methods, properties and events with numbers, strings, booleans and tables. A
`for ... in pairs(t)`, `ipairs(t)` or `next, t` is free too, however it ends. With a metatable on `t`, a loop with `pairs` makes 176 bytes and one with `ipairs` 416.

## Find it in your game

In Unity's Profiler, look at the column "GC Alloc" of the call that runs your script, and turn parts of the script off. The first
seconds allocate more, while lists grow and code runs for the first time.
