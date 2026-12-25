using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using MoonSharp.Interpreter.Debugging;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Each chunk has its own code, held by its functions and the frames that run them. The text of a chunk goes with
	/// its code, so <see cref="SourceCode.Code"/> shows whether the collector has freed a chunk.
	/// </summary>
	[TestFixture]
	[EveryLuaVersion]
	public class ChunkCodeTests
	{
		static bool Lua55 { get { return Script.DefaultOptions.LanguageVersion == LuaVersion.Lua55; } }

		static SourceCode Named(Script s, string name)
		{
			return Enumerable.Range(0, s.SourceCodeCount).Select(s.GetSourceCode).Last(c => c.Name == name);
		}

		// On a thread of its own, which has ended: Mono looks at every word of a stack, also at what a call has left there.
		internal static void OnAnotherThread(Action action)
		{
			Exception error = null;
			Thread thread = new Thread(() =>
			{
				try { action(); }
				catch (Exception ex) { error = ex; }
			});
			thread.Start();
			thread.Join();
			Assert.IsNull(error, error == null ? "" : error.ToString());
		}

		struct Words { public decimal A, B, C, D, E, F, G, H; }

		// This thread has not ended. What its calls have left below here is overwritten, about 100 KB.
		[MethodImpl(MethodImplOptions.NoInlining)]
		static decimal OverwriteTheStack(int depth, Words words)
		{
			words.A += depth;
			return depth == 0 ? words.A : OverwriteTheStack(depth - 1, words) + words.H;
		}

		static bool IsFreed(SourceCode source)
		{
			for (int i = 0; i < 20 && source.Code != ""; i++)
			{
				OverwriteTheStack(400, new Words());
				OnAnotherThread(() => GC.KeepAlive(new byte[100000]));
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			return source.Code == "";
		}

		static void AssertFreed(string what, Action<Script> run)
		{
			Script s = new Script(CoreModules.Preset_Complete);
			OnAnotherThread(() => run(s));
			s.MeasureMemory(); // forgets the chunk that ran last
			Assert.IsTrue(IsFreed(Named(s, "x")), what);
			Assert.AreEqual(3, s.DoString("return 1 + 2").Number);
		}

		static void AssertHeld(string what, Action<Script> run, string use, double expected)
		{
			Script s = new Script(CoreModules.Preset_Complete);
			OnAnotherThread(() => run(s));
			Assert.IsFalse(IsFreed(Named(s, "x")), what);
			Assert.AreEqual(expected, s.DoString(use).Number, what);
		}

		[Test]
		public void Chunk_IsFreedWithItsLastFunction()
		{
			AssertFreed("never run", s => s.LoadString("return 1", null, "x"));
			AssertFreed("run", s => s.DoString("local t = {} for i = 1, 10 do t[i] = function() return i end end return #t", null, "x"));
			AssertFreed("a dump", s =>
			{
				var dump = new MemoryStream();
				Script other = new Script();
				other.Dump(other.LoadString("return 1"), dump);
				dump.Position = 0;
				s.Call(s.LoadStream(dump, null, "x"));
			});
			AssertFreed("an error for the host", s => Assert.Throws<ScriptRuntimeException>(() => s.DoString("local function f() error('e') end f()", null, "x")));
			AssertFreed("an error for pcall", s => s.DoString("pcall(load(\"local t = nil; return t.x\", 'x'))"));
			AssertFreed("a coroutine that ended", s => s.DoString("co = coroutine.create(load(\"coroutine.yield(1) return 2\", 'x')) coroutine.resume(co) coroutine.resume(co)"));
			AssertFreed("a suspended coroutine that is gone", s => s.DoString(
				// The Script knows the last C# function called at a depth, here the coroutine, until it calls the next one.
				"coroutine.wrap(load(\"coroutine.yield(1) return 2\", 'x'))() string.upper('a')"));
			AssertFreed("a global that was replaced", s =>
			{
				s.DoString("function f() return 1 end", null, "x");
				s.DoString("f() f = nil");
			});
			AssertFreed("called by the host", s => s.LoadString("return ...", null, "x").Function.Call(1, 2));
			AssertFreed("a function called with more values", s => s.LoadString("local a, b = ... return b, a, ...", null, "x").Function.Call(1, 2));
			AssertFreed("a debugger that has left", s =>
			{
				s.AttachDebugger(new NoDebugger());
				s.DoString("return 1", null, "x");
				s.DetachDebugger();
				s.DoString("return 1"); // detaching leaves the texts to the next load: it can come from another thread
			});
		}

		// The Script knows the chunk that ran last, until it runs or loads another one.
		[Test]
		public void Chunk_OnlyTheLastOneStaysUntilTheNextRunsOrLoads()
		{
			foreach (string next in new[] { "call", "typed call", "load" })
			{
				Script s = new Script(CoreModules.Preset_Complete);
				DynValue other = s.DoString("return function() return 1 end", null, "other");
				OnAnotherThread(() => s.DoString("return 1", null, "x"));
				OnAnotherThread(() =>
				{
					if (next == "call") s.Call(other, new DynValue[0]);
					else if (next == "typed call") other.Function.Call<double>();
					else s.LoadString("return 2");
				});
				Assert.IsTrue(IsFreed(Named(s, "x")), next);
				GC.KeepAlive(other);
			}
		}

		[Test]
		public void Chunk_IsHeldByWhatCanRunIt()
		{
			AssertHeld("a function", s => s.DoString("function f() return 7 end", null, "x"), "return f()", 7);
			AssertHeld("an inner function", s => s.DoString("f = (function() return function() return 7 end end)()", null, "x"), "return f()", 7);
			AssertHeld("a suspended coroutine", s => s.DoString("co = coroutine.wrap(load(\"local a = 1 coroutine.yield() return a + 6\", 'x')) co()"), "return co()", 7);
			AssertHeld("a metamethod", s => s.DoString("t = setmetatable({}, load(\"return { __index = function() return 7 end }\", 'x')())"), "return t.x", 7);
			AssertHeld("a delegate", s =>
			{
				Func<string> call = s.DoString("return function() return '7' end", null, "x").Function.ToDelegate<Func<string>>();
				s.Globals["call"] = (Func<string>)(() => call());
			}, "return call() + 0", 7);
		}

		[Test]
		public void Chunk_RunsOnAfterItsLastReferenceIsGone()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			// Loads and collects, so that other code could take the place of what was freed.
			s.Globals["collect"] = (Action)(() =>
			{
				for (int i = 0; i < 50; i++) s.LoadString("return " + i);
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
			});

			Assert.AreEqual("55", s.DoString(@"
				f = load([[ local n = ... f = nil collect() local sum = 0
					for i = 1, n do sum = sum + i if i % 5 == 0 then collect() end end return sum .. '' ]])
				return f(10)").String);
			Assert.AreEqual("1 2 3", s.DoString(@"
				local co = coroutine.wrap(load([[ for i = 1, 3 do collect() coroutine.yield(i) end ]]))
				local a = co() collect() local b = co() collect() return a .. ' ' .. b .. ' ' .. co()").String);
			Assert.AreEqual(Lua55 ? "gone:1: attempt to index a nil value (local 't')" : "gone:1: attempt to index local 't' (a nil value)", Position(s.DoString("return select(2, pcall(load([[ collect() local t collect() return t.x ]], 'gone')))").String));
		}

		static string Position(string message)
		{
			// gone:(1,24-34): attempt.. as gone:1: attempt..
			return System.Text.RegularExpressions.Regex.Replace(message, @"\((\d+),[\d-]+\)", "$1");
		}

		[Test]
		public void Chunk_AHandlerLoadsWhileAnotherChunkIsChecked()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			int loaded = 0;
			bool inside = false;
			s.Options.InterruptHandler = executed =>
			{
				if (!inside)
				{
					inside = true;
					Assert.AreEqual(5, s.DoString("return 5").Number);
					loaded++;
					inside = false;
				}
				return false;
			};

			// The handler is called while a script runs.
			s.Globals["check"] = (Action)(() => s.CheckString("local n = 0 " + string.Concat(Enumerable.Repeat("n = n + 1 ", 20000))));
			s.DoString("check()");
			Assert.Greater(loaded, 1);
			s.Options.InterruptHandler = null;
			Assert.AreEqual(5, s.DoString("return 5").Number);
		}

		const string LongText = "('x'):rep(100000) .. i"; // 200 KB
		static readonly string[] s_LongParts =
		{
			"load(" + LongText + " .. ' = 1')", "load('local ' .. " + LongText + ")", "load('return a.' .. " + LongText + ")",
			"load('return \"' .. " + LongText + " .. '\"')", "load('= ' .. " + LongText + ")", "load(string.dump(load('return \"' .. " + LongText + " .. '\"')))",
		};

		[Test]
		public void Chunk_GivesItsNamesAndConstantsBackToTheMemoryLimit()
		{
			foreach (string load in s_LongParts)
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.MemoryLimit = 8 << 20;
				s.DoString("collectgarbage()");
				long before = s.MeasureMemory();
				Assert.AreEqual(300, s.DoString("local n = 0 for i = 1, 300 do local f = " + load + " n = n + 1 end return n").Number, load); // 60 MB
				Assert.Less(s.MeasureMemory() - before, 100000, load);
			}
		}

		// Nothing measures a Script without a limit. Its names are looked through when they are twice what they were for the
		// chunks that the collector had left the last time, so the collector has to come by.
		[Test]
		public void Chunk_LeavesNoNamesInAScriptWithoutALimit()
		{
			foreach (string load in s_LongParts)
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.Globals["collect"] = (Action)GC.Collect;
				long before = GC.GetTotalMemory(true);
				OnAnotherThread(() => s.DoString("for i = 1, 300 do local f = " + load + " if i % 20 == 0 then collect() end end"));
				OnAnotherThread(() => s.DoString("return 1"));
				Assert.Less(GC.GetTotalMemory(true) - before, 20000000, load);
				GC.KeepAlive(s);
			}
		}

		// Chunks that stay share the string of a name, which makes the access to a field of another chunk's table fast.
		[Test]
		public void Chunk_SharesItsNamesWithLaterOnes()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.DoString("function keep() return shared_name, _ENV.other end shared_name = 1");

			for (int i = 0; i < 3; i++)
			{
				s.DoString("t = {} t.shared_name = 1");
				string first = s.Globals.Keys.Single(k => k.String == "shared_name").String;
				Assert.AreSame(first, s.Globals.Get("t").Table.Keys.Single().String, "round " + i);
				Assert.Greater(s.MeasureMemory(), 0); // forgets the names that no chunk uses
				s.DoString("for i = 1, 3000 do load('name_' .. i .. ' = 1') end"); // so does a table that is full
			}
		}

		// The interrupt handler loads and measures while a chunk with names of its own is read.
		[Test]
		public void Chunk_KeepsItsNamesWhenAHandlerLoadsAndMeasures()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			bool inside = false;
			int calls = 0;
			s.Options.InterruptHandler = executed =>
			{
				if (!inside)
				{
					inside = true;
					Assert.AreEqual(calls, s.DoString("local inner_" + calls + " = " + calls + " return inner_" + calls).Number);
					Assert.Throws<SyntaxErrorException>(() => s.DoString("wrong_" + calls + " = = 1"));
					Assert.Greater(s.MeasureMemory(), 0);
					calls++;
					inside = false;
				}
				return false;
			};
			s.Globals["text"] = string.Concat(Enumerable.Range(0, 10000).Select(i => "name_" + i + " = " + i + " ")) + "return function() return name_0 + name_9999 end";
			Assert.AreEqual(9999, s.DoString("return load(text)()()").Number);
			Assert.Greater(calls, 3);
		}

		// The instruction that takes the results of a call is in the chunk of the caller.
		[Test]
		public void Chunk_CallsAndResultsBetweenChunks()
		{
			Script s = new Script(CoreModules.Preset_Complete).AllowingDumps();
			s.DoString("function none() end");
			s.DoString("local pad = { 1, 2, 3, x = { y = 1 } } function three(a) return a, a + 1, a + 2 end");
			s.DoString("function all(...) return ... end");
			s.DoString("local a, b, c = 1, 2, 3 local t = { a, b, c } function tail(f, ...) return f(...) end");
			s.DoString("function deep(n) if n == 0 then return three(10) end return deep(n - 1) end");
			s.DoString("function fails(x) local t = x return t.field.other end");

			foreach (var c in new[]
			{
				new[] { "local a, b, c, d = three(1) return a + b + c, d", "6 nil" },
				new[] { "local t = { 0, three(1) } return #t, t[4]", "4 3" },
				new[] { "return three(5)", "5 6 7" },
				new[] { "return (three(5))", "5" },
				new[] { "return all(1, nil, 3)", "1 nil 3" },
				new[] { "return #{ all() }, select('#', none())", "0 0" },
				new[] { "return math.max(three(1))", "3" },
				new[] { "return tail(three, 4)", "4 5 6" },
				new[] { "return tail(tail, tail, all, 1, 2)", "1 2" },
				new[] { "return deep(20)", "10 11 12" },
				new[] { "local x = three(1) + three(2) return x", "3" },
				new[] { "if three(1) == 1 then return 'yes' end", "yes" },
				new[] { "return pcall(three, 1)", "true 1 2 3" },
				new[] { "return select('#', pcall(none))", "1" },
				new[] { "return xpcall(three, print, 1)", "true 1 2 3" },
				new[] { "local n = 0 for a, b in function(_, i) if not i then return three(1) end end do n = n + a + b end return n", "3" },
				new[] { "return coroutine.wrap(function() return three(coroutine.wrap(three)(3)) end)()", "3 4 5" },
				new[] { "local t = setmetatable({}, { __index = three, __add = all, __call = all }) return select('#', t(1, 2)), rawlen(t.x)", "3 0" },
				new[] { "local t = setmetatable({}, { __eq = all, __lt = none, __concat = function(...) return three(1) end }) return t .. 1, t < t", "1 false" },
				new[] { "table.sort({ 3, 1, 2 }, all) return ('abc'):gsub('.', three and function(c) return (all(c .. c)) end)", "aabbcc 3" },
				new[] { "return select(2, pcall(fails, {}))", Lua55 ? "attempt to index a nil value (field 'field')" : "attempt to index field 'field' (a nil value)" },
				new[] { "local ok, e = pcall(function() local q = {} three(q) end) return e", Lua55 ? "attempt to perform arithmetic on a table value (local 'a')" : "attempt to perform arithmetic on local 'a' (a table value)" },
				new[] { "return debug.getinfo(three, 'S').what, debug.getinfo(three, 'u').nparams", "Lua 1" },
				new[] { "return load(string.dump(three))(1)", "1 2 3" },
			})
			{
				DynValue r = s.DoString("return (function(...) local t = table.pack(...) for i = 1, t.n do t[i] = tostring(t[i]):gsub('^[^ ]*%d+%): ', '') end return table.concat(t, ' ') end)((function() " + c[0] + " end)())");
				StringAssert.StartsWith(c[1], r.String, c[0]);
			}
		}

		// Register code goes from a function to one of another chunk and back without the loop of the stack code. Every chunk
		// here has its names, constants and strings at other places.
		[Test]
		public void Chunk_RegisterCodeOfSeveralChunks()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.Options.RegisterVm = true;
			s.DoString("local pad = { 'p', 'q' } function add(a, b) return a.first + b.first + 1000 end function three(x) return x, x .. 'three', { x } end", null, "A");
			s.DoString("local v, w, u = 1, 2, 3 function maker(n) local count = n return function(...) count = count + 77 return count, ... end end function none() end", null, "B");
			s.DoString(@"local t = { first = 5, second = 'zwei', third = 0.25 } function bad(x) return x.missing.field end
				function use(n)
					local sum = 0
					for i = 1, n do
						sum = sum + add(t, t) + t.third
						local a, b, c = three(t.second)
						sum = sum + #a + #b + #c
						none(i)
					end
					return sum, t.second
				end", null, "C");
			s.DoString("function tail(f, ...) return f(...) end function deep(f, n, ...) if n > 0 then return (deep(f, n - 1, ...)) end return (f(...)) end", null, "D");

			// 5 + 5 + 1000 + 0.25 + 4 + 9 + 1
			Assert.AreEqual("102425.0 zwei", s.DoString("local a, b = use(100) return string.format('%.1f', a) .. ' ' .. b").String);
			Assert.AreEqual("177 x y|254 z|102425.0", s.DoString(@"local f = tail(maker, 100) local a, b, c = tail(f, 'x', 'y') local d, e = f('z')
				return a .. ' ' .. b .. ' ' .. c .. '|' .. d .. ' ' .. e .. '|' .. string.format('%.1f', deep(use, 30, 100))").String);
			Assert.AreEqual("end 102425.0", s.DoString("local co = coroutine.wrap(function() coroutine.yield(use(1)) return 'end', use(100) end) co() local a, b = co() return a .. string.format(' %.1f', b)").String);
			Assert.AreEqual("3 1 8", s.DoString(@"local t = setmetatable({}, { __index = function(_, k) return #k end, __add = add, __lt = function() return true end })
				return t.abc .. ' ' .. (t < t and 1 or 0) .. ' ' .. (pcall(add, t, t) and 8 or 9)").String);

			foreach (string call in new[] { "bad({})", "local x = bad({}) return x", "tail(bad, {})", "deep(bad, 5, {})", "table.sort({ 1, 2 }, function() bad({}) end)", "coroutine.wrap(bad)({})" })
			{
				var ex = Assert.Throws<ScriptRuntimeException>(() => s.DoString("local one, two\nuse(1)\n" + call, null, "E"));
				Assert.IsTrue(ex.DecoratedMessage.Contains("C:(1,") && ex.DecoratedMessage.Contains("missing"), call + ": " + ex.DecoratedMessage);
			}

			// A function that is made after a call into another chunk is of the chunk that makes it, whatever the call returned.
			foreach (string call in new[] { "none()", "local a = maker(1)", "three('a')", "local a, b = three('a')", "use(1)" })
			{
				DynValue made = s.DoString(call + "\nreturn function(x)\nreturn x.y.z end", null, "F");
				var ex = Assert.Throws<ScriptRuntimeException>(() => s.Call(made, DynValue.NewTable(s)));
				StringAssert.StartsWith("F:(3,", ex.DecoratedMessage, call);
			}
		}

		// Its code, its constants and what it remembers of the tables.
		[Test]
		public void Chunk_RegisterCodeGoesWithItsChunk()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.Options.RegisterVm = true;
			s.DoString("function outer(f) return f() end");
			long before = s.MeasureMemory();
			OnAnotherThread(() => s.DoString("t = { x = 1 } local function f() local s = 0 " + string.Concat(Enumerable.Repeat("s = s + t.x * 2.5 ", 300)) + " return s end held = f return outer(f)", null, "reloaded"));
			long with = s.MeasureMemory() - before;
			Assert.Greater(with, 300 * 4 * 12);
			OnAnotherThread(() => s.DoString("held = nil t = nil return outer(function() return 1 end)"));
			Assert.IsTrue(IsFreed(Named(s, "reloaded")));
			Assert.Less(s.MeasureMemory() - before, with / 20);
		}

		// Each frame of a trace has its line in the chunk of the frame below it.
		[Test]
		public void Chunk_StackTraceThroughSeveralChunks()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.DoString("\n\nfunction inner()\n\n  error('late')\nend", null, "one");
			s.DoString("function middle()\n  inner()\n  return 1\nend", null, "two");
			ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => s.DoString("local x = 1\nx = 2\nx = 3\nmiddle()\nreturn x", null, "three"));

			CollectionAssert.AreEqual(new[] { "one:5", "two:2", "three:4" }, ex.CallStack.Skip(1).Take(3)
				.Select(f => s.GetSourceCode(f.Location.SourceIdx).Name + ":" + f.Location.FromLine).ToArray());
			Assert.AreEqual("inner|middle", s.DoString("local names = {} function inner() for i = 1, 2 do names[i] = debug.getinfo(i, 'n').name end end middle() return table.concat(names, '|')").String);
		}

		static string Padding(int statements)
		{
			return string.Concat(Enumerable.Repeat("local _ = 1 ", statements));
		}

		static readonly string[][] s_Operators =
		{
			new[] { "a + 1", "__add" }, new[] { "1 - a", "__sub" }, new[] { "a * 1", "__mul" }, new[] { "a / 1", "__div" }, new[] { "a % 1", "__mod" },
			new[] { "a ^ 1", "__pow" }, new[] { "-a", "__unm" }, new[] { "#a", "__len" }, new[] { "a .. 'x'", "__concat" }, new[] { "a.x", "__index" },
			new[] { "a[1]", "__index" }, new[] { "a()", "__call" }, new[] { "a == b", "__eq" }, new[] { "a < b", "__lt" }, new[] { "a <= b", "__le" }, new[] { "not (a > b)", "__lt" },
			new[] { "tostring(a)", "__tostring" },
		};

		// The metamethod can begin at the address where the operator goes on: both count from the start of their chunk. The
		// padding makes every distance between the two occur.
		[Test]
		public void Chunk_AMetamethodAtTheAddressAfterTheOperator()
		{
			foreach (int threshold in new[] { 65536, 0 })
				foreach (string[] op in s_Operators)
				{
					bool comparison = op[1] == "__eq" || op[1] == "__lt" || op[1] == "__le", text = op[1] == "__tostring";
					string result = comparison ? (op[0].StartsWith("not") ? "false" : "true") : text ? "'42'" : "42";

					for (int inMetamethod = 0; inMetamethod < 12; inMetamethod++)
					{
						Script s = new Script(CoreModules.Preset_Complete);
						s.Options.TailCallOptimizationThreshold = threshold;
						s.DoString(Padding(inMetamethod) + "function meta(x, y) return " + result.Replace("false", "true") + " end");
						s.DoString("local m = { " + op[1] + " = meta } a, b = setmetatable({}, m), setmetatable({}, m)");

						for (int inCaller = 0; inCaller < 4; inCaller++)
						{
							string pad = Padding(inCaller), what = op[0] + ", " + inMetamethod + ", " + inCaller + ", " + threshold;
							Assert.AreEqual(result.Trim('\''), s.DoString(pad + "local r = " + op[0] + " return tostring(r)").String, what);
							// a tail call with the threshold of 0, with as many arguments as the metamethod
							Assert.AreEqual(result.Trim('\''), s.DoString(pad + "local function f(p, q) return " + op[0] + " end local r = f(1, 2) return tostring(r)").String, what);
						}
					}
				}
		}

		[Test]
		public void Chunk_AStoreMetamethodAtTheAddressAfterTheOperator()
		{
			for (int inMetamethod = 0; inMetamethod < 25; inMetamethod++)
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.DoString(Padding(inMetamethod) + "function meta(t, k, v) stored = v end a = setmetatable({}, { __newindex = meta })");

				// Statements of several lengths, so that every distance occurs.
				foreach (string pad in new[] { "", "local p ", "local p = q ", "local p = q.r ", "local p = -1 local r = -p ", "local p = q local r = not p " })
					foreach (string store in new[] { "a.x = 7", "a[1] = 7", "local v = 7 a.x = v", "a.x, y = 7, 8", "a['x' .. 1] = 7" })
						Assert.AreEqual(8, s.DoString("stored, q = nil, {} " + pad + store + " local r = stored + 1 return r").Number, store + ", " + inMetamethod + ", " + pad);
			}
		}

		// The frame of a function that ends in a call of a C# function is gone when that one runs. An error is still at the
		// call, whichever chunk is below.
		[Test]
		public void Chunk_ATailCallOfACSharpFunctionToAnotherChunk()
		{
			foreach (int padding in new[] { 0, 3, 400 })
				foreach (int threshold in new[] { 65536, 10, 0 })
				{
					Script s = new Script(CoreModules.Preset_Complete);
					s.Options.TailCallOptimizationThreshold = threshold;
					s.DoString(string.Concat(Enumerable.Repeat("pad = 1\n", padding)) + "function step(t, k) return next(t, k) end\nfunction rep(x) return string.rep(x, {}) end\nfunction many() return table.unpack({ 1, 2, 3 }) end", null, "B");
					s.DoString("function g1(...) local k, v = step(...) return k, v end function g2(...) local r = rep(...) return r end function g3() local a, b, c = many() return a + b + c end", null, "C");
					s.DoString("function deep(n, f, ...) if n == 0 then return f(...) end local a, b = deep(n - 1, f, ...) return a, b end", null, "D");

					foreach (int depth in new[] { 1, 20 })
					{
						Assert.AreEqual("2 20", s.DoString("local k, v = deep(" + depth + ", g1, { 10, 20 }, 1) return k .. ' ' .. v").String);
						Assert.AreEqual(6, s.DoString("return (deep(" + depth + ", g3))").Number);
						DynValue r = s.DoString("return pcall(deep, " + depth + ", g2, 'x')");
						Assert.IsFalse(r.Tuple[0].Boolean);
						StringAssert.StartsWith("B:(" + (padding + 2) + ",", r.Tuple[1].String, padding + ", " + threshold + ", " + depth);
					}
				}
		}

		// A coroutine that returned holds nothing of its chunk. One that an error ended keeps its frames, as in Lua, until
		// the host takes it for another function.
		[Test]
		public void Chunk_GoesWithTheEndOfItsCoroutine()
		{
			foreach (string body in new[] { "return 1", "coroutine.yield() return 2", "pcall(error, 1)", "pcall(function() error(1) end) return 1", "return string.rep('a', 2)" })
				AssertFreed(body, s => s.DoString("keep = coroutine.create(load([==[" + body + "]==], 'x')) coroutine.resume(keep) coroutine.resume(keep) assert(coroutine.status(keep) == 'dead') string.upper('a')"));

			foreach (string body in new[] { "error(1)", "local t = nil return t.x", "coroutine.yield() error({})", "(function() error(1) end)()", "return coroutine.wrap(function() error(1) end)()", "return string.rep()", "local function f() return f() + 1 end return f()", "while true do end" })
			{
				Script s = new Script(CoreModules.Preset_Complete);
				OnAnotherThread(() =>
				{
					s.DoString("keep = coroutine.create(load([==[" + body + "]==], 'x'))");

					if (body.StartsWith("while"))
					{
						s.Options.InterruptHandler = executed => true;
						Assert.Throws<ScriptInterruptedException>(() => s.DoString("coroutine.resume(keep)"));
						s.Options.InterruptHandler = null;
					}

					s.DoString("coroutine.resume(keep) coroutine.resume(keep) assert(coroutine.status(keep) == 'dead') string.upper('a')");
				});
				OnAnotherThread(() => s.MeasureMemory()); // it looks at every function of the coroutine
				Assert.IsFalse(IsFreed(Named(s, "x")), body);
				OnAnotherThread(() => s.RecycleCoroutine(s.Globals.Get("keep").Coroutine, s.DoString("return function() end")));
				Assert.IsTrue(IsFreed(Named(s, "x")), body + ", recycled");
			}
		}

		// What a script prints for an error in a coroutine. The lines are Lua 5.2.4's.
		[Test]
		public void Chunk_ADeadCoroutineHasTheTracebackOfItsError()
		{
			const string helpers = "local function inner(t) return t.x.y end\nlocal function outer(t) local v = inner(t) return v end\n";

			foreach (string[] test in new[]
			{
				new[] { "outer({})", "c:1: in function 'inner'|c:2: in function 'outer'|c:3: in function <c:3>" },
				new[] { "coroutine.yield() outer({})", "c:1: in function 'inner'|c:2: in function 'outer'|c:3: in function <c:3>" },
				new[] { "pcall(outer, {}) error('boom')", "[C]: in function 'error'|c:3: in function <c:3>" },
				new[] { "string.rep()", "[C]: in function 'rep'|c:3: in function <c:3>" },
				// loops within loops: the innermost is gone when the coroutine dies
				new[] { "table.sort({ 1, 2 }, function(a) return a.x.y end)", "c:3: in function <c:3>|[C]: in function 'sort'|c:3: in function <c:3>" },
				new[] { "pcall(table.sort, { 1, 2 }, inner) local t = nil t.x = 1", "c:3: in function <c:3>" },
				new[] { "pcall(function() table.sort({ 1, 2 }, inner) end) local t = nil t.x = 1", "c:3: in function <c:3>" },
				new[] { "return 1", "" },
				new[] { "pcall(outer, {}) return 1", "" },
				new[] { "pcall(function() table.sort({ 1, 2 }, inner) end)", "" },
			})
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.Options.UseLuaErrorLocations = true;
				DynValue r = s.DoString(helpers + "local co = coroutine.create(function() " + test[0] + " end) coroutine.resume(co)\n"
					+ "local ok, err = coroutine.resume(co) collectgarbage() return debug.traceback(co, 'm'), co", null, "c");
				string expected = "m\nstack traceback:" + (test[1] == "" ? "" : "\n\t" + test[1].Replace("|", "\n\t"));
				Assert.AreEqual(expected, r.Tuple[0].String, test[0]);
				Assert.AreEqual(test[1] == "" ? 0 : test[1].Split('|').Length, r.Tuple[1].Coroutine.GetStackTrace(0).Length, test[0]);
			}
		}

		[Test]
		public void Chunk_ADeadCoroutineOfACSharpFunctionHasItsTraceback()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.Globals["fail"] = DynValue.NewCallback((c, a) => { throw new ScriptRuntimeException("e"); }, "fail");

			foreach (string body in new[] { "error", "fail" })
			{
				DynValue r = s.DoString("local co = coroutine.create(" + body + ") coroutine.resume(co) return debug.traceback(co), co");
				Assert.AreEqual("stack traceback:\n\t[C]: in function '" + body + "'", r.Tuple[0].String);
				Assert.AreEqual(1, r.Tuple[1].Coroutine.GetStackTrace(0).Length);
			}

			Assert.AreEqual("stack traceback:", s.DoString("local co = coroutine.create(tostring) coroutine.resume(co, 1) return debug.traceback(co)").String);
		}

		// Lua 5.5: before and after coroutine.close, as Lua 5.5.1 shows them. The frames are those of the first error, also
		// when a __close has one of its own.
		[Test]
		public void Chunk_AClosedCoroutineHasNoTraceback()
		{
			const string helpers = "local quiet = setmetatable({}, { __close = function() pcall(error) end })\n"
				+ "local bad = setmetatable({}, { __close = function() error('late') end })\n";

			foreach (string[] test in new[]
			{
				new[] { "local x <close> = quiet coroutine.yield()", "c:3: in function <c:3>", "true nil" },
				new[] { "local x <close> = bad coroutine.yield()", "c:3: in function <c:3>", "false c:2: late" },
				new[] { "local x <close> = quiet error('e')", "[C]: in function 'error'|c:3: in function <c:3>", "false c:3: e" },
				new[] { "local x <close> = bad error('e')", "[C]: in function 'error'|c:3: in function <c:3>", "false c:2: late" },
				new[] { "local x <close> = bad local y <close> = quiet table.sort({ 1, 2 }, function() error('e') end)", "[C]: in function 'error'|c:3: in function <c:3>|[C]: in function 'sort'|c:3: in function <c:3>", "false c:2: late" },
				new[] { "local x <close> = quiet pcall(error) return 1", "", "true nil" },
			})
			{
				Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				s.Options.UseLuaErrorLocations = true;
				DynValue r = s.DoString(helpers + "local co = coroutine.create(function() " + test[0] + " end) coroutine.resume(co) local before = debug.traceback(co)\n"
					+ "local ok, e = coroutine.close(co) return before, tostring(ok) .. ' ' .. tostring(e), debug.traceback(co)", null, "c");
				Assert.AreEqual("stack traceback:" + (test[1] == "" ? "" : "\n\t" + test[1].Replace("|", "\n\t")), r.Tuple[0].String, test[0]);
				Assert.AreEqual(test[2], r.Tuple[1].String, test[0]);
				Assert.AreEqual("stack traceback:", r.Tuple[2].String, test[0]);
			}
		}

		// A __close runs with its own code, and what it returns to goes on in its own.
		[Test]
		public void Chunk_ACloseHandlerOfAnotherChunk()
		{
			Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			s.DoString("log = '' function closer(name) local c = assert(load([[ local name = ... local pad = { 1, 2, x = 'three' } collectgarbage() log = log .. name .. #pad .. pad.x .. ' ' if name == 'bad' then error('bad') end ]]))"
				+ " return setmetatable({}, { __close = function() c(name) c = nil end }) end");

			foreach (string[] test in new[]
			{
				new[] { "do local x <close> = closer('a') end return 'end' .. 1000", "end1000", "a2three " },
				new[] { "return (function() local x <close> = closer('a') local y <close> = closer('b') return 'r' .. 2000 end)()", "r2000", "b2three a2three " },
				new[] { "for i in function(_, i) if not i then return 'v' end end, nil, nil, closer('a') do log = log .. i end return 'for' .. 3000", "for3000", "va2three " },
				new[] { "return tostring(pcall(function() local x <close> = closer('a') error('e') end)) .. 4000", "false4000", "a2three " },
				new[] { "local ok, e = pcall(function() local x <close> = closer('a') local y <close> = closer('bad') end) return e:match('bad$') .. 5000", "bad5000", "bad2three a2three " },
				new[] { "local co = coroutine.create(function() local x <close> = closer('a') coroutine.yield() end) coroutine.resume(co) coroutine.close(co) return 'co' .. 6000", "co6000", "a2three " },
			})
			{
				Assert.AreEqual(test[1], s.DoString("log = '' " + test[0]).String, test[0]);
				Assert.AreEqual(test[2], s.Globals.Get("log").String, test[0]);
			}
		}

		// Closed, or left by the host: nothing holds the code but the handle.
		[Test]
		public void Chunk_GoesWithAClosedOrAbandonedCoroutine()
		{
			foreach (string end in new[] { "coroutine.close(co)", "abandon(co)" })
			{
				Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				s.Globals["abandon"] = DynValue.NewCallback((c, a) => { a[0].Coroutine.Abandon(); return DynValue.Nil; });
				OnAnotherThread(() => s.DoString("co = coroutine.create(load('local x <close> = setmetatable({}, { __close = function() end }) coroutine.yield()', 'body')) coroutine.resume(co) " + end));
				OnAnotherThread(() => s.DoString("return 1"));
				Assert.IsTrue(IsFreed(Named(s, "body")), end);
			}
		}

		// One coroutine waits for C# work, and those that resumed it wait for it: they hold it, and nothing else does.
		[Test]
		public void Chunk_WaitingCoroutinesDoNotGetAroundTheMemoryLimit()
		{
			foreach (string run in new[] { "local f = chunk() wait() f()", "coroutine.wrap(function() local f = chunk() wait() f() end)()", "coroutine.resume(coroutine.create(function() coroutine.wrap(function() local f = chunk() wait() f() end)() end))" })
			{
				Script s = new Script(CoreModules.Preset_Complete);
				int holding = 0; // coroutines with a chunk
				s.Globals["wait"] = DynValue.NewCallback((c, a) => { holding++; return c.Await(new System.Threading.Tasks.TaskCompletionSource<int>().Task); });
				DynValue make = s.DoString(@"
					local body = {} for k = 1, 3000 do body[k] = 'G = G + ' .. k end body = table.concat(body, '\n')
					local n = 0
					function chunk() n = n + 1 return assert(load('--' .. n .. '\n' .. body)) end
					KEEP = {}
					return function(i) KEEP[i] = coroutine.create(function() " + run + " end) return KEEP[i] end");
				s.MemoryLimit = 16 << 20;
				try
				{
					for (int made = 0; made < 100; made++)
						s.Call(make, made + 1).Coroutine.Resume();
				}
				catch (ScriptRuntimeException ex)
				{
					StringAssert.Contains("not enough memory", ex.Message);
				}

				// Each holds about 0.4 MB, four times that with stack code. The load of the next one fails: the error comes here, or coroutine.resume gives it to the script.
				Assert.Less(holding, 60, run);
				Assert.Greater(holding, 5, run);
			}
		}

		// The host stops it, or a C# function throws something that no script can catch.
		[Test]
		public void Chunk_AStoppedCoroutineHasItsTraceback()
		{
			foreach (string body in new[] { "while true do end", "table.sort({ 1, 2 }, function() while true do end end)", "fail()" })
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.Globals["fail"] = (Action)(() => { throw new InvalidOperationException("host"); });
				s.Options.InterruptHandler = executed => true;
				DynValue co = s.DoString("local function work() " + body + " end\nreturn coroutine.create(function() work() end)", null, "c");
				Exception ended = null;

				try { co.Coroutine.Resume(); }
				catch (Exception ex) { ended = ex; }

				Assert.IsNotNull(ended, body);
				s.Options.InterruptHandler = null;
				string trace = s.Call(s.DoString("return debug.traceback"), co).String;
				Assert.IsTrue(trace.Contains("in function 'work'"), body + ": " + trace);
				Assert.IsTrue(trace.Contains("in function <c:2>"), body + ": " + trace);
			}
		}

		// 1.3 GB under a limit of 16 MB, once: the limit did not see the chunks of dead coroutines.
		[Test]
		public void Chunk_DeadCoroutinesDoNotGetAroundTheMemoryLimit()
		{
			foreach (string end in new[] { "do return end", "error(1)", "table.sort({ 1, 2 }, function() error(1) end)" })
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.MemoryLimit = 16 << 20;
				long before = GC.GetTotalMemory(true);
				OnAnotherThread(() =>
				{
					DynValue r = s.DoString(@"
						local body = {} for k = 1, 3000 do body[k] = 'G = G + ' .. k end
						body = [[" + end + @"]] .. '\n' .. table.concat(body, '\n')
						KEEP = {}
						return pcall(function()
							for i = 1, 300 do KEEP[i] = coroutine.create(load('--' .. i .. '\n' .. body)) coroutine.resume(KEEP[i]) end
							return #KEEP
						end)");

					// Those that returned hold nothing; those that failed hold their chunks, and the limit counts them.
					if (end == "do return end")
						Assert.AreEqual(300, r.Tuple[1].Number);
					else
						StringAssert.Contains("not enough memory", r.Tuple[1].String);
				});
				Assert.Less(GC.GetTotalMemory(true) - before, 40000000, end); // 390 MB with all the chunks
				OnAnotherThread(() => s.DoString("KEEP = nil for i = 1, 50 do load(('x = 1 '):rep(3000)) end"));
				GC.KeepAlive(s);
			}
		}

		// The same through the function of coroutine.wrap: the frame that called it, or the last pcall, still knew it.
		[Test]
		public void Chunk_WrappedCoroutinesDoNotGetAroundTheMemoryLimit()
		{
			foreach (string run in new[]
			{
				"KEEP[i] = coroutine.create(function() pcall(coroutine.wrap(chunk())) coroutine.yield() end) coroutine.resume(KEEP[i])",
				"KEEP[i] = coroutine.create(function() local c = coroutine.wrap(chunk()) c() end) coroutine.resume(KEEP[i])",
				"KEEP[i] = coroutine.wrap(function() coroutine.wrap(chunk())() end) pcall(KEEP[i])",
				"KEEP[i] = coroutine.create(function() local ok, e = pcall(coroutine.wrap(chunk())) error(e) end) coroutine.resume(KEEP[i])",
				"KEEP[i] = coroutine.create(function() pcall(table.sort, { 1, 2 }, chunk()) coroutine.yield() end) coroutine.resume(KEEP[i])",
			})
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.MemoryLimit = 16 << 20;
				long before = GC.GetTotalMemory(true);
				string error = null;
				OnAnotherThread(() =>
				{
					DynValue r = s.DoString(@"
						local body = {} for k = 1, 3000 do body[k] = 'G = G + ' .. k end
						body = table.concat(body, '\n') .. '\nerror(1)'
						local n = 0
						local function chunk() n = n + 1 return assert(load('--' .. n .. '\n' .. body)) end
						KEEP = {}
						local ok, e = pcall(function() for i = 1, 100 do " + run + " end end) return ok, e");
					error = r.Tuple[0].Boolean ? null : r.Tuple[1].String;
				});
				Assert.IsTrue(error == null || error.Contains("not enough memory"), run + ": " + error);
				s.MeasureMemory();
				Assert.Less(GC.GetTotalMemory(true) - before, 40000000, run); // 130 MB with all the chunks
				GC.KeepAlive(s);
			}
		}

		// A load counts its text, which can measure the memory, which asks the interrupt handler, and that loads too: both
		// sources had one number, and the errors of one chunk named the other.
		[Test]
		public void Chunk_AHandlerLoadsWhileASourceIsAdded()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.MemoryLimit = 2 << 20;
			int loads = 0;
			s.Options.InterruptHandler = executed => { s.LoadString("return 'handler chunk'", null, "handler" + ++loads); return false; };

			for (int i = 0; i < 40; i++)
			{
				var ex = Assert.Throws<ScriptRuntimeException>(() => s.DoString("local t = nil" + new string(' ', 300000) + "return t.x", null, "main" + i));
				StringAssert.StartsWith("main" + i + ":", ex.DecoratedMessage);
			}

			Assert.Greater(loads, 0);

			for (int i = 0; i < s.SourceCodeCount; i++)
				Assert.AreEqual(i, s.GetSourceCode(i).SourceID);
		}

		// Another thread can detach it at any moment: here it goes when it is asked what it wants to know.
		[Test]
		public void Chunk_ADebuggerDetachesWhileALoadTellsIt()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			var debugger = new NoDebugger();
			s.AttachDebugger(debugger);
			debugger.Asked = s.DetachDebugger;
			Assert.AreEqual(1, s.DoString("return 1").Number);
			Assert.AreEqual(2, s.DoString("return 2").Number);
		}

		// require is compiled when it is called first, so until then only the Script has its text.
		[Test]
		public void Chunk_ADetachedDebuggerLeavesTheTextsWithoutCode()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.AttachDebugger(new NoDebugger());
			s.DetachDebugger();

			for (int i = 0; i < 2; i++)
			{
				s.MeasureMemory();
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
				StringAssert.Contains("module 'no_such_module' not found", Assert.Throws<ScriptRuntimeException>(() => s.DoString("return require('no_such_module')")).Message);
			}
		}

		[Test]
		public void Chunk_ADebuggerComesAndGoesDuringALoad()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.Globals["text"] = string.Concat(Enumerable.Repeat("x = 1\n", 15000)) + "return 7";
			int calls = 0;
			s.Options.InterruptHandler = executed =>
			{
				if (++calls % 2 == 0)
					s.AttachDebugger(new NoDebugger());
				else
					s.DetachDebugger();

				s.MeasureMemory();
				GC.Collect();
				return false;
			};
			Assert.AreEqual(7, s.DoString("return load(text)()").Number);
			Assert.Greater(calls, 4);

			// and on a thread of its own, as a debugger does
			s.Options.InterruptHandler = null;
			bool done = false;
			Exception error = null;
			Thread debugger = new Thread(() =>
			{
				try { while (!Volatile.Read(ref done)) s.DetachDebugger(); }
				catch (Exception ex) { error = ex; }
			});
			debugger.Start();

			try { Assert.AreEqual(3000, s.DoString("local n = 0 for i = 1, 3000 do n = n + load('return 1')() end return n").Number); }
			finally { Volatile.Write(ref done, true); debugger.Join(); }

			Assert.IsNull(error, "" + error);
		}

		[Test]
		public void Chunk_ABreakpointGoesWithIt()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			var debugger = new NoDebugger();
			s.AttachDebugger(debugger);
			DynValue held = s.LoadString("local a = 1\nreturn a", null, "y");
			OnAnotherThread(() => s.DoString("local a = 1\nreturn a", null, "x"));

			foreach (string name in new[] { "x", "y" })
				debugger.Requests.Enqueue(new DebuggerAction() { Action = DebuggerAction.ActionType.SetBreakpoint, SourceID = Named(s, name).SourceID, SourceLine = 2, SourceCol = 1 });

			debugger.Step = DebuggerAction.ActionType.StepIn;
			s.DoString("return 1");
			Assert.AreEqual(2, debugger.Breakpoints);
			s.DetachDebugger();
			s.MeasureMemory();
			Assert.IsTrue(IsFreed(Named(s, "x")));

			debugger = new NoDebugger() { Step = DebuggerAction.ActionType.StepIn };
			s.AttachDebugger(debugger);
			debugger.Requests.Enqueue(new DebuggerAction() { Action = DebuggerAction.ActionType.HardRefresh });
			s.DoString("return 1");
			Assert.AreEqual(1, debugger.Breakpoints);
			GC.KeepAlive(held);
		}

		[Test]
		public void Chunk_StepOverStaysInItsChunk()
		{
			for (int padding = 0; padding < 10; padding++)
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.DoString(Padding(padding) + "\nfunction fB(a)\n local b = a * 2\n local c = b + 1\n return c\nend", null, "B");
				var debugger = new NoDebugger() { Script = s, Step = DebuggerAction.ActionType.ByteCodeStepOver };
				s.AttachDebugger(debugger);
				Assert.AreEqual(4, s.DoString("local x = 1\nlocal y = fB(x)\nlocal z = y + 1\nreturn z", null, "M").Number);
				Assert.IsFalse(debugger.Stops.Any(stop => stop.StartsWith("B")), padding + ": " + string.Join(" ", debugger.Stops.ToArray()));
				Assert.IsTrue(debugger.Stops.Contains("M:4"));
			}
		}

		// The handler can load while the memory limit is measured for the text of a chunk that is only checked.
		[Test]
		public void Chunk_AHandlerLoadsWhileTheTextOfACheckIsCounted()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.DoString("t = {} for i = 1, 300000 do t[i] = {} end");
			int loaded = 0;
			s.Options.InterruptHandler = executed => { Assert.AreEqual(7, s.LoadString("return 7").Function.Call().Number); loaded++; return false; };
			string text = "return '" + new string('x', 100000) + "'";

			for (int i = 0; i < 20; i++)
			{
				s.MemoryLimit = s.MeasureMemory() + 1000000;
				s.CheckString(text);
			}

			s.Options.InterruptHandler = null;
			Assert.AreEqual(5, s.DoString("return 5").Number);
		}

		public class Member
		{
			public int Value = 7;
		}

		// The function that called C# is the running one again after C# called another chunk: for the position of an error
		// that the C# function raises then, and for the rest of an instruction that the interrupt handler came into.
		[Test]
		public void Chunk_IsTheRunningOneAgainAfterACallFromCSharp()
		{
			UserData.RegisterType<Member>();
			Script s = new Script(CoreModules.Preset_Complete);
			DynValue other = s.DoString(new string('\n', 40) + "return function() local t = { 9, 8, 7 } return #t end", null, "other");

			foreach (Action call in new Action[] { () => s.Call(other, new DynValue[0]), () => other.Function.Call<double>() })
			{
				s.Globals["fail"] = (Action)(() => { call(); throw new ScriptRuntimeException("late"); });
				var ex = Assert.Throws<ScriptRuntimeException>(() => s.DoString("local a = 1\nfail()\nreturn a", null, "two"));
				StringAssert.StartsWith("two:(2,", ex.DecoratedMessage);

				s.Globals["call"] = call;
				s.Globals["o"] = new Member();
				Assert.AreEqual(12, s.DoString("local n = 0 call() n = o.Value call() o.Value = n + 5 return o.Value", null, "three").Number);

				// A function that is made after the call is of the chunk that makes it.
				DynValue made = s.DoString("call()\nreturn function(x)\nreturn x.y.z end", null, "four");
				ex = Assert.Throws<ScriptRuntimeException>(() => s.Call(made, DynValue.NewTable(s)));
				StringAssert.StartsWith("four:(3,", ex.DecoratedMessage);

				int handled = 0;
				s.Options.InterruptHandler = executed => { handled++; call(); return false; };
				DynValue r = s.DoString("local n, t = 0, {} for i = 1, 200000 do n = n + 0.25 t.x = 'a' if t.x ~= 'a' then error('b') end end return n");
				s.Options.InterruptHandler = null;
				Assert.AreEqual(50000, r.Number);
				Assert.Greater(handled, 10);
			}
		}

		// The work of errors that C# caught, here coroutine.resume, is reported to the interrupt handler when the next
		// function is entered, before its first instruction. That function is the running one then, for the position.
		[Test]
		public void Chunk_IsTheRunningOneBeforeItsFirstInstruction()
		{
			for (int stopAt = 1; stopAt < 20; stopAt++)
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.DoString("\n\nfunction fails() error('e') end", null, "one");
				int left = stopAt;
				s.Options.InterruptHandler = executed => --left == 0;
				var ex = Assert.Throws<ScriptInterruptedException>(() => s.DoString("while true do coroutine.resume(coroutine.create(fails)) end", null, "two"));
				Assert.IsTrue(ex.CallStack.Count > 0);
				Assert.IsTrue(ex.DecoratedMessage.StartsWith("two:(1,") || ex.DecoratedMessage.StartsWith("one:(3,"), ex.DecoratedMessage);
			}
		}

		// What a C# function does with the results of a function runs after that has returned to another chunk. An error of
		// it is at the return, as in one chunk.
		[Test]
		public void Chunk_AnErrorOfAContinuationIsAtTheReturn()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.Globals["f"] = DynValue.NewCallback((c, a) => DynValue.NewTailCallReq(new TailCallData()
			{
				Function = a[0],
				Args = new DynValue[0],
				Continuation = new CallbackFunction((c2, a2) => { throw new ScriptRuntimeException("late"); })
			}));

			foreach (string g in new[] { "return 1", "return 1, 2", "", "return math.max(1, 2)", "return (function(...) return ... end)(1, 2)" })
			{
				s.DoString("\n\nfunction g() " + g + " end", null, "one");

				foreach (string use in new[] { "f(g)", "return f(g)", "local x = f(g) + 1", "local t = { f(g) }", "return pcall(f(g))" })
				{
					var ex = Assert.Throws<ScriptRuntimeException>(() => s.DoString("local a = 1\n" + use, null, "two"));
					StringAssert.StartsWith("one:(3,", ex.DecoratedMessage, g + " / " + use);
				}
			}
		}

		[Test]
		public void Chunk_AFreedOneLeavesItsNameAndTheErrorItRaised()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			ScriptRuntimeException ex = null;
			OnAnotherThread(() => ex = Assert.Throws<ScriptRuntimeException>(() => s.DoString("local a\n\nerror('e')", null, "x")));
			SourceCode source = Named(s, "x");
			SourceRef at = ex.CallStack.Last(f => f.Location != null && f.Location.SourceIdx == source.SourceID).Location;
			Assert.AreEqual("('e')", source.GetCodeSnippet(at));
			s.MeasureMemory(); // forgets the chunk that ran last
			Assert.IsTrue(IsFreed(source));

			Assert.AreSame(source, s.GetSourceCode(source.SourceID));
			Assert.AreEqual("x", source.Name);
			Assert.AreEqual("", source.GetCodeSnippet(at));
			Assert.AreEqual(2, source.Lines.Length);
			StringAssert.StartsWith("x:(3,", ex.DecoratedMessage);
			StringAssert.StartsWith("x:(3,", at.FormatLocation(s));
		}

		sealed class NoDebugger : IDebugger
		{
			public Action Asked = () => { };
			public DebuggerCaps GetDebuggerCaps() { Asked(); return DebuggerCaps.CanDebugSourceCode; }
			public void SetDebugService(DebugService debugService) { }
			public readonly System.Collections.Generic.List<string> Sources = new System.Collections.Generic.List<string>();
			public void SetSourceCode(SourceCode sourceCode) { Sources.Add(sourceCode.Name); }
			public void SetByteCode(string[] byteCode) { }
			public bool IsPauseRequested() { return Step != DebuggerAction.ActionType.Run && Stops.Count == 0; }
			public bool SignalRuntimeException(ScriptRuntimeException ex) { return false; }
			public DebuggerAction.ActionType Step = DebuggerAction.ActionType.Run;
			public readonly System.Collections.Generic.List<string> Stops = new System.Collections.Generic.List<string>();
			public Script Script;
			public readonly System.Collections.Generic.Queue<DebuggerAction> Requests = new System.Collections.Generic.Queue<DebuggerAction>();
			public DebuggerAction GetAction(int ip, SourceRef sourceref)
			{
				if (Requests.Count > 0)
					return Requests.Dequeue();

				if (Script != null && sourceref != null)
					Stops.Add(Script.GetSourceCode(sourceref.SourceIdx).Name + ":" + sourceref.FromLine);

				return new DebuggerAction() { Action = Step };
			}
			public void SignalExecutionEnded() { }
			public void Update(WatchType watchType, System.Collections.Generic.IEnumerable<WatchItem> items, int stackFrameIndex) { }
			public System.Collections.Generic.List<DynamicExpression> GetWatchItems() { return new System.Collections.Generic.List<DynamicExpression>(); }
			public int Breakpoints;
			public void RefreshBreakpoints(System.Collections.Generic.IEnumerable<SourceRef> refs) { Breakpoints = refs.Count(); }
		}

		// A breakpoint belongs to a position in the text, which nobody but the Script may hold.
		[Test]
		public void Chunk_AnAttachingDebuggerIsNotToldOfOneThatIsGone()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			OnAnotherThread(() => s.DoString("return 1", null, "x"));
			DynValue held = s.LoadString("return 2", null, "y");
			Assert.IsTrue(IsFreed(Named(s, "x")));

			var debugger = new NoDebugger();
			s.AttachDebugger(debugger);
			Assert.IsFalse(debugger.Sources.Contains("x"));
			Assert.IsTrue(debugger.Sources.Contains("y"));
			GC.KeepAlive(held);
		}

		[Test]
		public void Chunk_StaysWhileADebuggerIsAttached()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.AttachDebugger(new NoDebugger());
			OnAnotherThread(() => s.DoString("return 1", null, "x"));
			Assert.IsFalse(IsFreed(Named(s, "x")));
			long held = s.MeasureMemory();
			s.DetachDebugger();
			s.MeasureMemory(); // lets go of the texts
			Assert.IsTrue(IsFreed(Named(s, "x")));
			Assert.Less(s.MeasureMemory(), held);
		}

		[Test]
		public void Chunk_MemoryIsCountedOnceForAllItsFunctions()
		{
			string text = "local x = 1 " + string.Concat(Enumerable.Repeat("x = x + 1 ", 2000)) + " return function() return x end, function() return x end";
			Script s = new Script(CoreModules.Preset_Complete);
			s.MeasureMemory();
			long before = s.MeasureMemory();
			s.Globals["text"] = text;
			long withText = s.MeasureMemory();
			s.DoString("a, b = load(text)()");
			long two = s.MeasureMemory() - withText;
			Assert.Greater(two, 2000 * 60);
			s.DoString("a = nil");
			Assert.Less(Math.Abs(s.MeasureMemory() - withText - two), 3000);
			s.DoString("b = nil");
			Assert.Less(s.MeasureMemory() - withText, 4000);
			Assert.Greater(withText, before);
		}
	}
}
