using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Script.MemoryLimit: a script that holds too much gets an error it can catch, one that only makes garbage
	/// runs on, and MeasureMemory counts what the script can reach, once.
	/// </summary>
	[TestFixture]
	public class MemoryLimitTests
	{
		const long MB = 1024 * 1024;
		const long Limit = 4 * MB;

		static Script Limited(long limit = Limit)
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.Options.DebugPrint = text => { };
			s.MemoryLimit = limit;
			return s;
		}

		// Each script needs far more than the limit, in one way.
		static void AssertStopped(string code, bool frees = true)
		{
			Script s = Limited();
			DynValue r = s.DoString("return pcall(function() " + code + " end)");
			Assert.IsFalse(r.Tuple[0].Boolean, code + " did not fail");
			StringAssert.EndsWith("not enough memory", r.Tuple[1].String, code);

			// A script close to the limit gets a quarter of it before it is measured again.
			Assert.IsTrue(s.MeasureMemory() < Limit + Limit / 4, code + " holds " + s.MeasureMemory());

			if (!frees)
				return;

			// What the script held is gone, and it goes on.
			s.Globals["held"] = DynValue.Nil;
			Assert.AreEqual(1000, s.DoString("local t = {} for i = 1, 1000 do t[i] = {} end return #t").Number, code);
		}

		[Test]
		public void MemoryLimit_Tables()
		{
			AssertStopped("local t = {} held = t for i = 1, 1e7 do t[i] = i end");
			AssertStopped("local t = {} held = t for i = 1, 1e7 do t[i + 0.5] = i end");
			AssertStopped("local t = {} held = t for i = 1, 1e7 do table.insert(t, i) end");
			AssertStopped("held = {} for i = 1, 1e7 do held[#held + 1] = {} end");
			AssertStopped("held = {} for i = 1, 1e7 do held[#held + 1] = { x = i } end");
			// t[1] = nil moves the other elements into the hash part
			AssertStopped("held = {} for i = 1, 1e7 do local t = {} for k = 1, 64 do t[k] = k end t[1] = nil t.x = 1 held[#held + 1] = t end");
			AssertStopped("local t = {} held = t while true do t = { t } end");
			AssertStopped("local t = ${} for i = 1, 1e7 do t[i] = i end");
		}

		[Test]
		public void MemoryLimit_Strings()
		{
			AssertStopped("local s = 'x' while true do s = s .. s end");
			AssertStopped("return ('x'):rep(1e8)");
			AssertStopped("return ('x'):rep(1e6, ('y'):rep(1000))");
			AssertStopped("local s = ('x'):rep(1e4) return (s:gsub('x', s))");
			AssertStopped("local s = ('x'):rep(1e4) return (s:gsub('.*', ('%0'):rep(1e4)))");
			AssertStopped("local s = ('x'):rep(1e4) return (s:gsub('x', function() return s end))");
			AssertStopped("local t = {} held = t for i = 1, 1000 do t[i] = ('x'):rep(1e5) end");
			AssertStopped("local s = ('x'):rep(1e5) local t = {} held = t for i = 1, 1000 do t[i] = s end return table.concat(t)");
			AssertStopped("local s = ('x'):rep(1e5) local t = {} held = t for i = 1, 200 do t[i] = s end return string.format(('%s'):rep(200), table.unpack(t))");
			AssertStopped("local s = ('x'):rep(1e5) local t = {} held = t for i = 1, 200 do t[i] = s end print(table.unpack(t))");
			AssertStopped("local s = ('x'):rep(1e6) local t = {} held = t for i = 1, 1000 do t[i] = s:sub(i) end");
			AssertStopped("local s = ('x'):rep(1e6) local t = {} held = t for i = 1, 1000 do t[i] = s:upper() end");
			AssertStopped("local s = ('x'):rep(1e6) local t = {} held = t for i = 1, 1000 do t[i] = { s:find('((x+))') } end");
		}

		[Test]
		public void MemoryLimit_StringsOfAFunctionWithSeveralResults()
		{
			// The results are on the value stack, whose slots alone are a few bytes.
			foreach (string call in new[] {
				"local a, b = s:gsub('x', 'y', 1) t[i] = a",
				"local a, b = s:match('(x+)(x)') t[i] = a",
				"local a, b, c = s:find('(x+)x') t[i] = c",
				"local a, b = s:gmatch('(x+)(x)')() t[i] = a",
				"local function f() return s:gsub('x', 'y', 1) end local a, b = f() t[i] = a",
				"t[i] = { s:gsub('x', 'y', 1) }",
				"t[i] = s:gsub('x', 'y', 1)",
				"local ok, a = pcall(string.gsub, s, 'x', 'y', 1) assert(ok, a) t[i] = a",
			})
				AssertStopped("local s = ('x'):rep(1e5) local t = {} held = t for i = 1, 200 do " + call + " end");
		}

		[Test]
		public void MemoryLimit_AResultOnTheValueStackCountsOnce()
		{
			// The text and the result take 2.8 of 4 MB; the result counted twice would not fit.
			Script s = Limited();
			s.DoString("local s = ('x'):rep(7e5) for i = 1, 20 do local a, b = s:gsub('x', 'y', 1) end");
			s.DoString("local s = ('x'):rep(7e5) for i = 1, 20 do local a, b = s:match('(x+)(x)') end");
		}

		[Test]
		public void MemoryLimit_MovingValuesMakesNoNewStrings()
		{
			// 3 of 4 MB are held: the same strings counted again would not fit.
			Script s = Limited();
			s.DoString("t = { ('x'):rep(5e5), ('y'):rep(5e5), ('z'):rep(5e5) }");
			s.DoString("for i = 1, 100 do local a, b, c = table.unpack(t) end");
			s.DoString("local function f(...) for i = 1, 100 do local a, b = select(2, ...) end end f(t[1], t[2], t[3])");
		}

		[Test]
		public void MemoryLimit_Json()
		{
			// 2^40 empty arrays as text
			AssertStopped("local t = { 1 } for i = 1, 40 do t = { t, t } end return json.serialize(t)");
			AssertStopped("local s = ('x'):rep(1e5) local t = {} held = t for i = 1, 1000 do t[i] = s end return json.serialize(t)");
			AssertStopped("return json.parse('[' .. ('{},'):rep(2e5) .. '1]')");
			AssertStopped("return json.parse('[[' .. ('{},'):rep(2e5) .. '1]]')");
			// 8 MB of arrays that only the unfinished one around them holds
			AssertStopped("return json.parse('[[' .. ('[' .. ('1,'):rep(63) .. '1],'):rep(5000) .. '1]]')");
		}

		[Test]
		public void MemoryLimit_Functions()
		{
			AssertStopped("local t = {} held = t for i = 1, 1e7 do t[i % 1000 * 1000 + i / 1000] = function() return i end end");
			AssertStopped("local f for i = 1, 1e7 do local g = f f = function() return g end end");
			AssertStopped("local t = {} held = t for i = 1, 1e7 do t[i] = ('x'):rep(1000):gmatch('.') end");
			AssertStopped("local t = {} held = t for i = 1, 1e7 do t[i] = dynamic.prepare(('1+'):rep(20) .. i) end");
		}

		[Test]
		public void MemoryLimit_Coroutines()
		{
			AssertStopped("local t = {} held = t for i = 1, 1e7 do t[i] = coroutine.create(function() end) end");
			AssertStopped("local t = {} held = t for i = 1, 1e7 do t[i] = coroutine.wrap(function() local s = ('x'):rep(1e5) coroutine.yield() return s end) t[i]() end");
			// a closure keeps the stack of a coroutine that nothing else refers to
			AssertStopped("local t = {} held = t for i = 1, 1e7 do coroutine.wrap(function() local s = ('x'):rep(1e5) t[i] = function() return s end coroutine.yield() end)() end");
		}

		[Test]
		public void MemoryLimit_Stacks()
		{
			AssertStopped("local function f(a) return 1 + f(a) end f(1)");
			AssertStopped("local t = {} held = t for i = 1, 1000 do t[i] = coroutine.wrap(function() local function f(n) if n == 0 then coroutine.yield() else f(n - 1) end end f(1000) end) t[i]() end");
			// few frames with many locals
			AssertStopped("local f = load('local f, n = ... ' .. ('local a, b, c, d, e, g, h, i, j, k '):rep(18) .. ' if n == 0 then coroutine.yield() else f(f, n - 1) end') " +
				"local t = {} held = t for i = 1, 1000 do t[i] = coroutine.wrap(function() f(f, 500) end) t[i]() end");
			// the values of an argument list wait on the stack while its next argument runs
			AssertStopped(@"local t = {} held = t for i = 1, 1000 do t[i] = i + 0.5 end
				local function v(...) return ... end
				local function f(n) if n > 0 then v(v(table.unpack(t)), f(n - 1)) end end f(5000)");
			AssertStopped(@"local s = ('x'):rep(10000)
				local function v() end
				local function f(n) if n > 0 then v(s:byte(1, -1), f(n - 1)) end end f(5000)");
		}

		// The stacks of a Script grew and never shrank: after one deep recursion they alone took more than the limit,
		// so every later call failed.
		[Test]
		public void MemoryLimit_ARecursionLeavesNoStack()
		{
			foreach (string code in new[] {
				"local function f() return 1 + f() end f()",
				"local function f() return 1 + f() end pcall(f)",
				"local function f() return 1 + f() end coroutine.wrap(function() pcall(f) end)()",
			})
			{
				Script s = Limited();
				DynValue f = s.LoadString(code);
				long before = s.MeasureMemory();

				for (int i = 0; i < 3; i++)
				{
					try { s.Call(f); }
					catch (ScriptRuntimeException e) { Assert.AreEqual("not enough memory", e.Message); }

					Assert.Less(s.MeasureMemory(), before + 10000, code);
				}
			}
		}

		[Test]
		public void MemoryLimit_CompiledCode()
		{
			// a Script keeps every chunk it compiles
			AssertStopped("for i = 1, 1e6 do load('return ' .. i) end", false);
			AssertStopped("for i = 1, 1e6 do load('this is not Lua ' .. i) end", false);
			AssertStopped("local d = string.dump(function() local t = {} t.a = 1 t.b = 2 t.c = 3 return t end) for i = 1, 1e6 do load(d) end", false);
			AssertStopped("local s = ('x'):rep(1000) load(function() return s end)");
		}

		[Test]
		public void MemoryLimit_CodeTheHostLoads()
		{
			Assert.Throws<ScriptRuntimeException>(() => Limited().LoadString(new string(' ', 1500000)));

			// The text of a chunk that does not compile is kept too.
			Script bad = Limited();
			Assert.Throws<ScriptRuntimeException>(() =>
			{
				for (int i = 0; i < 100; i++)
				{
					try { bad.LoadString(new string(' ', 100000) + "x"); }
					catch (SyntaxErrorException) { }
				}
			});

			Script s = Limited();
			Assert.Throws<ScriptRuntimeException>(() =>
			{
				for (int i = 0; i < 1000000; i++)
					s.LoadFunction("function() local t = {} t.a = 1 t.b = 2 t.c = 3 return t end", null, "f");
			});
			Assert.Less(s.MeasureMemory(), Limit + Limit / 4);
		}

		[Test]
		public void MemoryLimit_StopsACallBeforeItBuildsTheText()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();

			// Without the limit each call allocates at least 40 MB.
			foreach (string call in new[] {
				"table.concat(t)",
				"string.format(('%s'):rep(200), table.unpack(big, 1, 200))",
				"('x'):gsub('x', ('%0'):rep(1000), 1) s:gsub('.*', ('%0'):rep(200))",
				"s:rep(200)",
				"json.serialize(t)",
				"json.serialize({ a = 1, b = objects })",
			})
			{
				Script s = Limited();
				s.DoString(@"
					s = ('x'):rep(100000)
					big = {} for i = 1, 200 do big[i] = s end
					local v = ('x'):rep(1000)
					t = {} for i = 1, 20000 do t[i] = v end
					objects = {} for i = 1, 500 do objects['k' .. i] = s end");
				DynValue f = s.DoString("return function() " + call + " end");

				long before = AllocationBudgetTests.AllocatedBytes();
				Assert.Throws<ScriptRuntimeException>(() => s.Call(f), call);
				Assert.Less(AllocationBudgetTests.AllocatedBytes() - before, 6 * Limit, call);
			}
		}

		[Test]
		public void MemoryLimit_GarbageDoesNotCount()
		{
			// Each loop allocates more than ten times the limit and holds little.
			foreach (string body in new[] {
				"local t = { i, i, i, x = i }",
				"local s = ('x'):rep(1000) .. i",
				"local f = function() return i end f()",
				"local s = tostring(i + 0.5) .. string.format('%d:%s', i, 'abc')",
				"local t = { ('a,b,c'):gsub(',', '-') }",
				"local t = {} held = t for k = 1, 20 do t[k] = k end for k = 1, 20 do t[k] = nil end",
				"held[i % 100] = { i }",
				"queue[i] = i queue[i - 10] = nil",
			})
			{
				Script s = Limited(MB);
				s.DoString("held = {} queue = {} for i = 1, 100000 do " + body + " end");
			}

			Limited(MB).DoString("for i = 1, 5000 do coroutine.wrap(function() coroutine.yield() end)() end");
			Limited(MB).DoString("for i = 1, 200 do json.parse(json.serialize({ a = { 1, 2, 3 }, b = ('x'):rep(10000) })) end");
		}

		[Test]
		public void MemoryLimit_FreedMemoryCanBeUsedAgain()
		{
			Script s = Limited();
			s.DoString("function fill() held = {} for i = 1, 10000 do held[i] = { i } end end");

			for (int i = 0; i < 20; i++)
				s.DoString("fill() held = nil");

			// Twice as much as one fill fits: only the second one, held by b, is too much.
			s.DoString("fill()");
			Assert.Throws<ScriptRuntimeException>(() => s.DoString("b = held fill()"));
			s.Globals["b"] = DynValue.Nil;
			s.DoString("fill()");
		}

		[Test]
		public void MemoryLimit_AFailedWriteLeavesTheTableAsItWas()
		{
			Script s = Limited();
			DynValue r = s.DoString(@"
				t = { a = 1 }
				local n = 0
				local ok = pcall(function() for i = 1, 1e7 do t['k' .. i] = i n = i end end)
				local count = 0
				for k, v in pairs(t) do count = count + 1 end
				t.a = nil
				return ok, count - n, t['k' .. n] == n, t['k' .. n + 1]");

			Assert.IsFalse(r.Tuple[0].Boolean);
			Assert.AreEqual(1, r.Tuple[1].Number);
			Assert.IsTrue(r.Tuple[2].Boolean);
			Assert.IsTrue(r.Tuple[3].IsNil());
		}

		// pcall runs a C# function in its own frame and has to count what comes back, as a plain call does.
		[Test]
		public void MemoryLimit_ResultsOfAProtectedCall()
		{
			foreach (string call in new[] { "string.upper, s", "string.reverse, s", "host, s" })
			{
				Script s = Limited(1 << 20);
				s.Globals["host"] = DynValue.NewCallback((c, a) => DynValue.NewString(new string('y', a[0].String.Length)));
				s.DoString("s = ('x'):rep(50000) held = {} n = 0");
				ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => s.DoString(@"
					for i = 1, 200 do
						local ok, r = pcall(" + call + @")
						if not ok then error(r, 0) end
						held[i] = r
						n = i
					end"), call);
				StringAssert.Contains("not enough memory", ex.Message);
				Assert.Less(s.Globals.Get("n").Number, 12, call);
			}
		}

		// A key that was forgotten comes back and takes the keys after it out of the ordered prefix: each gets an entry,
		// which is several times the memory of its value.
		[Test]
		public void MemoryLimit_AKeyThatComesBack()
		{
			Script s = Limited(2 << 20);
			DynValue r = s.DoString(@"
				t = {}
				for i = 1, 20000 do t[i] = i end
				t[1] = nil
				t.x = 1
				local ok, message = pcall(function() t[1] = 1 end)
				return ok, message, t[1], t[2], t.x, #t");

			Assert.IsFalse(r.Tuple[0].Boolean);
			StringAssert.Contains("not enough memory", r.Tuple[1].String);
			Assert.IsTrue(r.Tuple[2].IsNil());
			Assert.AreEqual(2, r.Tuple[3].Number);
			Assert.AreEqual(1, r.Tuple[4].Number);
		}

		[Test]
		public void MemoryLimit_InstructionLimitStopsAScriptThatCatchesTheError()
		{
			// Every allocation measures the full heap again: these measurements count as instructions.
			Script s = Limited();
			s.Options.InterruptHandler = n => n >= 2000000;
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("held = {} failed = 0 local function f() held[#held + 1] = {} end while true do if not pcall(f) then failed = failed + 1 end end"));
			Assert.Less(s.Globals.Get("failed").Number, 1000);
		}

		[Test]
		public void MemoryLimit_HostWritesCountToo()
		{
			Script s = Limited();
			Table t = new Table(s);
			s.Globals["t"] = t;

			Assert.Throws<ScriptRuntimeException>(() =>
			{
				for (int i = 1; i < 10000000; i++)
					t.Append(DynValue.NewNumber(i));
			});
		}

		[Test]
		public void MemoryLimit_ZeroIsNoLimit()
		{
			Script s = Limited();
			s.MemoryLimit = 0;
			Assert.AreEqual(1000000, s.DoString("local t = {} for i = 1, 1e6 do t[i] = i end return #t").Number);
			Assert.AreEqual(0, new Script().MemoryLimit);
		}

		static double Growth(string code)
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.DoString("held = nil");
			long before = s.MeasureMemory();
			s.DoString(code);
			return s.MeasureMemory() - before;
		}

		static void AssertAbout(double expected, string code)
		{
			double measured = Growth(code);
			Assert.IsTrue(Math.Abs(measured - expected) <= 0.05 * expected, code + ": " + measured + " bytes, expected about " + expected);
		}

		[Test]
		public void MeasureMemory_CountsWhatTheScriptHolds()
		{
			// The sizes of 64-bit .NET: 24 bytes per value of an array, 2 per character, 104 for a table.
			AssertAbout(262144 * 24, "held = {} for i = 1, 200000 do held[i] = i end");
			AssertAbout(2000000, "held = ('x'):rep(1000000)");
			AssertAbout(16384 * 24 + 10000 * 104, "held = {} for i = 1, 10000 do held[i] = {} end");
			Assert.Less(Growth("('x'):rep(1000000)"), 5000); // garbage: only the chunk itself is kept
		}

		[Test]
		public void MeasureMemory_FindsWhatOneObjectAloneHolds()
		{
			const double MegaString = 2000000;
			const string big = "('x'):rep(1000000)";

			AssertAbout(MegaString, "held = { [" + big + "] = 1 }");
			AssertAbout(MegaString, "held = " + big + ":gmatch('.')");
			AssertAbout(MegaString, "held = ('x'):gmatch(" + big + ")");
			AssertAbout(MegaString, "held = dynamic.prepare('1') debug.setuservalue(held, { " + big + " })");
			AssertAbout(MegaString, "local s = " + big + " held = function() return s end");
			AssertAbout(MegaString, "debug.setmetatable(1, { " + big + " })");
			AssertAbout(MegaString, "held = setmetatable({}, { " + big + " })");
			AssertAbout(MegaString, "debug.getregistry().held = " + big);
			AssertAbout(MegaString, "held = coroutine.create(function() local s = " + big + " coroutine.yield() return s end) coroutine.resume(held)");
			// the 1,001 arguments of the yield, on the stack and in the buffer the coroutine keeps, and 10 KB for the rest
			AssertAbout(2 * 1024 * 24 + 10000, "held = coroutine.create(function() coroutine.yield(('x'):byte(1), table.unpack(ones)) end) ones = {} for i = 1, 1000 do ones[i] = 0.5 end coroutine.resume(held) ones = nil");
			AssertAbout(MegaString, "held = coroutine.create(function(...) coroutine.yield() return ... end) coroutine.resume(held, " + big + ", 1)");
		}

		static void AssertMeasuredInside(double expected, string code)
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.Globals["measure"] = (Func<double>)(() => s.MeasureMemory());
			double before = s.MeasureMemory();
			DynValue co = s.CreateCoroutine(s.LoadString(code));
			double measured = co.Coroutine.Resume().ToScalar().Number - before;
			Assert.IsTrue(Math.Abs(measured - expected) <= 0.05 * expected, code + ": " + measured + " bytes, expected about " + expected);
		}

		[Test]
		public void MeasureMemory_FindsWhatRunningCodeHolds()
		{
			// Only the host refers to the running coroutine.
			AssertMeasuredInside(2000000, "local s = ('x'):rep(1000000) return measure()");
			// upvalues of the functions that run
			AssertMeasuredInside(2000000, "return (function(s) return function() return measure(), #s end end)(('x'):rep(1000000))()");
			AssertMeasuredInside(2000000, "local f = (function(s) return function() local m = measure() return m, #s end end)(('x'):rep(1000000)) return f()");
			// the state of a loop, and a result that waits for the next argument
			AssertMeasuredInside(2000000, "for k, v in next, { [('x'):rep(1000000)] = 1 } do k = nil return measure() end");
			AssertMeasuredInside(2000000, "local function two() return ('x'):rep(1000000), 1 end local function second(a, b) return b end return second(two(), measure())");
			// 8,192 frames of 72 bytes, and 16,384 values of 24
			AssertMeasuredInside(8192 * 72 + 16384 * 24, "local function f(n) if n == 0 then return measure() end return (f(n - 1)) end return f(5000)");
		}

		[Test]
		public void MeasureMemory_CountsAnObjectOnce()
		{
			AssertAbout(200000 + 1024 * 24, "local s = ('x'):rep(100000) held = {} for i = 1, 1000 do held[i] = s end");
			AssertAbout(200000 + 1024 * 24, "local t = { ('x'):rep(100000) } held = { t } for i = 1, 1000 do held[i] = t end");
			AssertAbout(200000 + 6000, "held = { ('x'):rep(100000) } held.self = held setmetatable(held, held)");
		}

		[Test]
		public void MeasureMemory_IsTheSameEveryTime()
		{
			Script a = new Script(), b = new Script();
			const string code = "t = {} for i = 1, 1000 do t[i] = { x = i, y = 'a' .. i, f = function() return i end } end";
			a.DoString(code);
			b.DoString(code);

			Assert.AreEqual(a.MeasureMemory(), b.MeasureMemory());
			Assert.AreEqual(a.MeasureMemory(), a.MeasureMemory());
		}
	}
}
