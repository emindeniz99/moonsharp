using System;
using System.Collections.Generic;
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
			Script script = new Script(CoreModules.Preset_Complete);
			DynValue log = script.DoString(@"
				local out = {}
				function log(...)
					local line = {}
					for i = 1, select('#', ...) do line[i] = tostring((select(i, ...))) end
					out[#out + 1] = table.concat(line, ' ')
				end
				" + source + @"
				return table.concat(out, '|')");
			return log.String;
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
	}
}
