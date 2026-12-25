using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Weak tables (__mode): entries go in collectgarbage() and Script.CollectWeakTablesBlocking, when nothing else holds the key or the value.
	/// What must stay is counted exactly. Of what must go, a few of 200 may stay: Mono and IL2CPP take any old word on the stack for a reference.
	/// </summary>
	[TestFixture]
	[EveryLuaVersion]
	public class WeakTableTests
	{
		const int N = 200, Few = 10;

		class Enemy
		{
			public object Friend;
		}

		class Named
		{
			public override bool Equals(object other) { return other is Named; }
			public override int GetHashCode() { return 1; }
		}

		struct Place
		{
			public int X;
		}

		class Source
		{
			public event EventHandler Fired;

			public void Fire()
			{
				if (Fired != null)
					Fired(this, EventArgs.Empty);
			}
		}

		// Its stack is gone after it, and with it what a conservative collector would take for references.
		static void Elsewhere(Action action)
		{
			Exception failed = null;
			var thread = new Thread(() =>
			{
				try { action(); }
				catch (Exception ex) { failed = ex; }
			}, 1 << 20);
			thread.Start();
			thread.Join();

			if (failed != null)
				Assert.Fail(failed.ToString());
		}

		static Script NewScript(bool withWeak = true)
		{
			UserData.RegisterType<Enemy>();
			UserData.RegisterType<Named>();
			UserData.RegisterType<Place>();
			UserData.RegisterType<Source>();
			UserData.RegisterType<EventArgs>();
			Script s = new Script(CoreModules.Preset_Complete);
			s.Globals["enemy"] = (Func<Enemy>)(() => new Enemy());
			s.Globals["named"] = (Func<Named>)(() => new Named());
			s.Globals["place"] = (Func<int, Place>)(x => new Place { X = x });
			s.Globals["N"] = N;
			s.DoString("function count(t) local n = 0 for k, v in pairs(t) do n = n + 1 end return n end");

			if (withWeak)
				s.DoString("function weak(mode) return setmetatable({}, { __mode = mode }) end");

			return s;
		}

		// Runs the first in one place, then collects, then counts what is left in the global t.
		static int Left(Script s, string code, string collect = "collectgarbage()")
		{
			Elsewhere(() => s.DoString(code));
			Elsewhere(() => s.DoString(collect));
#if ENABLE_IL2CPP
			// Its collector takes old addresses on a stack for references: on ARM64 they kept 42 of 540,000 entries for one collection, 3 for the next.
			Elsewhere(() => s.DoString(collect));
#endif
			return (int)s.DoString("return count(t)").Number;
		}

		[Test]
		public void Weak_KeysAndValuesThatNothingHoldsGo()
		{
			foreach (string make in new[] { "{}", "function() return i end", "coroutine.create(print)", "enemy()" })
			{
				foreach (string mode in new[] { "k", "v", "kv" })
				{
					string key = mode == "v" ? "i" : "x", value = mode == "k" ? "i" : "x";
					string fill = "t, held = weak('" + mode + "'), {} for i = 1, N do local x = " + make + " t[" + key + "] = " + value;
					Assert.LessOrEqual(Left(NewScript(), fill + " end"), Few, make + mode);
					Assert.AreEqual(N, Left(NewScript(), fill + " held[i] = x end"), make + mode + ", held");
				}
			}

			// one half of an entry is enough to end it
			Assert.LessOrEqual(Left(NewScript(), "t, held = weak('kv'), {} for i = 1, N do local k, v = {}, {} t[k] = v held[i] = i % 2 == 0 and k or v end"), Few);
			Assert.AreEqual(N, Left(NewScript(), "t = {} for i = 1, N do t[{}] = {} end weak('k')"), "a table without __mode");
			Assert.AreEqual(N, Left(NewScript(), "t = weak('') for i = 1, N do t[{}] = {} end"), "no letter");
			Assert.AreEqual(N, Left(NewScript(), "t = weak('k') for i = 1, N do t[i] = {} end"), "weak keys, values in a list");
		}

		// What a function still uses stays, and what it is done with goes, in register code (dead registers are not cleared until a
		// measurement) as in stack code. A hundred frames, because one word on the stack may keep one object.
		[Test]
		public void Weak_LocalsAndTemporariesOfRunningFunctions()
		{
			foreach (bool registers in new[] { true, false })
			{
				foreach (string[] test in new[]
				{
					new[] { "local o = {} t[o] = n local r = next_(n) return r, o", "live" },
					new[] { "local o = {} t[o] = n local r = next_(n) if n < 0 then return o end return r", "live" },
					new[] { "for _, o in ipairs({ {} }) do t[o] = n return (next_(n)), o end", "live" },
					new[] { "return second(keep({}), next_(n))", "live" },
					new[] { "local o = { v = keep({}), next_(n) } return o[1]", "live" },
					new[] { "local up = {} t[up] = n local function f() return up end local r = next_(n) return r, f()", "live" },
					new[] { "do local o = {} t[o] = n end local r = next_(n) return r", "gone" },
					new[] { "for i = 1, 1 do local o = {} t[o] = i end local r = next_(n) return r", "gone" },
					new[] { "local function make() local o = {} t[o] = n end make() local r = next_(n) return r", "gone" },
				})
				{
					Script s = NewScript();
					s.Options.RegisterVm = registers;
					int left = -1;
					Elsewhere(() => left = (int)s.DoString(@"
						t = weak('k')
						local deep
						local function next_(n) if n == 100 then collectgarbage() return count(t) end return (deep(n + 1)) end
						local function keep(o) t[o] = 1 return o end
						local function second(a, b) return b end
						function deep(n) " + test[0] + @" end
						return (deep(1))").Number);

					if (test[1] == "live")
						Assert.AreEqual(100, left, registers + ": " + test[0]);
					else
						Assert.LessOrEqual(left, Few, registers + ": " + test[0]);
				}
			}
		}

		// Values in Lua, which a script can make again at any time.
		[Test]
		public void Weak_StringsNumbersAndValuesOfCSharpStay()
		{
			Script s = NewScript();
			Assert.AreEqual(9, Left(s, @"t = weak('kv') t['a' .. 1] = 'b' .. 2 t[1.5] = true t[true] = 2 t[print] = print t[place(7)] = place(8) t[named()] = 1
				t[1] = 'x' t[2] = string.rep t[int64 and int64.new('5') or 5] = 1"));
			Assert.AreEqual(1, s.DoString("return t[named()]").Number);
		}

		// Without this, cache[obj] = { owner = obj } would stay for ever.
		[Test]
		public void Weak_AValueCanReferToItsKey()
		{
			Assert.LessOrEqual(Left(NewScript(), "t = weak('k') for i = 1, N do local x = {} t[x] = { owner = x } end"), Few);
			Assert.LessOrEqual(Left(NewScript(), "t = weak('k') for i = 1, N do local x = enemy() x.Friend = x t[x] = { owner = x, f = function() return x end } end"), Few);
			Assert.AreEqual(N, Left(NewScript(), "t, held = weak('k'), {} for i = 1, N do local x = {} t[x] = { owner = x } held[i] = x end"));

			// The value of one entry is the key of the next, through two tables: all stay with the first key.
			const string chain = "a, t, first = weak('k'), weak('k'), {} for c = 1, 20 do local x = {} first[c] = x for i = 1, N / 20 do local y, z = {}, {} a[x] = y t[y] = z x = z end end";
			Script s = NewScript();
			Assert.AreEqual(N, Left(s, chain));
			Assert.LessOrEqual(Left(s, "first = nil"), N / 2);
			Assert.LessOrEqual(Math.Abs(s.DoString("return count(a) - count(t)").Number), Few);
		}

		// A level that the script drops, with one collection in the call that drops it. An old word on the native stack, left by the call that
		// made the level, kept all of it on Mono, and on IL2CPP in up to 10 of 200 rounds.
		[Test]
		public void Weak_WhatAnEarlierCallMadeGoes()
		{
			Script s = NewScript();
			s.DoString(@"a, t = weak('k'), weak('k')
				function level() first = {} for c = 1, 20 do local x = {} first[c] = x for i = 1, 10 do local y, z = {}, {} a[x] = y t[y] = z x = z end end end
				function leave() first = nil collectgarbage() return count(t) end");
			int stayed = 0;

			for (int k = 0; k < 20; k++)
			{
				s.Call(s.Globals.Get("level"));

				if (s.Call(s.Globals.Get("leave")).Number > N / 2)
					stayed++;
			}

			Assert.LessOrEqual(stayed, 2, "levels that stayed");
		}

		// Each time an object comes to Lua it gets a new userdata. The object counts, not the userdata.
		[Test]
		public void Weak_GoesByTheObjectBehindAUserdata()
		{
			Script s = NewScript();
			var enemies = new List<Enemy>();
			Elsewhere(() =>
			{
				DynValue add = s.DoString("t, names = weak('k'), weak('v') return function(e, i) t[e] = { id = i } names[i] = e end");

				for (int i = 0; i < N; i++)
				{
					enemies.Add(new Enemy());
					s.Call(add, enemies[i], i);
				}
			});

			for (int r = 0; r < 2; r++)
			{
				Elsewhere(() => Assert.AreEqual(0, s.CollectWeakTablesBlocking()));
				DynValue id = s.DoString("return function(e, i) return names[i] == e and t[e].id end");

				for (int i = 0; i < N; i++)
					Assert.AreEqual(i, s.Call(id, enemies[i], i).Number);
			}

			Elsewhere(() => enemies.RemoveRange(0, N / 2));
			enemies.TrimExcess();
			int gone = 0;

			// In an IL2CPP player 10 of the 100 stayed after the first call in 2 of 400 runs, and 1 or 2 after the third.
			for (int r = 0; r < 3; r++)
				Elsewhere(() => gone += s.CollectWeakTablesBlocking());

			Assert.LessOrEqual(gone, N);
			Assert.GreaterOrEqual(gone, N - 2 * Few);
			Assert.AreEqual(2 * N - gone, s.DoString("return count(t) + count(names)").Number);
			Assert.AreEqual(N / 2, s.Call(s.DoString("return function(e) return t[e].id end"), enemies[0]).Number);
			GC.KeepAlive(enemies);
		}

		// Nothing in Lua refers to the closure any more, only the event does.
		[Test]
		public void Weak_ATableThatOnlyAnEventReaches()
		{
			Script s = NewScript();
			var source = new Source();
			s.Globals["source"] = source;
			Elsewhere(() => s.DoString(@"
				local cache, n = setmetatable({}, { __mode = 'k' }), 0
				for i = 1, N do cache[{}] = i end
				source.Fired.add(function() left = count(cache) end)
				source = nil"));
			Elsewhere(() => s.DoString("collectgarbage()"));
			source.Fire();
			Assert.LessOrEqual(s.Globals.Get("left").Number, Few);
		}

		// The inner table is in an entry that goes, and holds the object that decides about the entry.
		[Test]
		public void Weak_AWeakTableInAnEntryThatGoes()
		{
			Assert.LessOrEqual(Left(NewScript(), "t = weak('k') for i = 1, N do local x = enemy() local inner = weak('k') inner[{}] = 1 getmetatable(inner).owner = x t[x] = inner end"), Few);

			// And in one that stays because of C#: what is in it goes.
			Script s = NewScript();
			var enemy = new Enemy();
			Elsewhere(() => s.Call(s.DoString("return function(e) local inner = {} cache = weak('k') cache[e] = inner setmetatable(inner, { __mode = 'k' }) for i = 1, N do inner[{}] = i end end"), enemy));
			Elsewhere(() => s.DoString("collectgarbage()"));
			Assert.LessOrEqual(s.Call(s.DoString("return function(e) return count(cache[e]) end"), enemy).Number, Few);
			GC.KeepAlive(enemy);
		}

		// C# holds the key, whose value leads back to the table: the object of the table goes all the same.
		[Test]
		public void Weak_ACacheThatLeadsBackToItsOwner()
		{
			foreach (string mode in new[] { "k", "kv" })
			{
				Script s = NewScript();
				var world = new Enemy();
				s.Globals["world"] = (Func<Enemy>)(() => world);
				Assert.LessOrEqual(Left(s, "t = weak('k') for i = 1, N do local x = {} t[x] = true x.cache = weak('" + mode + "') x.cache[world()] = { x } end"), Few, mode);
				GC.KeepAlive(world);
			}
		}

		private static int Listed(Script s)
		{
			return ((List<WeakReference>)typeof(Script).GetField("m_WeakTables", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(s)).Count;
		}

		// Each setmetatable with a __mode added a WeakReference: a sandboxed script took the whole process down.
		[Test]
		public void Weak_ATableIsListedOnce()
		{
			foreach (bool registers in new[] { true, false })
			{
				foreach (string code in new[]
				{
					"local mt, t = { __mode = 'k' }, {} for i = 1, 300000 do setmetatable(t, mt) end",
					"local t = {} for i = 1, 300000 do setmetatable(t, { __mode = 'k' }) end",
					"local t = {} for i = 1, 100000 do setmetatable(t, nil) setmetatable(t, { __mode = 'v' }) end",
				})
				{
					Script s = NewScript(false);
					s.Options.RegisterVm = registers;
					s.DoString(code);
					Assert.AreEqual(1, Listed(s), code);
				}
			}
		}

		// Of tables that live shortly, the list has those that live and those that no collection has seen yet.
		[Test]
		public void Weak_TheListStaysInProportion()
		{
			Script s = NewScript(false);
			int most = 0;
			s.Globals["look"] = (Action)(() =>
			{
				GC.Collect();
				s.DoString("for i = 1, 3000 do setmetatable({}, mt) end");
				most = Math.Max(most, Listed(s));
			});
			s.DoString("mt, held = { __mode = 'k' }, {} for i = 1, 1000 do held[i] = setmetatable({}, mt) end for i = 1, 200 do look() end");
			Assert.GreaterOrEqual(most, 1000);
			Assert.Less(most, 20000, "of 601,000");

			// The last ones move into the places of those that are gone.
			s.DoString("for i = 1, 100 do held[i] = setmetatable({}, mt) end");
			GC.Collect();
			s.DoString("for i = 1, 50 do setmetatable({}, mt) end");
			var listed = (List<WeakReference>)typeof(Script).GetField("m_WeakTables", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(s);
			var alive = new HashSet<object>(listed.ConvertAll(w => w.Target));
			Assert.AreEqual(0, s.Globals.Get("held").Table.Values.Count(v => !alive.Contains(v.Table)));
		}

		[Test]
		public void Weak_ListedTablesCountForTheMemoryLimit()
		{
			Script s = NewScript(false);
			s.DoString("mt, held = { __mode = 'k' }, {} for i = 1, 1000 do held[i] = {} end");
			long before = s.MeasureMemory();
			s.DoString("for i = 1, 1000 do setmetatable(held[i], mt) end");
			Assert.Greater(s.MeasureMemory() - before, 50000);

			// Tables that nothing holds do not end in an error, however many.
			s = Script.CreateSandboxed(CoreModules.Preset_SoftSandbox | CoreModules.Metatables, 0, 4000000);
			s.DoString("local mt = { __mode = 'k' } for i = 1, 200000 do setmetatable({}, mt) end");
			var ex = Assert.Throws<ScriptRuntimeException>(() => s.DoString("local mt, held = { __mode = 'k' }, {} for i = 1, 1e9 do held[i] = setmetatable({}, mt) end"));
			StringAssert.Contains("not enough memory", ex.Message);
		}

		// A stop comes before the first entry is taken out.
		[Test]
		public void Weak_LimitsStopACollection()
		{
			foreach (bool registers in new[] { true, false })
			{
				Script s = null;
				var stops = new long[2];

				// A limit of instructions, which counts them, stops at the same one each time. Nothing can go here: on Mono an entry that stays
				// for a while would be one step more.
				for (int k = 0; k < 2; k++)
				{
					s = NewScript();
					s.Options.RegisterVm = registers;
					s.DoString("t = weak('k') keep = {} for i = 1, 30000 do keep[i] = {} t[keep[i]] = i end");
					s.Options.InterruptHandler = n => { stops[k] = n; return n > 2000000; };
					Assert.Throws<ScriptInterruptedException>(() => s.DoString("rounds = 0 while rounds < 25 do collectgarbage() rounds = rounds + 1 end"));
					s.Options.InterruptHandler = null;
				}

				Assert.AreEqual(stops[0], stops[1]);

				// The walk alone takes longer than this.
				s.DoString("for i = 1, 60000 do t[{}] = i end");
				double all = s.DoString("return (count(t))").Number;
				s.TimeLimitMs = 1;
				Assert.Throws<ScriptInterruptedException>(() => s.DoString("collectgarbage()"));
				s.TimeLimitMs = 0;
				Assert.AreEqual(all, s.DoString("return (count(t))").Number);

				for (int limit = 1; limit < 60; limit += 7)
				{
					s.DoString("for i = 1, 60000 do t[{}] = i end");
					s.TimeLimitMs = limit;

					try { s.DoString("while true do collectgarbage() end"); }
					catch (ScriptInterruptedException) { }

					s.TimeLimitMs = 0;
					Assert.IsTrue(s.DoString("local n = 0 for k, v in pairs(t) do n = n + 1 if type(k) ~= 'table' or type(v) ~= 'number' or t[k] ~= v then return false end end "
						+ "for _, x in ipairs(keep) do if not t[x] then return false end end return n >= #keep").Boolean, "limit " + limit);
				}

				// Of 540,000 that this thread made; a collection that did not end leaves thousands.
				Assert.LessOrEqual(Left(s, ""), 30000 + 10 * Few);
			}
		}

		// The word in a dump counts as in a text.
		[Test]
		public void Weak_InADump()
		{
			Script s = NewScript(false);
			var stream = new System.IO.MemoryStream();
			s.Dump(s.LoadString("t = setmetatable({}, { __mode = 'k' }) for i = 1, N do t[{}] = i end late = {} setmetatable(late, meta) meta.__mode = 'k' for i = 1, N do late[{}] = i end"), stream);
			Script other = NewScript(false);
			other.DoString("meta = {}");
			Elsewhere(() => { stream.Position = 0; other.DoStream(stream); });
			Assert.LessOrEqual(Left(other, ""), Few);
			Assert.LessOrEqual(other.DoString("return count(late)").Number, Few);
		}

		// A field that was set to nil keeps its key until the next new one, for next.
		[Test]
		public void Weak_AClearedFieldOfAnotherTableHoldsNothing()
		{
			Script s = NewScript();
			Assert.LessOrEqual(Left(s, "t, alive = weak('k'), {} for i = 1, N do local x = enemy() alive[x] = true t[x] = i end for x in pairs(alive) do alive[x] = nil end"), Few);
			Assert.AreEqual(3, s.DoString("alive.a = 1 alive.b = 2 alive[1] = 3 return count(alive)").Number);
		}

		[Test]
		public void Weak_ModeInOtherWays()
		{
			Assert.LessOrEqual(Left(NewScript(), "t = {} local mt = {} setmetatable(t, mt) mt.__mode = 'k' for i = 1, N do t[{}] = i end"), Few, "set later");
			Assert.LessOrEqual(Left(NewScript(), "t = setmetatable({}, { ['__' .. 'mode'] = 'k' }) for i = 1, N do t[{}] = i end"), Few, "made at run time");
			Assert.LessOrEqual(Left(NewScript(), "t = {} setmetatable(t, t) t.__mode = 'k' for i = 1, N do t[{}] = i end"), Few + 1, "its own metatable");
			Assert.AreEqual(N, Left(NewScript(), "t = weak('k') getmetatable(t).__mode = nil for i = 1, N do t[{}] = i end"), "taken away");

			Script s = NewScript();
			Table t = new Table(s), mt = new Table(s);
			mt["__mode"] = "v";
			t.MetaTable = mt;
			s.Globals["t"] = t;
			Assert.LessOrEqual(Left(s, "for i = 1, N do t[i] = {} end"), Few, "from C#");

			var dump = new System.IO.MemoryStream();
			s.Dump(s.LoadString("t = {} local mt = {} setmetatable(t, mt) mt.__mode = 'k' for i = 1, N do t[{}] = i end"), dump);
			dump.Position = 0;
			s = NewScript();
			Elsewhere(() => s.DoStream(dump));
			Assert.LessOrEqual(Left(s, ""), Few, "from a dump");
		}

		[Test]
		public void Weak_WhatAScriptStillUsesStays()
		{
			Script s = NewScript();
			DynValue r = s.DoString(@"
				local t, x, up = weak('k'), {}, {}
				t[x] = 'local' t[up] = 'upvalue'
				local f = function() return t[up] end
				local co = coroutine.wrap(function() local y = {} t[y] = 'suspended' coroutine.yield() return t[y] end) co()
				local function deep(n, z) if n == 0 then collectgarbage() return t[z] end local r = deep(n - 1, z) return r end
				local d = deep(50, x)
				return d, t[x], f(), co()");
			Assert.AreEqual("local local upvalue suspended", string.Join(" ", Array.ConvertAll(r.Tuple, v => v.String)));
		}

		// Entries that stay keep their place, whatever was done to the table, and pairs goes on after a collection within the loop.
		[Test]
		public void Weak_OrderAndLengthStay()
		{
			for (int seed = 1; seed <= 60; seed++)
			{
				DynValue r = NewScript().DoString(@"
					math.randomseed(" + seed + @")
					local mode = ({ 'k', 'v', 'kv' })[math.random(3)]
					local t, plain, held = weak(mode), {}, {}
					local function thing() local x = {} held[#held + 1] = x return x end
					local keys = {} for i = 1, 30 do keys[i] = i % 3 == 0 and thing() or i % 3 == 1 and i or 'k' .. i end
					local function same()
						local a, b = {}, {}
						for k, v in pairs(plain) do a[#a + 1] = k a[#a + 1] = v end
						local n = 0
						for k, v in pairs(t) do if plain[k] ~= nil then b[#b + 1] = k b[#b + 1] = v end n = n + 1 if n == 3 then collectgarbage() end end
						if #a ~= #b or #t ~= #plain then return false end
						for i = 1, #a do if a[i] ~= b[i] then return false end end
						return true
					end
					for i = 1, 60 do
						local k, v = keys[math.random(30)], math.random(3) > 1 and thing() or nil
						t[k] = v plain[k] = v
						if mode ~= 'v' then t[{}] = {} plain[t] = 1 plain[t] = nil end -- goes
						if math.random(8) == 1 then collectgarbage() if not same() then return i end end
					end
					return 'same'");
				Assert.AreEqual("same", r.ToObject(), "seed " + seed);
			}
		}

		[Test]
		public void Weak_AReadOnlyTableAndALoopOverOne()
		{
			Script s = NewScript();
			Elsewhere(() => s.DoString("t = weak('k') for i = 1, N do t[{}] = i end"));
			s.Globals.Get("t").Table.ReadOnly = true;
			Assert.LessOrEqual(Left(s, ""), Few);

			// the key that the loop is at is held by the loop
			Elsewhere(() => s.DoString("t = weak('k') for i = 1, N do t[{}] = i end seen = 0 for k, v in pairs(t) do seen = seen + 1 collectgarbage() assert(t[k] == v) end"));
			Assert.LessOrEqual(s.Globals.Get("seen").Number, 2 * Few);
			Assert.GreaterOrEqual(s.Globals.Get("seen").Number, 1);
		}

		// Every other script keeps what collectgarbage() did: a cleared field, which only the new collection looks at, shows which one ran.
		[Test]
		public void Weak_OnlyScriptsWithTheWordCollect()
		{
			foreach (string word in new[] { "", "local x = '__mode' " })
			{
				Script s = NewScript(false);
				var enemies = new WeakReference[20];
				Elsewhere(() =>
				{
					DynValue add = s.DoString(word + "t = setmetatable({}, { __index = {} }) return function(e) t[e] = 1 end");

					for (int i = 0; i < enemies.Length; i++)
					{
						var e = new Enemy();
						enemies[i] = new WeakReference(e);
						s.Call(add, e);
					}

					s.DoString("for e in pairs(t) do t[e] = nil end");
				});
				Elsewhere(() => s.DoString("collectgarbage('step') collectgarbage('count')"));
				GC.Collect();
				Assert.AreEqual(20, Array.FindAll(enemies, e => e.IsAlive).Length, word);
				Elsewhere(() => s.DoString("collectgarbage()"));
				GC.Collect();
				int alive = Array.FindAll(enemies, e => e.IsAlive).Length;
				Assert.IsTrue(word == "" ? alive == 20 : alive <= Few, word + alive);
				GC.KeepAlive(s);
			}
		}

		// An object can be in many entries, and the memory limit counts a weak table as what it is: it holds them.
		[Test]
		public void Weak_ManyTablesAndTheMemoryLimit()
		{
			Script s = NewScript();
			s.MemoryLimit = 4 << 20;
			Elsewhere(() => s.DoString(@"
				caches = {} for i = 1, 50 do caches[i] = weak(i % 2 == 0 and 'k' or 'kv') end
				for round = 1, 40 do
					for i = 1, 100 do local x = { ('x'):rep(500) } for _, c in ipairs(caches) do c[x] = x end end
					collectgarbage()
				end
				t = caches[1]"));
			Assert.LessOrEqual(Left(s, ""), Few);
		}
	}
}
