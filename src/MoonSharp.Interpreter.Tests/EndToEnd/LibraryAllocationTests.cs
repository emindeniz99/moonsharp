using System;
using System.Collections.Generic;
using System.IO;
using MoonSharp.Interpreter.CoreLib;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// The standard library's allocation budgets (measured as in <see cref="AllocationBudgetTests"/>), and the
	/// behaviour that the paths behind them must keep: what a script and a C# caller get is what they got when
	/// every result and every element was a DynValue.
	/// </summary>
	[TestFixture]
	public class LibraryAllocationTests
	{
		// For loops that allocate nothing per iteration, as in AllocationBudgetTests.
		const double NoAllocation = 1;

		static void Budget(string workload, string source, double budget)
		{
			AllocationBudgetTests.AssertLuaBudget(workload, source, budget);
		}

		// Lua code that logs lines through log(...); the test compares them joined with "|".
		static void AssertLog(string expected, string source)
		{
			Assert.AreEqual(expected, RunLog(source));
		}

		static string RunLog(string source)
		{
			return new Script(CoreModules.Preset_Complete).DoString(LogSource(source)).String;
		}

		static string LogSource(string source)
		{
			return @"
				local out = {}
				function log(...)
					local line = {}
					for i = 1, select('#', ...) do line[i] = tostring((select(i, ...))) end
					out[#out + 1] = table.concat(line, ' ')
				end
				" + source + @"
				return table.concat(out, '|')";
		}

		// ---------------------------------------------------------------------------------------------
		// Results: a number, a string or a boolean goes onto the value stack without a DynValue (40 bytes).

		[Test]
		public void LibraryResults_NumberAndBooleanResultsAllocateNothing()
		{
			// 40 bytes each before.
			Budget("fmod", "local f = math.fmod\nreturn function(n) for i = 1, n do local x = f(7, 3) end end", NoAllocation);
			Budget("band", "local f = bit32.band\nreturn function(n) for i = 1, n do local x = f(255, 3) end end", NoAllocation);
			Budget("os_clock", "local f = os.clock\nreturn function(n) for i = 1, n do local x = f() end end", NoAllocation);
			Budget("rawequal", "local f = rawequal\nreturn function(n) for i = 1, n do local x = f(1, 2) end end", NoAllocation);
		}

		[Test]
		public void LibraryResults_StringResultsAllocateTheString()
		{
			// The result string is 32 bytes, a string argument's DynValue 40. 112 bytes before.
			Budget("upper", "local f = string.upper\nreturn function(n) for i = 1, n do local x = f('abc') end end", 72);
			// 256 bytes before: the arguments, a StringBuilder and the string are left.
			Budget("table_concat", "local f, t = table.concat, { 'a', 'b', 'c' }\nreturn function(n) for i = 1, n do local x = f(t, ',') end end", 216);
			// 144 bytes before.
			Budget("tostring_number", "return function(n) for i = 1, n do local x = tostring(i + 5000) end end", 104);
			// 80 bytes before: the argument's DynValue is left.
			Budget("tonumber_string", "return function(n) for i = 1, n do local x = tonumber('12.5') end end", 40);
			// One capture; 72 bytes before.
			Budget("match_one_capture", "local f = string.match\nreturn function(n) for i = 1, n do local x = f('abc 123', '%d+') end end", 32);
		}

		[Test]
		public void LibraryResults_SameValuesOnEveryCallPath()
		{
			AssertLog("ABC ABC ABC true ABC 3|X Y|3 number|5 1.5|nil 255 true false|k=v|true 6 false|abcabc 2 a-b",
				@"
				local upper = string.upper
				local function tail(s) return upper(s) end
				local co = coroutine.create(upper)
				log(upper('abc'), tail('abc'), select(2, pcall(upper, 'abc')), coroutine.resume(co, 'abc'), coroutine.wrap(upper)('abc'), #upper('abc'))
				log((string.gsub('x y', '%a', upper)))
				log(setmetatable({}, { __unm = function() return math.fmod(7, 4) end, __index = type }) and math.fmod(7, 4), type(math.fmod(7, 4)))
				log(-setmetatable({}, { __unm = function() return math.fmod(11, 6) end }), tonumber('1.5'))
				log(tonumber('zz'), tonumber('ff', 16), rawequal('a', 'a'), bit32.btest(1, 2))
				for k, v in string.gmatch('k=v', '(%a)=(%a)') do log(k .. '=' .. v) end
				local ok, v = pcall(math.pow, 6, 1)
				log(ok, v, (pcall(math.pow, {}, 1)))
				log(string.rep('abc', 2), bit32.bor(2, 0), table.concat({ 'a', 'b' }, '-'))
				");
		}

		[Test]
		public void LibraryResults_HostCallersGetWritableValues()
		{
			// The placeholder that ScriptExecutionContext.Return leaves for the processor must never reach C#
			// code: not a host callback that passes its own context to a library function, however it calls it,
			// and not a call without a running script.
			Script script = new Script();
			DynValue upper = script.Globals.Get("string").Table.Get("upper");
			List<DynValue> results = new List<DynValue>();

			script.Globals["host"] = DynValue.NewCallback((ctx, args) =>
			{
				results.Add(StringModule.upper(ctx, args));
				results.Add(upper.Callback.ClrCallback(ctx, args));
				results.Add(upper.Callback.Invoke(ctx, args.GetArray()));
				results.Add(ctx.Call(upper, args.GetArray()));
				results.Add(script.Call(upper, args.GetArray()));
				return StringModule.lower(ctx, args);
			});

			DynValue fromLua = script.DoString("return host('aBc')");
			results.Add(script.Call(upper, "aBc"));
			results.Add(StringModule.upper(null, new CallbackArguments(new[] { DynValue.NewString("aBc") }, false)));

			Assert.AreEqual("abc", fromLua.String);
			Assert.AreEqual(7, results.Count);

			foreach (DynValue v in results)
			{
				Assert.AreEqual(DataType.String, v.Type);
				Assert.AreEqual("ABC", v.String);
				Assert.IsFalse(v.ReadOnly);
			}
		}

		// ---------------------------------------------------------------------------------------------
		// pairs, ipairs and next in a generic for: a step runs without a call and allocates nothing.

		[Test]
		public void Iteration_StepsAllocateNothing()
		{
			// Per loop over 128 entries, 37,936, 25,136 and 32,864 bytes before: what pairs and ipairs return,
			// the iterator state and ipairs' argument values are left.
			Budget("pairs_128_string_keys", "local t = {} for i = 1, 128 do t['k' .. i] = i * 0.5 end\nreturn function(n) for i = 1, n do for k, v in pairs(t) do end end end", 312);
			Budget("pairs_128_integer_keys", "local t = {} for i = 1, 128 do t[i] = i end\nreturn function(n) for i = 1, n do for k, v in pairs(t) do end end end", 312);
			Budget("ipairs_128", "local t = {} for i = 1, 128 do t[i] = i * 0.5 end\nreturn function(n) for i = 1, n do for k, v in ipairs(t) do end end end", 360);
			Budget("next_128_string_keys", "local t = {} for i = 1, 128 do t['k' .. i] = i * 0.5 end\nreturn function(n) for i = 1, n do for k, v in next, t do end end end", 280);
		}

		const string IterationCases = @"
				local function fails(f) local ok, e = pcall(f) log(ok, (e:gsub('^.-:%(.-%): ', ''))) end
				-- three names, one name, a false value, next in the body with another key and another table
				local t = { 'x', false, k = 'v' }
				for a, b, c in pairs(t) do log(a, b, c) end
				for a in ipairs(t) do log(a, (next(t, a)), (next({ 7 }))) end
				-- a call of next as a statement of the body, right above the loop's state on the stack
				local steps = 0
				for a in pairs({ 1, 2, 3 }) do steps = steps + 1 if steps > 4 then break end local n, v = next({ 9 }, nil) log(a, n, v) end
				-- captured loop variables, nested loops over the same table, break
				local fs = {}
				for i, v in ipairs({ 'p', 'q' }) do fs[i] = function() return i, v end end
				log(fs[1]()) log(fs[2]())
				for k in pairs(t) do for k2, v2 in pairs(t) do if k2 == 2 then break end log(k, k2, v2) end end
				-- clearing and changing fields during the traversal; assigning to the loop variables
				local u = {} for i = 1, 5 do u[i] = i u['s' .. i] = i end
				local sum = 0
				for k, v in pairs(u) do sum = sum + v u[k] = nil k, v = nil, 'z' end
				log(sum, next(u))
				local w = { 1, 2, 3 }
				for i, v in ipairs(w) do if i == 1 then w[2] = 'new' w[3] = nil end log(i, v) end
				-- ipairs from an index of its own, next from a key of its own, metamethods do not take part
				local f, s = ipairs({ 5, 6, 7 }) for i, v in f, s, 1 do log(i, v) end
				for k, v in next, { 'a', 'b', 'c' }, 2 do log(k, v) end
				local m = setmetatable({ 1 }, { __index = function() return 0 end }) for i, v in ipairs(m) do log(i, v) end
				-- coroutines switch inside the loop; the loop's call after pcall and error
				local co = coroutine.wrap(function() for k, v in pairs({ 1, 2 }) do coroutine.yield(k .. v) end return 'end' end)
				log(co(), co(), co())
				fails(function() for k in next, 5 do end end)
				fails(function() for k in next, {}, 'nokey' do end end)
				fails(function() for k in ipairs({}), {}, 'nokey' do end end)
				fails(function() for k in next do end end)
				-- next passed values other than the loop's
				local function it(s, k) return next(s, k) end for k, v in it, { 4 } do log(k, v) end
				";

		// Recorded with next and ipairs' iterator called as C# functions.
		const string IterationLog = "k v nil|1 x nil|2 false nil|1 2 1|2 nil 1|1 1 9|2 1 9|3 1 9|1 p|2 q|k k v|k 1 x|1 k v|1 1 x|2 k v|2 1 x"
			+ "|30 nil|1 1|2 new|2 6|3 7|3 c|1 1|11 22 end"
			+ "|false bad argument #1 to 'next' (table expected, got number)"
			+ "|false invalid key to 'next'"
			+ "|false bad argument #2 to '!!next_i!!' (number expected, got string)"
			+ "|false bad argument #1 to 'next' (table expected, got nil)"
			+ "|1 4";

		[Test]
		public void Iteration_SameStepsAndErrorsAsTheLibraryFunctions()
		{
			AssertLog(IterationLog, IterationCases);
		}

		[Test]
		public void Iteration_FromBytecode()
		{
			Script script = new Script(CoreModules.Preset_Complete);

			using (MemoryStream stream = new MemoryStream())
			{
				script.Dump(script.LoadString(LogSource(IterationCases)), stream);
				stream.Position = 0;
				Assert.AreEqual(IterationLog, new Script(CoreModules.Preset_Complete).DoStream(stream).String);
			}
		}

		[Test]
		public void Iteration_StopsBetweenAnyTwoInstructions()
		{
			// The pair of a step is still in the loop's state when a coroutine yields before the loop
			// variables have taken it.
			Script script = new Script(CoreModules.Preset_Complete);
			DynValue co = script.CreateCoroutine(script.DoString(@"return function()
				local r = {}
				for k, v in pairs({ 'a', b = 'c' }) do for i, w in ipairs({ 'x', 'y' }) do r[#r + 1] = k .. v .. i .. w end end
				return table.concat(r, ' ')
			end"));
			co.Coroutine.AutoYieldCounter = 1;
			DynValue v = co.Coroutine.Resume();
			int yields = 0;

			for (; co.Coroutine.State == CoroutineState.ForceSuspended; yields++)
			{
				// Another loop of the same script runs in between.
				Assert.AreEqual(3, script.DoString("local s = 0 for k, v in pairs({ 1, 2 }) do s = s + v end return s").Number);
				v = co.Coroutine.Resume();
			}

			Assert.AreEqual("bc1x bc2y 1a1x 1a2y", v.String);
			Assert.Greater(yields, 20);
		}
	}
}
