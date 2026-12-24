using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;

namespace MoonSharp.Soak
{
	/// <summary>An object of the game that scripts see.</summary>
	public class Enemy
	{
		public int Id;
		public int Health = 100;
		public string Name;
		public Place Place;
		public List<int> Items = new List<int>();

		public Enemy(int id)
		{
			Id = id;
			Name = "enemy " + id;
			Items.Add(id);
		}

		public event EventHandler Died;

		// Never emptied by the game: a handler that stays here is a leak of whoever added it.
		public static event Action<Enemy> AnyDied;

		public static int AnyDiedHandlers
		{
			get { return AnyDied == null ? 0 : AnyDied.GetInvocationList().Length; }
		}

		public void Hit(int damage)
		{
			Health -= damage;

			if (Health <= 0 && Died != null)
				Died(this, EventArgs.Empty);

			if (Health <= 0 && AnyDied != null)
				AnyDied(this);
		}

		public Place Move(Place by)
		{
			Place = new Place(Place.X + by.X, Place.Y + by.Y);
			return Place;
		}

		public int Hit(string weapon) { Hit(weapon.Length); return Health; }

		/// <summary>An error that pcall catches.</summary>
		public void Fail(string why) { throw new ScriptRuntimeException(why); }

		/// <summary>An exception that only the host catches.</summary>
		public void Break(string why) { throw new InvalidOperationException(why); }
	}

	public struct Place
	{
		public float X, Y;
		public Place(float x, float y) { X = x; Y = y; }
	}

	abstract class ScriptPart : Part
	{
		protected readonly Script Lua;

		protected ScriptPart(string code)
		{
			Lua = NewGame();
			Lua.DoString(code, null, "game");
		}

		public static Script NewGame()
		{
			UserData.RegisterType<Enemy>();
			UserData.RegisterType<Place>();
			UserData.RegisterType<EventArgs>();
			var lua = new Script();
			lua.Globals["Place"] = typeof(Place);
			lua.Globals["Enemy"] = typeof(Enemy);
			return lua;
		}

		public override long ScriptBytes() { return Lua.MeasureMemory(); }
	}

	/// <summary>Enemies come, are kept in tables by id and by name, act for 200 frames and go.</summary>
	class Objects : ScriptPart
	{
		readonly DynValue m_Add, m_Update, m_Remove;
		readonly Queue<Enemy> m_Alive = new Queue<Enemy>();

		public Objects() : base(@"
			local enemies, byName, count = {}, {}, 0
			function add(e) enemies[e.Id] = e  byName[e.Name] = { enemy = e, seen = 0 }  count = count + 1 end
			function update(frame, first)
				local e = enemies[first + frame % count]
				byName[e.Name].seen = frame
				e:Hit(1)
				e.Place = Place.__new(1, 2)
				e:Move(Place.__new(frame % 7, 1))
				return #e.Items + e.Place.X
			end
			function remove(e) enemies[e.Id] = nil  byName[e.Name] = nil  count = count - 1 end")
		{
			m_Add = Lua.Globals.Get("add");
			m_Update = Lua.Globals.Get("update");
			m_Remove = Lua.Globals.Get("remove");
		}

		public override void Frame(int frame)
		{
			var enemy = new Enemy(frame);
			m_Alive.Enqueue(enemy);
			Lua.Call(m_Add, enemy);

			if (m_Alive.Count > 200)
				Lua.Call(m_Remove, m_Alive.Dequeue());

			Lua.Call(m_Update, frame, m_Alive.Peek().Id);
		}
	}

	/// <summary>Coroutines that wait some frames and end, some that are dropped while they wait, some made by the host.</summary>
	class Coroutines : ScriptPart
	{
		readonly DynValue m_Start, m_Step, m_Body;
		readonly Queue<DynValue> m_Hosted = new Queue<DynValue>();

		public Coroutines() : base(@"
			local waiting = {}
			local function wait(n) for i = 1, n do coroutine.yield(i) end end
			function body(n) local t = { n } wait(n) return #t end
			function start(frame)
				local co = coroutine.create(function() local x = { frame } wait(10) pcall(wait, 10) return x end)
				waiting[frame] = co
				local w = coroutine.wrap(function(a) while true do a = coroutine.yield(a + 1) end end)
				w(1) w(2)
			end
			function step(frame)
				for f, co in pairs(waiting) do
					coroutine.resume(co)
					if coroutine.status(co) == 'dead' or (f % 3 == 0 and frame - f > 5) then waiting[f] = nil end
				end
			end")
		{
			m_Start = Lua.Globals.Get("start");
			m_Step = Lua.Globals.Get("step");
			m_Body = Lua.Globals.Get("body");
		}

		public override void Frame(int frame)
		{
			Lua.Call(m_Start, frame);
			Lua.Call(m_Step, frame);

			DynValue co = Lua.CreateCoroutine(m_Body);
			co.Coroutine.Resume(20);
			m_Hosted.Enqueue(co);

			// Half of them end, the others are dropped while they wait.
			if (m_Hosted.Count > 20)
			{
				DynValue old = m_Hosted.Dequeue();

				if (frame % 2 == 0)
					while (old.Coroutine.State == CoroutineState.Suspended)
						old.Coroutine.Resume();
			}
		}
	}

	/// <summary>Handlers and delegates made of Lua functions: added, called, removed.</summary>
	class Events : ScriptPart
	{
		readonly DynValue m_Watch, m_Forget;
		readonly Queue<Enemy> m_Watched = new Queue<Enemy>();
		readonly Queue<Action<int>> m_Callbacks = new Queue<Action<int>>();
		int m_Seen;

		public Events() : base(@"
			local handlers, died = {}, 0
			local function onAny(e) died = died + 1 end
			function watch(e)
				local h = function(sender, args) died = died + sender.Id * 0 + 1 end
				handlers[e.Id] = h
				e.Died.add(h)
				Enemy.AnyDied.add(onAny)
				e:Hit(200)
				subscribe(function(n) died = died + n end)
			end
			function forget(e, all)
				if all then e.Died.remove(handlers[e.Id]) end
				handlers[e.Id] = nil
				Enemy.AnyDied.remove(onAny)
			end")
		{
			m_Watch = Lua.Globals.Get("watch");
			m_Forget = Lua.Globals.Get("forget");
#if ENABLE_IL2CPP
			// Unity 2021.3 has no code for a delegate over a value type that nothing names (docs/source-generator.md).
			UserData.RegisterDelegateType<Action<int>>(f => new Action<int>(n => { f.Call(n); }));
#endif
			Lua.Globals["subscribe"] = (Action<Action<int>>)(callback => { m_Callbacks.Enqueue(callback); });
		}

		public override void Frame(int frame)
		{
			var enemy = new Enemy(frame);
			Lua.Call(m_Watch, enemy);
			m_Watched.Enqueue(enemy);

			if (m_Watched.Count <= 50)
				return;

			// Every second object goes with its handler still on it.
			Lua.Call(m_Forget, m_Watched.Dequeue(), frame % 2 == 0);
			m_Callbacks.Dequeue()(1);
			m_Seen++;

			// One for each object that is still watched.
			if (frame % Program.Period == 0 && Enemy.AnyDiedHandlers != m_Watched.Count)
				throw new InvalidOperationException(Enemy.AnyDiedHandlers + " handlers on the static event, not " + m_Watched.Count);
		}
	}

	/// <summary>Errors of scripts and of C#, caught on both sides.</summary>
	class Errors : ScriptPart
	{
		readonly DynValue m_Caught, m_Thrown, m_Deep, m_Broken;

		public Errors() : base(@"
			local log = {}
			function caught(e, n)
				local ok, m = pcall(error, 'plain ' .. n)
				local ok2, m2 = pcall(function() return e.Nothing.x end)
				local ok3, m3 = pcall(e.Fail, 'thrown ' .. n)
				local ok4, t = xpcall(function() error({ code = n }) end, function(err) return err end)
				local ok5, m5 = pcall(function() e:Fail('again ' .. n) end)
				log[n % 100] = { m, m2, m3, t.code, m5 }
				return not (ok or ok2 or ok3 or ok4 or ok5)
			end
			function thrown(n) local x = 'text ' .. n  error(x) end
			function deep(n) if n == 0 then error('deep') end  return 1 + deep(n - 1) end
			function broken(e, n) pcall(function() e:Break('from C# ' .. n) end) end")
		{
			m_Caught = Lua.Globals.Get("caught");
			m_Thrown = Lua.Globals.Get("thrown");
			m_Deep = Lua.Globals.Get("deep");
			m_Broken = Lua.Globals.Get("broken");
		}

		public override void Frame(int frame)
		{
			if (!Lua.Call(m_Caught, new Enemy(frame), frame).Boolean)
				throw new InvalidOperationException("an error was lost");

			// A C# exception costs much more than a frame of anything else.
			if (frame % 10 == 0)
				MustThrow(() => Lua.Call(m_Thrown, frame));

			if (frame % 100 == 0)
				{
				MustThrow(() => Lua.Call(m_Deep, 50));
				MustThrow(() => Lua.Call(m_Broken, new Enemy(frame), frame));
			}
		}

		public static void MustThrow(Action action)
		{
			try { action(); }
			catch (InterpreterException) { return; }
			catch (InvalidOperationException) { return; }

			throw new InvalidOperationException("no error");
		}
	}

	/// <summary>Tables with new keys all the time, strings, JSON, collections and delegates passed in both directions.</summary>
	class Values : ScriptPart
	{
		readonly DynValue m_Work;
		readonly Dictionary<string, object> m_Data = new Dictionary<string, object> { { "a", 1 }, { "b", "two" }, { "c", new[] { 1, 2, 3 } } };

		public Values() : base(@"
			local cache, queue, first, last = setmetatable({}, { __index = function(t, k) return #k end }), {}, 1, 0
			function work(frame, data, list, f)
				cache['key ' .. frame] = frame
				cache['key ' .. frame - 100] = nil
				last = last + 1  queue[last] = { frame, tostring(frame) }
				if last - first > 50 then queue[first] = nil  first = first + 1 end
				local s = json.serialize({ frame = frame, name = 'n' .. frame, list = { 1, 2, 3 } })
				local back = json.parse(s)
				local sum = 0
				for w in s:gmatch('%w+') do sum = sum + #w end
				s = s:gsub('%d', '%%'):upper():rep(2):sub(3, 9)
				table.sort(back.list, function(a, b) return a > b end)
				return f(sum + data.a + #data.b + data.c[2] + list[1] + back.list[1]), { s, back }
			end")
		{
			m_Work = Lua.Globals.Get("work");
		}

		public override void Frame(int frame)
		{
			int add = frame % 3;
			DynValue result = Lua.Call(m_Work, frame, m_Data, new List<int> { frame }, (Func<int, int>)(n => n + add));
			var back = result.Tuple[1].Table.Get(2).ToObject<Dictionary<string, object>>();

			if (Convert.ToInt32(back["frame"]) != frame) // a long in Lua 5.5, a double in 5.2
				throw new InvalidOperationException("wrong value");
		}
	}

	/// <summary>Whole scripts that a level makes and drops, some while a coroutine waits and a handler is on an object that stays.</summary>
	class Scripts : Part
	{
		readonly Queue<Script> m_Open = new Queue<Script>();
		readonly Enemy m_Player = new Enemy(1);

		public override void Frame(int frame)
		{
			if (frame % 100 != 0)
				return;

			Script lua = ScriptPart.NewGame();
			lua.Globals["player"] = m_Player;
			lua.Globals["frame"] = frame;
			lua.DoString(@"
				local n = 0
				h = function() n = n + 1 end
				player.Died.add(h)
				co = coroutine.create(function() for i = 1, 100 do coroutine.yield(i) end end)
				coroutine.resume(co)
				big = {} for i = 1, 100 do big[i] = { player, frame } end
				function close() player.Died.remove(h) end");
			m_Open.Enqueue(lua);

			if (m_Open.Count > 3)
			{
				Script old = m_Open.Dequeue();
				old.Call(old.Globals.Get("close"));
			}
		}
	}

	/// <summary>The other objects of a game, about 60 MB: what a table or a collection costs can depend on the size of the heap.</summary>
	class Heap : Part
	{
		readonly byte[][] m_Objects = new byte[500000][];
		readonly Random m_Random = new Random(1);

		public Heap()
		{
			for (int i = 0; i < m_Objects.Length; i++)
				m_Objects[i] = new byte[m_Random.Next(200)];
		}

		public override void Frame(int frame)
		{
			for (int i = 0; i < 5; i++)
				m_Objects[m_Random.Next(m_Objects.Length)] = new byte[m_Random.Next(200)];
		}
	}

	/// <summary>The same Script compiles the same file again and again, and code that is new each time.</summary>
	class Reload : ScriptPart
	{
		public Reload() : base("function tick(n) return n end") { }

		public override void Frame(int frame)
		{
			if (frame % 10 == 0)
				Lua.DoString("local v = 0 function tick(n) v = v + n return v end return tick(1)", null, "tick.lua");

			if (frame % 100 == 0)
			{
				Lua.DoString("return " + frame, null, "console");
				Errors.MustThrow(() => Lua.DoString("return " + frame + " +", null, "broken"));
			}
		}
	}
}
