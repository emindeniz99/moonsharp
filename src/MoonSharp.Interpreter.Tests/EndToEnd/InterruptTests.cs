using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// ScriptOptions.InterruptHandler: a host can stop a script that does not return, and pcall cannot
	/// swallow the stop.
	/// </summary>
	[TestFixture]
	[EveryLuaVersion]
	public class InterruptTests
	{
		const long Budget = 1000000;

		static Script WithBudget(long budget, CoreModules modules = CoreModules.Preset_Default)
		{
			Script s = new Script(modules);
			s.Options.InterruptHandler = n => n >= budget;
			return s;
		}

		static ScriptInterruptedException AssertInterrupted(Script s, string code)
		{
			ScriptInterruptedException ex = Assert.Throws<ScriptInterruptedException>(() => s.DoString(code));
			Assert.IsTrue(ex.Instructions >= Budget, "instructions before the interrupt");
			Assert.Less(ex.Instructions, Budget + 10000);
			return ex;
		}

		[Test]
		public void Interrupt_StopsEndlessLoops()
		{
			AssertInterrupted(WithBudget(Budget), "while true do end");
			AssertInterrupted(WithBudget(Budget), "repeat until false");
			AssertInterrupted(WithBudget(Budget), "local i = 0 while true do i = i + 1 end");
			AssertInterrupted(WithBudget(Budget), "local function f() return f() end f()");
		}

		[Test]
		public void Interrupt_IsNotCaughtByScriptErrorHandlers()
		{
			Script s = WithBudget(Budget);
			s.Globals["reached"] = false;

			AssertInterrupted(s, "pcall(function() while true do end end) reached = true");
			AssertInterrupted(s, "xpcall(function() while true do end end, function(m) reached = true return m end) reached = true");
			AssertInterrupted(s, "local co = coroutine.create(function() while true do end end) coroutine.resume(co) reached = true");
			AssertInterrupted(s, "coroutine.wrap(function() while true do end end)() reached = true");

			Assert.IsFalse(s.Globals.Get("reached").Boolean);
		}

		[Test]
		public void Interrupt_StopsAPlainFindOfALongPatternThatNearlyMatchesEverywhere()
		{
			// One call, no instructions: 199,000 places times 1,000 equal characters before the difference
			// for a search that compares them all, as Mono's does.
			Script s = new Script(CoreModules.Preset_Default);
			int calls = 0;
			s.Options.InterruptHandler = n => { calls++; return false; };
			s.DoString("subject, pattern = ('a'):rep(200000), ('a'):rep(1000) .. 'b' .. ('a'):rep(8)");
			calls = 0;

			Assert.IsTrue(s.DoString("return subject:find(pattern, 1, true)").IsNil());
			Assert.IsTrue(calls >= 10, "interrupt handler calls during the search" + ": " + calls);
			Assert.AreEqual(199001, s.DoString("return ((subject .. 'b' .. subject):find(pattern, 1, true))").Number);
			Assert.AreEqual(1, s.DoString("return ((pattern .. subject):find(pattern, 1, true))").Number);
			Assert.AreEqual(200001, s.DoString("return ((subject .. pattern):find(pattern, 1, true))").Number);
			Assert.AreEqual(200001, s.DoString("return ((subject .. pattern):find(pattern, 200001, true))").Number);
			Assert.IsTrue(s.DoString("return (subject .. pattern):find(pattern, 200002, true)").IsNil());
			Assert.AreEqual(100, s.DoString("return (subject:find('', 100, true))").Number);

			s.Options.InterruptHandler = n => true;
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("return subject:find(pattern, 1, true)"));

			// A pattern of more than 4,096 characters, which has a path of its own: 50,000 places where the
			// first character and the last one that differs from it fit.
			s.Options.InterruptHandler = n => { calls++; return false; };
			s.DoString("subject, pattern = ('ab'):rep(50000), ('ab'):rep(2500) .. 'cb' .. ('ab'):rep(8)");
			calls = 0;

			Assert.IsTrue(s.DoString("return subject:find(pattern, 1, true)").IsNil());
			Assert.IsTrue(calls >= 10, "interrupt handler calls during the search for a long pattern" + ": " + calls);
			Assert.AreEqual(100001, s.DoString("return ((subject .. pattern):find(pattern, 1, true))").Number);
			Assert.AreEqual(95001, s.DoString("return ((subject .. 'cb' .. subject):find(pattern, 1, true))").Number);
			Assert.AreEqual(1, s.DoString("return ((pattern .. subject):find(pattern, 1, true))").Number);
			Assert.IsTrue(s.DoString("return (pattern .. subject):find(pattern, 2, true)").IsNil());
			Assert.AreEqual(3, s.DoString("local a = ('a'):rep(5000) return (('bb' .. a .. a):find(a, 2, true))").Number);
		}

		[Test]
		public void Interrupt_StopsLoopsRunFromCSharpCallbacks()
		{
			// The count spans the whole call from the host, through C# and back into Lua.
			Script s = WithBudget(Budget);
			s.Globals["callLua"] = DynValue.NewCallback((ctx, args) => ctx.Call(args[0]));

			AssertInterrupted(s, "callLua(function() while true do end end)");
			AssertInterrupted(s, "local t = setmetatable({}, { __index = function() while true do end end }) return t.x");
		}

		[Test]
		public void Interrupt_ScriptStaysUsable()
		{
			Script s = WithBudget(Budget);
			AssertInterrupted(s, "while true do end");

			// A later call starts a new count.
			Assert.AreEqual(5050, s.DoString("local s = 0 for i = 1, 100 do s = s + i end return s").Number);

			DynValue co = s.CreateCoroutine(s.DoString("return function() while true do end end"));
			Assert.Throws<ScriptInterruptedException>(() => co.Coroutine.Resume());
			Assert.AreEqual(CoroutineState.Dead, co.Coroutine.State);
		}

		[Test]
		public void Interrupt_CountIsDeterministic()
		{
			// The handler sees the same counts for the same script, every run, every host.
			var first = new List<long>();
			var second = new List<long>();

			foreach (var seen in new[] { first, second })
			{
				Script s = new Script();
				s.Options.InterruptHandler = n => { seen.Add(n); return false; };
				s.DoString("local function fib(n) if n < 2 then return n end return fib(n - 1) + fib(n - 2) end return fib(20)");
			}

			CollectionAssert.AreEqual(first, second);
			Assert.Greater(first.Count, 10);

			// Every 10,000 instructions; the count includes the instruction about to run.
			for (int i = 0; i < first.Count; i++)
				Assert.AreEqual(10000L * (i + 1) + 1, first[i]);
		}

		// One library call can run for seconds inside a single instruction: a host's time limit could not
		// stop string.rep('a', 2e7):gsub('a', 'b') (2.6 s under a 100 ms limit). Library loops now ask the
		// handler too. The handler here stops the script on its third call; before, these chunks run 2 to 4
		// instructions and the handler was never called.
		[Test]
		public void Interrupt_StopsLongLibraryCalls()
		{
			string[] chunks =
			{
				"return (string.gsub(s, 'a', 'b'))",
				"return (string.find(s:sub(1, 3000), '.-b'))",
				"for w in string.gmatch(s, 'x') do end",
				"return #string.rep('ab', 3e6)",
				"return #table.concat(t)",
				"table.sort(t)",
				"return load(code)",
				"return dynamic.prepare(text)",
			};

			foreach (string chunk in chunks)
			{
				Script s = new Script(CoreModules.Preset_Complete);
				bool armed = false;
				int calls = 0;
				long last = -1;
				s.Options.InterruptHandler = n => { last = n; return armed && ++calls >= 3; };
				s.Globals["s"] = new string('a', 1000000);
				s.DoString("t = {} for i = 1, 200000 do t[i] = (i * 7919) % 200000 end code, text = ('x = 1 '):rep(50000), '1' .. (' + 1'):rep(50000)");

				armed = true;
				ScriptInterruptedException ex = Assert.Throws<ScriptInterruptedException>(() => s.DoString(chunk), chunk);

				// Library steps do not count as instructions: the count stays that of the few instructions run. The tokens
				// and instructions of a load do.
				if (chunk.Contains("load") || chunk.Contains("prepare"))
					Assert.Greater(ex.Instructions, 20000, chunk);
				else
					Assert.Less(ex.Instructions, 100, chunk);

				Assert.AreEqual(last, ex.Instructions, chunk);
			}
		}

		// Each level returns the values of the one below and one more, so 5,000 levels copy 12.5 million values in 40,000
		// instructions. A deeper recursion ran for a second between two looks at the handler.
		[Test]
		public void Interrupt_CountsTheValuesThatAReturnCopies()
		{
			foreach (string f in new[]
			{
				"local function f(n) if n == 0 then return end return n, f(n - 1) end",
				"local f = setmetatable({}, { __call = function(self, n) if n == 0 then return end return n, self(n - 1) end })"
			})
			{
				foreach (bool registers in new[] { false, true })
				{
					Script s = new Script(CoreModules.Preset_Complete);
					s.Options.RegisterVm = registers;
					int asked = 0;
					s.Options.InterruptHandler = n => { asked++; return false; };
					Assert.AreEqual(5000, s.DoString(f + " return select('#', f(5000))").Number);
					// a quarter of the values, as for arguments: 3.1 million steps
					Assert.Greater(asked, 250, f);
				}
			}
		}

		// The handler says it once, and a C# function that catches every exception hid the stop from the script, which went on.
		[Test]
		public void Interrupt_AStopHoldsWhenACallbackCatchesIt()
		{
			UserData.RegisterType<Catching>();

			foreach (string code in new[]
			{
				"try(spin) for i = 1, 1e6 do count() end",
				"try(spin) count()",
				"local ok = pcall(try, spin) count()",
				"pcall(function() try(spin) count() end) count()",
				"try(spin) try(count)",
				"try(spin) coroutine.wrap(count)()",
				"local co = coroutine.wrap(function() try(spin) count() end) co() count()",
				"local co = coroutine.create(function() coroutine.yield() count() end) coroutine.resume(co) try(spin) coroutine.resume(co)",
				"try(spin) ('x'):rep(1e5):gsub('x', count)",
				"local t = setmetatable({}, { __index = function() count() end }) try(spin) local x = t.a",
				"try(function() try(spin) count() end) count()",
				"object.Spins = spin count()",
				"return try(spin)",
				"try(function() return try(spin) end)",
				"coroutine.wrap(function() coroutine.yield(try(spin)) end)() count()"
			})
			{
				Script s = new Script(CoreModules.Preset_Complete);
				int counted = 0, asked = 0;
				bool stop = false;
				s.Options.InterruptHandler = n => { bool now = stop; stop = false; asked++; return now; };
				s.Globals["count"] = (System.Action)(() => counted++);
				s.Globals["try"] = DynValue.NewCallback((c, a) =>
				{
					try { return a[0].Type == DataType.Function ? a[0].Function.Call() : c.Call(a[0]); }
					catch (System.Exception) { return DynValue.Nil; }
				});
				s.Globals["object"] = UserData.Create(new Catching());
				s.Globals["now"] = (System.Action)(() => stop = true);
				s.DoString("function spin() now() while true do end end");
				DynValue run = s.LoadString(code);
				var ex = Assert.Throws<ScriptInterruptedException>(() => s.Call(run), code);
				Assert.AreEqual(0, counted, code);
				Assert.Greater(ex.Instructions, 0, code);

				// The next call of the host starts afresh, and so does a coroutine that it resumes.
				Assert.AreEqual(50000, s.DoString("local n = 0 for i = 1, 50000 do n = n + 1 end return n").Number, code);
				Assert.AreEqual(3, s.CreateCoroutine(s.LoadString("return 1 + 2")).Coroutine.Resume().Number, code);
			}
		}

		public class Catching
		{
			public Closure Spins { set { try { value.Call(); } catch (System.Exception) { } } }
		}

		// The host drives a coroutine: a yield after the stop would have looked like any other.
		[Test]
		public void Interrupt_AStopDoesNotEndInAYield()
		{
			foreach (string code in new[] { "coroutine.yield(try(spin))", "try(spin) coroutine.yield(1)", "return try(spin)" })
			{
				Script s = new Script(CoreModules.Preset_Complete);
				bool stop = false;
				s.Options.InterruptHandler = n => { bool now = stop; stop = false; return now; };
				s.Globals["try"] = DynValue.NewCallback((c, a) => { try { a[0].Function.Call(); } catch (System.Exception) { } return DynValue.Nil; });
				s.Globals["now"] = (System.Action)(() => stop = true);
				s.DoString("function spin() now() while true do end end");
				Coroutine co = s.CreateCoroutine(s.LoadString(code)).Coroutine;
				Assert.Throws<ScriptInterruptedException>(() => co.Resume(), code);
				Assert.AreEqual(CoroutineState.Dead, co.State, code);
			}
		}

		// The time of a script can go by in C#: 50 calls of 20 ms are 200 instructions, and the handler was not asked once.
		[Test]
		public void Interrupt_IsAskedAfterSlowCalls()
		{
			UserData.RegisterType<SlowObject>();

			foreach (string code in new[] { "for i = 1, 50 do slow() end", "for i = 1, 50 do pcall(slow) end", "for i = 1, 50 do local x = object.Slow end", "for i = 1, 50 do object.Slow = 1 end",
				"for i = 1, 50 do object:Wait() end", "local o = object for i = 1, 50 do local x = o:Wait() end", "local f = object.Wait for i = 1, 50 do f(object) end",
				"local t = setmetatable({}, { __index = slow }) for i = 1, 50 do local x = t.a end", "for i = 1, 50 do coroutine.wrap(slow)() end", "for x in slow do end", "local t = {} for i = 1, 50 do t[i] = -i end table.sort(t, less)",
				"for i = 1, 200 do fast() end for i = 1, 50 do slow() end", "for i = 1, 50 do tail(1, 2) end", "local t = {} for i = 1, 50 do t[i] = -i end table.sort(t, tail)" })
			{
				Script s = new Script(CoreModules.Preset_Complete);
				int calls = 0;
				var counts = new List<long>();
				s.Options.InterruptHandler = n => { counts.Add(n); return calls >= 5; };
				System.Func<double> slow = () => { calls++; System.Threading.Thread.Sleep(20); return 1; };
				s.Globals["slow"] = slow;
				s.Globals["less"] = (System.Func<double, double, bool>)((a, b) => { slow(); return a < b; });
				s.Globals["fast"] = (System.Func<double>)(() => 1);
				DynValue ends = s.DoString("return function(a, b) return a < b end");
				s.Globals["tail"] = DynValue.NewCallback((c, a) => { slow(); return DynValue.NewTailCallReq(ends, a.GetArray()); });
				s.Globals["object"] = UserData.Create(new SlowObject { Sleep = slow });
				Assert.Throws<ScriptInterruptedException>(() => s.DoString(code), code);
				// the four that a look at the clock can be away, and one more
				Assert.LessOrEqual(calls, 10, code);
				// The count is that of its last turn: a budget of instructions sees nothing new.
				Assert.IsTrue(counts.TrueForAll(n => n == 1), code);
			}
		}

		// The handler of xpcall runs on a reserve then, more stack than the limit allows, that has to go back when a stop ends it.
		[Test]
		public void Interrupt_AStopEndsTheHandlerOfAMemoryError()
		{
			foreach (bool registers in new[] { false, true })
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.Options.RegisterVm = registers;
				bool handling = false, went = false;
				s.Options.InterruptHandler = n => handling;
				s.Globals["handling"] = (System.Action)(() => handling = true);
				s.Globals["went"] = (System.Action)(() => went = true);
				s.DoString(@"
					local function f(n) local a, b, c = n, n, n return 1 + f(n + 1) end
					function spin() xpcall(f, function(m) pcall(error, 'x') handling() while true do end end, 1) went() end
					function fine() local ok, m = xpcall(f, function(m) pcall(error, 'x') return 'handled ' .. tostring(m):match('not enough memory') end, 1) return m end");

				for (int room = 200000; room < 3000000; room = room * 5 / 4)
				{
					s.MemoryLimit = 0;
					long held = s.MeasureMemory();
					s.MemoryLimit = held + room;
					Assert.Throws<ScriptInterruptedException>(() => s.Call(s.Globals["spin"]));
					handling = false;
					Assert.AreEqual("handled not enough memory", s.Call(s.Globals["fine"]).String, registers + " " + room);
					Assert.LessOrEqual(s.MeasureMemory(), held + 20000, registers + " " + room);
				}

				Assert.IsFalse(went);
			}
		}

		// Both for the time limit, which needs no handler. The first call has no limit, and the last starts with a new one.
		[Test]
		public void Interrupt_TheTimeLimitSeesSlowCallsAndHolds()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			int calls = 0, counted = 0;
			s.Globals["slow"] = (System.Action)(() => { calls++; System.Threading.Thread.Sleep(20); });
			s.Globals["count"] = (System.Action)(() => counted++);
			s.Globals["try"] = DynValue.NewCallback((c, a) =>
			{
				try { return a[0].Function.Call(); }
				catch (System.Exception) { return DynValue.Nil; }
			});
			s.DoString("for i = 1, 10 do count() end");
			s.TimeLimitMs = 60;
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("for i = 1, 50 do slow() end"));
			Assert.LessOrEqual(calls, 10);
			counted = 0;
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("try(function() while true do end end) count()"));
			Assert.AreEqual(0, counted);
			s.DoString("count()");
			Assert.AreEqual(1, counted);
		}

		public class SlowObject
		{
			internal System.Func<double> Sleep;
			public double Slow { get { return Sleep(); } set { Sleep(); } }
			public double Wait() { return Sleep(); }
			public int Take(object a, object b) { return 1; }
		}

		// An operation on a long string or a long table takes long too, and between two looks at the handler
		// there are 10,000 instructions: upper() of a megabyte, 3,000 times, ran for seconds after a time limit.
		// Each of these loops must ask the handler long before it has run 10,000 instructions.
		[Test]
		public void Interrupt_CountsTheLengthOfWhatACallGoesOver()
		{
			UserData.RegisterType<SlowObject>();

			string[] chunks =
			{
				"s:upper()", "s:lower()", "s:reverse()", "s:sub(2)", "s:rep(1)", "s:byte(1, 2)", "local x = s .. 'x'", "local x = u[s]", "u[s] = 1",
				"tonumber(n)", "local x = n + 1", "local x = -n", "for i = 1, n do break end", "for i = n, 1, -1 do break end", "('b'):find(s)", "string.format('%s', s)", "string.format('%q', s)", "s:match('^%a*')", "s:find('x', 1, true)",
				"b:match('%b()')", "b:find(('a?'):rep(50000))", "('a'):rep(100):gsub('a', p)", "table.insert(t, 1, 1)", "table.remove(t, 1)", "table.unpack(t, 1, 50000)",
				"select(1, table.unpack(t, 1, 50000))", "local x = { table.unpack(t, 1, 50000) }", "json.serialize(t)", "json.parse(j)", "load(l)", "o:Take(1, s)", "o:Take(s, 1)", "load('return [' .. b)",
				"local u, k = u, s local x = u[k]", "local u, k = u, s if u[k] then end", "local u, k = u, s u[k] = 1", "load(os.date)", "load(os.time)", "dynamic.eval(d)", "dynamic.eval(w)", "collectgarbage()", "pcall(function() error(s) end)",
			};

			foreach (string chunk in chunks)
			{
				Script s = new Script(CoreModules.Preset_Complete);
				bool armed = false;
				s.Options.InterruptHandler = n => armed;
				s.Globals["o"] = new SlowObject();
				s.DoString(@"
					s, n, b, p, u = ('aB'):rep(100000), ('1'):rep(100000), ('('):rep(100000), ('%0'):rep(5000), {}
					t = {} for i = 1, 100000 do t[i] = i end
					j, l, d = json.serialize(t), ('x = 1 '):rep(20000), '1' .. ('+1'):rep(20000)
					one, w = 1, dynamic.prepare('one' .. ('+one'):rep(20000))");
				s.Globals["arm"] = (System.Action)(() => armed = true);

				DynValue loop = s.LoadString("arm() while true do " + chunk + " end");
				ScriptInterruptedException ex = Assert.Throws<ScriptInterruptedException>(() => s.Call(loop), chunk);
				Assert.Less(ex.Instructions, 5000, chunk);

				armed = false;
				Assert.AreEqual(3, s.DoString("return 1 + 2").Number, chunk);
			}
		}

		// A table hashes a string key over its whole length, each time: 20,000 stores under a key of a megabyte
		// took 13.7 s, in 40,018 instructions and so four looks at the handler. Every way to use a long key counts
		// its length as work: a megabyte is more than the 10,000 steps between two looks.
		[Test]
		public void Interrupt_CountsTheLengthOfAStringKey()
		{
			var missed = new List<string>();

			foreach (string use in new[] {
				"t[big] = i", "local x = t[big]", "t[big] = nil", "t[big] = t[big]", "T[BIG] = i", "local x = T[BIG]", "T[big] = i", "t[BIG] = i",
				"up[upbig] = i", "local x = up[upbig]", "rawset(t, big, i)", "local x = rawget(t, big)", "local x = { [i % 2 == 0 and big or other] = i }",
				"next(t, big)", "local x = t[big] or i", "if t[big] then end", "t[big], t[i] = i, i", "t[big] = t",
				"setmetatable(t, nil)[big] = i", "local x = #t + (t[big] or 0)", "m[big] = i", "local x = m[big]",
				"for k, v in next, t, big do break end", "for k, v in pairs(long) do next(long) end",
			})
			{
				Script s = new Script(CoreModules.Preset_Complete);
				int looks = 0;
				s.Options.InterruptHandler = n => { looks++; return false; };
				s.Globals["BIG"] = new string('k', 1 << 20);
				s.Globals["OTHER"] = new string('o', 1 << 20);
				s.DoString(@"
					T = { [BIG] = 1 }
					local up, upbig = { [BIG] = 1 }, BIG
					function run()
						local t, big, other = { [BIG] = 1 }, BIG, OTHER
						local m = setmetatable({}, { __index = function() end, __newindex = function() end })
						local long = { [BIG] = 1, [OTHER] = 2, x = 3 }
						for i = 1, 25 do " + use + @" end
					end");
				looks = 0;
				s.Call(s.Globals.Get("run"));

				// The constructor hashes every other key: it remembers the first one. The loop with pairs hashes a
				// key only because the call of next in its body moved the place that the thread remembers; alone it
				// finds each key where it left it.
				if (looks < (use.Contains("other") ? 12 : 25))
					missed.Add(use + ": " + looks);
			}

			Assert.AreEqual(0, missed.Count, string.Join("; ", missed.ToArray()));
		}

		// Each caught error counts 1,000 steps and the calls it keeps, at most 201, so ten of them bring the next look.
		[Test]
		public void Interrupt_CountsTheStackTracesOfCaughtErrors()
		{
			Script s = new Script();
			bool armed = false;
			s.Options.InterruptHandler = n => armed;
			s.Globals["arm"] = (System.Action)(() => armed = true);

			Assert.Throws<ScriptInterruptedException>(() => s.DoString(@"
				local function deep(n)
					if n > 0 then return (deep(n - 1)) end
					arm()
					errors = 0
					while true do errors = errors + 1 pcall(function() return nil + 1 end) end
				end
				deep(20000)"));

			Assert.Less(s.Globals.Get("errors").Number, 11);
		}

		// A traceback has 21 lines at most, but it walks the whole stack.
		[Test]
		public void Interrupt_CountsTheLevelsATracebackPasses()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			bool armed = false;
			s.Options.InterruptHandler = n => armed;
			s.Globals["arm"] = (System.Action)(() => armed = true);

			Assert.Throws<ScriptInterruptedException>(() => s.DoString(@"
				local function deep(n)
					if n > 0 then return (deep(n - 1)) end
					arm()
					traces = 0
					while true do traces = traces + 1 debug.traceback() end
				end
				deep(20000)"));

			Assert.Less(s.Globals.Get("traces").Number, 5);
		}

		// An exception takes as long as a thousand instructions, more on Mono near the end of a small stack: a
		// recursion that catches one at every level ran for minutes between two calls of the handler.
		[Test]
		public void Interrupt_CountsCaughtErrors()
		{
			foreach (string call in new[] { "pcall(error, 'x')", "pcall(function() error('x') end)" })
			{
				Script s = new Script();
				int calls = 0;
				s.Options.InterruptHandler = n => { calls++; return false; };
				s.DoString("for i = 1, 1000 do " + call + " end");
				Assert.Greater(calls, 89, call);
			}
		}

		// Two tables per level, 60 levels: 2^60 values from 61 tables.
		[Test]
		public void Interrupt_StopsJsonOfATableThatHoldsItselfTwice()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			int calls = 0;
			s.Options.InterruptHandler = n => ++calls >= 3;
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("local t = { 1 } for i = 1, 60 do t = { t, t } end return json.serialize(t)"));
		}

		// A chunk that the host compiles while no script runs is not part of the last call.
		[Test]
		public void Interrupt_DoesNotStopAHostThatCompiles()
		{
			Script s = WithBudget(Budget);
			AssertInterrupted(s, "while true do end");

			DynValue f = s.LoadString(string.Concat(System.Linq.Enumerable.Repeat("x = 1 ", 20000)) + "return x");
			Assert.AreEqual(1, s.Call(f).Number);
		}

		// table.sort once dropped an interruption raised inside a Lua comparator (List.Sort wrapped it), so the
		// script went on with a half-sorted table.
		[Test]
		public void Interrupt_StopsSortComparators()
		{
			Script s = WithBudget(Budget);
			s.Globals["reached"] = false;

			AssertInterrupted(s, @"
				local t = {} for i = 1, 1000 do t[i] = i end
				table.sort(t, function(a, b) for i = 1, 100 do end return a > b end)
				reached = true");

			Assert.IsFalse(s.Globals.Get("reached").Boolean);
		}

		[Test]
		public void Interrupt_NoHandlerNoEffect()
		{
			Script s = new Script();
			Assert.AreEqual(2584, s.DoString("local function fib(n) if n < 2 then return n end return fib(n - 1) + fib(n - 2) end return fib(18)").Number);
		}

		// Both built their text one character or name at a time: about 20 seconds for each.
		[Test]
		public void Load_LongBracketsAndLongNamesTakeLinearTime()
		{
			string equals = new string('=', 1000000);
			string names = string.Concat(System.Linq.Enumerable.Repeat(".a", 200000));
			var clock = System.Diagnostics.Stopwatch.StartNew();

			Assert.AreEqual("x", new Script().DoString("return [" + equals + "[x]" + equals + "]").String);
			new Script().LoadString("function a" + names + "() end");

			Assert.Less(clock.Elapsed.TotalSeconds, 5.0);
		}

		// A comparison goes over both strings, and next over the places of keys that are gone: one instruction each.
		[Test]
		public void Interrupt_CountsComparisonsAndNextOverRemovedKeys()
		{
			foreach (string code in new[]
			{
				"for i = 1, 1000 do local x = a == b end",
				"for i = 1, 1000 do if a ~= b then break end end",
				"for i = 1, 1000 do local x = a < b end",
				"for i = 1, 1000 do if a >= b then x = i end end",
				"for i = 1, 100 do table.sort({ a, b, a, b }) end",
				"for i = 1, 1000 do local x = next(t) end",
				"for i = 1, 1000 do for k in pairs(t) do break end end",
				"for i = 1, 1000 do for k, v, w in pairs(t) do break end end",
				"for i = 1, 1000 do for k in next, t do break end end",
			})
			{
				Script s = new Script();
				int calls = 0;
				s.DoString("a = ('x'):rep(160000) .. '1' b = ('x'):rep(160000) .. '1' t = {} for i = 1, 10000 do t['k' .. i] = 1 end for i = 1, 9999 do t['k' .. i] = nil end");
				s.Options.InterruptHandler = n => { calls++; return false; };
				s.DoString(code);
				Assert.Greater(calls, 300, code);
			}
		}

		// The keys 1 to n of a table that got a field first are one run in its order. A look for the next value goes
		// over all of them, also when it finds none. Luau's loop gives 1 before the field and then looks at the run.
		[Test]
		public void Interrupt_CountsRemovedKeysOfARun()
		{
			foreach (string code in new[]
			{
				"for i = 1, 1000 do local x = next(t, 1) end",
				"for i = 1, 1000 do for k in pairs(t) do end end",
				"for i = 1, 1000 do for k in t do end end",
				"t[9999] = 1 for i = 1, 1000 do local x = next(t, 1) end",
				"t[9999] = 1 for i = 1, 1000 do for k in t do end end",
			})
			{
				Script s = new Script();
				s.Options.LuauFeatures = LuauFeatures.GeneralizedIteration;
				int calls = 0;
				s.DoString("t = { x = 1 } for i = 1, 10000 do t[i] = 1 end for i = 2, 10000 do t[i] = nil end");
				s.Options.InterruptHandler = n => { calls++; return false; };
				s.DoString(code);
				Assert.Greater(calls, 300, code);
			}
		}

		// The same work in the fused instructions: a comparison of locals or with a constant in a condition, and the
		// step of a loop over pairs. The handler stops it after few instructions, and the error is at its line.
		[Test]
		public void Interrupt_InAComparisonOrAStepOfALoopIsAtItsLine()
		{
			foreach (string line in new[]
			{
				"if a == b then n = 0 end",
				"if a ~= '" + new string('x', 160000) + "2' then n = n end",
				"for k in pairs(t) do n = n end",
				"for k, v in next, t do n = v end",
			})
			{
				Script s = new Script();
				s.DoString("a = ('x'):rep(160000) .. '1' b = ('x'):rep(160000) .. '1' t = {} for i = 1, 10000 do t['k' .. i] = 1 end for i = 1, 9999 do t['k' .. i] = nil end");
				s.Options.InterruptHandler = n => true;

				string code = "local a, b, t = a, b, t\nlocal n = 0\nwhile true do\nn = n + 1\n" + line + "\nend";
				ScriptInterruptedException ex = Assert.Throws<ScriptInterruptedException>(() => s.DoString(code), line.Substring(0, 12));
				Assert.Less(ex.Instructions, 100, line.Substring(0, 12));
				Assert.AreEqual(5, ex.CallStack[0].Location.FromLine, line.Substring(0, 12));
			}
		}

		// The pass that fuses instructions looks ahead: along a condition and along a list of variables. It must not
		// go to the end of a long one from each of its parts (see Load_ManyUpvalues too).
		[Test]
		public void Load_ALongCondition()
		{
			var code = new System.Text.StringBuilder("local a = false if a");

			for (int i = 0; i < 40000; i++)
				code.Append(" and a");

			code.Append(" then return 1 end return 2");
			var clock = System.Diagnostics.Stopwatch.StartNew();
			Assert.AreEqual(2, new Script().DoString(code.ToString()).Number);
			Assert.Less(clock.Elapsed.TotalSeconds, 5.0);
		}

		// A handler that calls Lua can move the value stack: the results a call is about to give were then lost.
		[Test]
		public void Interrupt_AHandlerThatCallsLuaKeepsTheResultsOfACall()
		{
			foreach (string call in new[] { "(select(2, ...))", "(table.unpack(values))", "(f(...))", "second(pcall(g, ...))", "(select(2, pcall(h, ...)))", "p(...)" })
			foreach (long limit in new[] { 0L, 16L << 20 })
			{
				Script s = new Script();
				int depth = 1;
				bool inside = false;
				DynValue deep = s.DoString("local function deep(n) if n > 0 then return 1 + deep(n - 1) end return 0 end return deep");
				s.MemoryLimit = limit;
				s.Options.InterruptHandler = executed =>
				{
					// Deeper every time, so many of these calls make the stack grow.
					if (!inside && depth < 5000)
					{
						inside = true;
						s.Call(deep, depth += 50);
						inside = false;
					}

					return false;
				};

				DynValue wrong = s.DoString(@"
					local function second(a, b) return b end
					local function f(a, ...) return a, ... end
					local function g(a, ...) return a, ... end
					local function h(...) return ... end
					local function p(...) global = pcall(g, ...) return global == true and 7 end
					local function count(...)
						local wrong = 0
						for i = 1, 40000 do if " + call + @" ~= 7 then wrong = wrong + 1 end end
						return wrong
					end
					values = {} for i = 1, 70 do values[i] = 7 end
					return count(table.unpack(values))");
				Assert.AreEqual(0, wrong.Number, call);
				Assert.Greater(depth, 1000, call);
			}
		}

		// The handler's call made the stack grow, so the stack moved, and the instruction that it had interrupted wrote its
		// result into the old array: big + 1 gave big.
		[Test]
		public void Interrupt_AHandlerThatCallsLuaKeepsTheInstructionItInterrupts()
		{
			string[] programs =
			{
				"return big + 1", "return 1 - big", "return big * big", "return big / 2", "return big % 3", "return big ^ 2", "return -big",
				"local r = big + 1 return r", "local r = 1 - big return r", "return (big + 1) + (big + 2)", "return big < big2",
				"return big == big2", "local a, b = big, big2 return a == b", "local a, b = big, big2 if a == b then return 1 end", "return big .. ''",
				"local n = 0 for i = 1, big do n = n + 1 if n > 50 then break end end return n",
				"local n = 0 for i = big, 1, -1 do n = n + 1 if n > 50 then break end end return n",
				"local n = 0 for i = 1, 30, big do n = n + 1 end return n",
				"local t, k = T, key local v = t[k] return v", "local t, k = T, key return t[k]", "local t, k = T, key return t[k] + 1",
				"local t, k = T, key return pcall(math.max, t[k], t[k], t[1])", "return T[key]", "local k = key return T[k]",
				"local t, k = T, key if t[k] == 5 then return 1 end", "local t, k = T, key t[k] = 6 local v = t[k] t[k] = 5 return v",
				"local t, k = {}, key t[k] = 6 return t[k]", "return ({ [key] = 7 })[key]", "return rawget(T, key)", "return rawequal(big, big2)",
				"local n = 0 for k, v in pairs(sparse) do n = n + (v or -1000000) end return n",
				"local n = 0 for k, v in next, sparse do n = n + (v or -1000000) end return n",
				"local k, v = next(sparse) return v", "local n, k, v = 0, next(sparse) while k do n = n + v k, v = next(sparse, k) end return n",
				"return #big:sub(1)", "return #big:upper()", "return #big:rep(2)", "return tonumber(big)", "return math.max(big + 0, 3)",
				"local x = 1 local function set(v) x = v end onhandler = function() set(2) end local r = big + 1 onhandler = nil return r, x",
			};

			foreach (int depth in new[] { 5, 200, 3000 })
			foreach (long limit in new[] { 0L, 256L << 20 })
			foreach (string program in programs)
			{
				string expected = null;

				foreach (string handler in new[] { "none", "calls", "loads" })
				{
					if (handler == "loads" && (depth != 200 || limit != 0))
						continue; // takes long

					Script s = new Script();
					bool inside = false;
					int handled = 0;
					s.DoString(@"
						function grow(n) if onhandler then onhandler() end if n == 0 then return 0 end return 1 + grow(n - 1) end
						big = '10' .. (' '):rep(200000) big2 = '10' .. (' '):rep(200000) key = ('k'):rep(200000)
						T = { 1, [key] = 5 }" + (program.Contains("sparse") ? @"
						sparse = {} for i = 1, 60000 do sparse[i] = i end for i = 1, 60000 do if i % 20000 ~= 0 then sparse[i] = nil end end" : ""));
					DynValue grow = s.Globals.Get("grow");
					s.MemoryLimit = limit;
					s.Options.InterruptHandler = executed =>
					{
						if (inside)
							return false;

						inside = true;
						handled++;

						if (handler != "none")
							s.Call(grow, depth);

						// The code of the chunk that runs must be the same afterwards, whatever these leave behind.
						if (handler == "loads")
							for (int i = 0; i < 40; i++)
								Assert.AreEqual(i + 1, s.DoString("local v = " + i + " local t = setmetatable({}, { __add = function(_, n) return n + v end }) return t + 1").Number);
						else if (handler == "none" && s.Globals.Get("onhandler").Type == DataType.Function)
							s.Call(s.Globals.Get("onhandler"));

						inside = false;
						return false;
					};

					// A coroutine begins with a small stack.
					string result = s.DoString("local t = table.pack(coroutine.wrap(function() " + program
						+ " end)()) for i = 1, t.n do t[i] = tostring(t[i]) end return table.concat(t, ' ')").String;

					if (handler == "none")
						expected = result;
					else
						Assert.AreEqual(expected, result, program + ", " + depth + ", " + handler);

					Assert.Greater(handled, 0, program);
				}
			}
		}

		// Each name was looked for in the list of the names before it: 2 seconds for 20,000.
		[Test]
		public void Load_ManyUpvalues()
		{
			var code = new System.Text.StringBuilder("local ");

			for (int i = 0; i < 60000; i++)
				code.Append(i > 0 ? ",a" : "a").Append(i);

			code.Append(" = 1 return function() return a0");

			for (int i = 1; i < 60000; i++)
				code.Append(",a").Append(i);

			code.Append(" end");
			var clock = System.Diagnostics.Stopwatch.StartNew();
			new Script().LoadString(code.ToString());
			Assert.Less(clock.Elapsed.TotalSeconds, 5.0);
		}

		// A host that sets a limit compares the count: a stale one lets a script that alternates library calls and
		// loops run past it.
		[Test]
		public void Interrupt_ALibraryCallReportsTheInstructionsRunSoFar()
		{
			Script s = new Script();
			var seen = new List<long>();
			s.Options.InterruptHandler = n => { seen.Add(n); return false; };
			s.Globals["s"] = new string('a', 1000000);
			s.DoString("local x for i = 1, 3000 do x = i end x = s:upper() for i = 1, 3000 do x = i end x = s:upper()");

			for (int i = 1; i < seen.Count; i++)
				Assert.IsTrue(seen[i] >= seen[i - 1], "the count goes back");

			Assert.Greater(seen[0], 3000);
			Assert.Greater(seen[seen.Count - 1], seen[0] + 3000);
		}

		// A call copies its arguments and a return its results: 50,000 values are no single step.
		[Test]
		public void Interrupt_CountsTheValuesACallPassesAndGetsBack()
		{
			foreach (string call in new[] { "none(...)", "pcall(none, ...)", "none(back())", "pcall(back)", "coroutine.wrap(none)(...)" })
			{
				Script s = new Script();
				bool armed = false;
				var values = new DynValue[50000];

				for (int i = 0; i < values.Length; i++)
					values[i] = DynValue.NewNumber(i);

				DynValue tuple = DynValue.NewTuple(values);
				s.Options.InterruptHandler = n => armed;
				s.Globals["arm"] = (System.Action)(() => armed = true);
				s.Globals["ready"] = DynValue.NewCallback((ctx, args) => tuple);
				DynValue run = s.DoString(@"
					local function none() end
					local function back() return ready() end
					return function(...)
						arm()
						while true do " + call + @" end
					end");

				ScriptInterruptedException ex = Assert.Throws<ScriptInterruptedException>(() => s.Call(run, values), call);
				Assert.Less(ex.Instructions, 5000, call);
			}
		}

		// Everything that copies a list of any length counts its values, in both engines. A constructor like that of z once made a
		// function stack code, which a script could choose; a time limit that comes late anywhere is one that it can get past.
		[Test]
		public void Interrupt_CountsTheValuesThatAreNoArguments()
		{
			string[] forms =
			{
				"local t = { ... }", "local t = { x = 1, 1, ... }", "local t = { ready() }", "local t = { select(2, ...) }", "local t = { pcall(ready) }",
				"local t = { t = { ... } }", "local v = object[...]", "local v = object[ready()]", "local v = math.max(...)", "local v = indexed[ready()]", "local t = { back(...) }",
			};
			// '...' of a named list is read out of its table, and the script sets its length.
			string[] forms55 = { "local v = named()", "named()", "local v = many(...)" };
			// A Lua 5.5 script takes one value there and copies no list.
			string[] forms52 = { "local t = { ..., x = none() }", "local t = { ready(), x = none() }" };

			UserData.RegisterType<ManyIndexes>();

			foreach (bool registers in new[] { true, false })
				foreach (string line in new[] { "", "local z = { none(), x = none() } " })
					foreach (string form in forms.Concat(Script.DefaultOptions.LanguageVersion == LuaVersion.Lua55 ? forms55 : forms52))
					{
						Script s = new Script(CoreModules.Preset_Complete);
						bool armed = false;
						var values = new DynValue[50000];

						for (int i = 0; i < values.Length; i++)
							values[i] = DynValue.NewNumber(i);

						DynValue tuple = DynValue.NewTuple(values);
						s.Options.RegisterVm = registers;
						s.Options.InterruptHandler = n => armed;
						s.Globals["arm"] = (System.Action)(() => armed = true);
						s.Globals["ready"] = DynValue.NewCallback((ctx, args) => tuple);
						s.Globals["object"] = new ManyIndexes();
						s.DoString("indexed = setmetatable({}, { __index = function() end })");
						DynValue run = s.DoString("local function none() end local function back(...) return ... end "
							+ (forms55.Contains(form) ? "local function named(...list) list.n = 50000 " + line + "local v = ... return v end local function many(...list) return list end " : "")
							+ "return function(...) " + line + "arm() while true do " + form + " end end");

						string what = form + (registers ? " in register code" : " in stack code") + (line == "" ? "" : ", after a constructor");
						ScriptInterruptedException ex = Assert.Throws<ScriptInterruptedException>(() => s.Call(run, values), what);
						Assert.Less(ex.Instructions, 5000, what);
					}
		}

		public class ManyIndexes
		{
			public int this[params int[] indexes] { get { return indexes.Length; } }
		}

		// %b looks for its closing character up to the end of the text, and does so again from every character: one call
		// over 20,000 characters is 200 million steps.
		[Test]
		public void Interrupt_CountsTheTextThatABalancedMatchGoesOver()
		{
			Script s = new Script();
			int calls = 0;
			s.Options.InterruptHandler = n => { calls++; return false; };
			s.Globals["s"] = new string('(', 20000);
			Assert.IsTrue(s.DoString("return s:match('%b()')").IsNil());
			Assert.Greater(calls, 500);
		}

		// An error takes longer to leave many levels of C# calls than ten thousand instructions take to run.
		[Test]
		public void Interrupt_ErrorsThatLeaveManyLevelsAreWork()
		{
			foreach (string code in new[] {
				"load('return ' .. ('('):rep(300))",
				"load(('do '):rep(300))",
				"load('x x')",
				"pcall(dynamic.eval, ('('):rep(300))",
				"local function f() return (('x'):gsub('x', f)) end pcall(f)",
				"local function f() return coroutine.wrap(f)() end pcall(f)",
			})
			{
				Script s = new Script(CoreModules.Preset_Complete);
				int calls = 0;
				s.Options.InterruptHandler = n => { calls++; return false; };
				s.DoString("for i = 1, 40 do " + code + " end");
				// one instruction of each turn counts for the time of the error
				Assert.GreaterOrEqual(calls, code.Contains("x x") ? 4 : 35, code);
			}
		}

		// Each went over a million characters or values in one step.
		[Test]
		public void Interrupt_EmptyMatchesJsonTextAndUnpackAreWork()
		{
			foreach (string code in new[] {
				"s:gsub('', '')",
				"s:gsub('', { a = 1 })",
				"json.serialize({ s })",
				"json.serialize({ [s] = 1 })",
				"pcall(table.unpack, { x = 1 }, 1, 900000)",
				"pcall(table.unpack, { s, s }, 1, 900000)",
			})
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.DoString("s = ('\\1'):rep(1000000)");
				int calls = 0;
				s.Options.InterruptHandler = n => { calls++; return false; };
				s.DoString(code);
				Assert.GreaterOrEqual(calls, 10, code);
			}
		}

		// Only the numbered part of a table counted, and before its values: 200,000 fractions were 0.15 s without a look.
		[Test]
		public void Interrupt_JsonAsksBetweenValues()
		{
			foreach (string value in new[] { "t[i] = i / 7", "t['k' .. i] = i", "t[i * 3] = true", "t['k' .. i] = print", "t[i] = {}", "t[i] = ('x'):rep(100)" })
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.DoString("t = {} for i = 1, 100000 do " + value + " end");
				DynValue run = s.LoadString("json.serialize(t)");
				int calls = 0;
				s.Options.InterruptHandler = n => { calls++; return false; };
				s.Call(run);
				Assert.GreaterOrEqual(calls, 8, value);

				// stops in the middle, not before the values
				calls = 0;
				s.Options.InterruptHandler = n => ++calls == 6;
				Assert.Throws<ScriptInterruptedException>(() => s.Call(run), value);
			}
		}

		[Test]
		public void Interrupt_JsonTextIsTheSameInPieces()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			DynValue r = s.DoString(@"
				local all = {} for i = 0, 300 do all[#all + 1] = string.char(i % 256) end all = table.concat(all)
				local long = all:rep(200)
				return json.parse(json.serialize({ long }))[1] == long, json.serialize({ '\1\31 /\\""\8\9\10\12\13\127e' })");
			Assert.IsTrue(r.Tuple[0].Boolean);
			Assert.AreEqual("[\"\\u0001\\u001f \\/\\\\\\\"\\b\\t\\n\\f\\r\u007fe\"]", r.Tuple[1].String);
		}

		// The matcher is kept for the next match on the thread, in any Script. It kept the steps it had not reported.
		[Test]
		public void Interrupt_StepsOfAMatchStayWithTheirScript()
		{
			List<int> alone = HandlerCallsWhileMatching(0);
			Assert.Greater(alone.Count, 20);

			foreach (int before in new[] { 100, 500, 900 })
				CollectionAssert.AreEqual(alone, HandlerCallsWhileMatching(before), "after " + before);
		}

		static List<int> HandlerCallsWhileMatching(int lengthInAnotherScript)
		{
			new Script().DoString("return ('" + new string('a', lengthInAnotherScript) + "'):find('a-b')");

			Script s = new Script();
			List<int> calls = new List<int>();
			int round = 0;
			s.Globals["round"] = (System.Action<int>)(n => round = n);
			var counts = new HashSet<long> { 1 };
			// Not when it gets a count again: that is a question by the clock, on a machine that was busy.
			s.Options.InterruptHandler = n => { if (counts.Add(n)) calls.Add(round); return false; };
			s.DoString("local t = ('a'):rep(50) for i = 1, 3000 do round(i) t:find('a-b') end");
			return calls;
		}

		// Each call that the stop refuses leaves nothing: neither a level of C# calls nor work for the next call of the host.
		[Test]
		public void Interrupt_AStopLeavesNothingForTheNextCall()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			var asked = new System.Collections.Generic.List<long>();
			bool stop = false;
			s.Options.InterruptHandler = n => { asked.Add(n); return stop; };
			s.DoString("function spin() while true do end end function work() for i = 1, 30000 do end end function deep(n) if n > 0 then return (nest(n - 1)) end return 0 end");
			s.Globals["nest"] = DynValue.NewCallback((c, a) => c.Call(s.Globals.Get("deep"), a[0]));
			s.Globals["try"] = DynValue.NewCallback((c, a) =>
			{
				for (int i = 0; i < 1000; i++)
					try { s.Call(s.Globals.Get("spin")); } catch (ScriptInterruptedException) { }

				return DynValue.Nil;
			});

			s.Call(s.Globals.Get("work"));
			string before = string.Join(" ", asked);
			stop = true;
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("try()"));
			stop = false;
			asked.Clear();
			s.Call(s.Globals.Get("work"));
			Assert.AreEqual(before, string.Join(" ", asked));
			Assert.AreEqual(0, s.DoString("return deep(50)").Number);
		}

		// A stop inside C# code that catches it, then the clean-up of the host: it can use the library to its end.
		[Test]
		public void Interrupt_TheCloseFunctionsOfTheHostRunToTheirEnd()
		{
			Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			int closed = 0;
			bool stop = false;
			s.Options.InterruptHandler = n => stop;
			DynValue text = s.DoString("return ('x'):rep(1e5)");
			DynValue rep = s.Globals.Get("string").Table.Get("rep");
			s.Globals["guard"] = DynValue.NewCallback((c, a) =>
			{
				Assert.AreEqual(1000000, c.Call(rep, text, DynValue.NewNumber(10)).String.Length);
				closed++;
				return DynValue.Nil;
			});
			DynValue run = s.LoadString("local a <close> = setmetatable({}, { __close = guard }) local b <close> = a while true do end");
			stop = true;
			Assert.Throws<ScriptInterruptedException>(() => s.Call(run));
			Assert.AreEqual(2, closed);
		}

		// The handler is asked early after 10 ms in C# functions. The time that the host takes between two calls is not in them.
		[Test]
		public void Interrupt_TheTimeBetweenTwoCallsIsNotTheScripts()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			int asked = 0;
			s.Options.InterruptHandler = n => { asked++; return false; };
			s.Globals["quick"] = (System.Action)(() => { });
			DynValue run = s.DoString("return function() for i = 1, 5 do quick() end end");
			asked = 0;

			for (int i = 0; i < 10; i++)
			{
				System.Threading.Thread.Sleep(30);
				s.Call(run);
			}

			Assert.Less(asked, 5); // a busy machine can take 10 ms in one
		}
	}
}
