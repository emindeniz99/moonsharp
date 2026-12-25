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
	[EveryLuaVersion]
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
				local function fails(f) local ok, e = pcall(f) log(ok, (tostring(e):gsub('^.-:%(.-%): ', ''))) end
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
			Budget("os_clock", "local f = os.clock\nreturn function(n) for i = 1, n do local x = f() end end", NoAllocation);
			Budget("rawequal", "local f = rawequal\nreturn function(n) for i = 1, n do local x = f(1, 2) end end", NoAllocation);
			Budget("random", "local f = math.random\nreturn function(n) for i = 1, n do local x = f() end end", NoAllocation);
			Budget("random_range", "local f = math.random\nreturn function(n) for i = 1, n do local x = f(1, 100) end end", NoAllocation);
			// A new System.Random with its wrapper and userdata, 424 bytes, before.
			Budget("randomseed", "local f = math.randomseed\nreturn function(n) for i = 1, n do f(1) end end", NoAllocation);
		}

		[Test]
		public void Text_AStepOfGMatchAndAPatternUsedAgainAllocateNothing()
		{
			if (!Script.DefaultOptions.RegisterVm)
			{
				TestRunner.Skip();
				Assert.Ignore("stack code makes an argument list for each step");
			}

			// The iterator, once for the 100 characters. Each step had a list of its arguments and the object around it.
			Budget("gmatch_step", "local s = ('ab '):rep(33)\nreturn function(n) for i = 1, n do for c, d in s:gmatch('((.))') do end end end", 420);
			Budget("find_pattern", "local s = 'some text = 1'\nreturn function(n) for i = 1, n do local a, b, p = s:find('%s*=()%s*') end end", NoAllocation);
			Budget("byte_4", "local s = 'some text'\nreturn function(n) for i = 1, n do local a, b, c, d = s:byte(1, 4) end end", NoAllocation);
			Budget("tonumber", "local s, f = '12.5', tonumber\nreturn function(n) for i = 1, n do local x = f(s) + f(i) end end", NoAllocation);
			Budget("find_same_text", "local s, a, b = 'some text = 1', '%s', '+='\nreturn function(n) for i = 1, n do local x = s:find('[%a]+ t') end end", NoAllocation);
		}

		[Test]
		public void Text_AChainOfConcatenationsMakesOneString()
		{
			// 5 strings of 20 characters: 224 bytes. The three in between were 392 more.
			// Stack code makes all four.
			Budget("join", "local a, b = ('a'):rep(20), ('b'):rep(20)\nreturn function(n) for i = 1, n do local x = a .. b .. a .. b .. a end end", Script.DefaultOptions.RegisterVm ? 224 : 656);
			AssertLog("a1b2c3d4e5|x <T,y z>|<a,T>b", @"
				local join = { __concat = function(a, b) return '<' .. (a == T and 'T' or a) .. ',' .. (b == T and 'T' or b) .. '>' end }
				T = setmetatable({}, join)
				local a, b, y = 'a', 'b', 'y'
				log(a .. '1' .. b .. '2c' .. 3 .. 'd4' .. 'e5')
				log('x ' .. T .. y .. ' z')
				log((a .. T) .. b)");
			AssertLog("local 'none' nil value|local 'none' nil value", @"
				local a, b = 'a', 'b'
				local function fails(f) local ok, e = pcall(f) log(e:match('local .none.'), e:match('nil value')) end
				fails(function() local none return a .. none .. b .. a end)
				fails(function() local none return a .. b .. a .. none end)");
		}

		[Test]
		public void Text_NumbersInAChainAreWrittenAsAlone()
		{
			AssertLog("7 numbers", @"
				local texts = { '', 'x', ('y'):rep(199), ('z'):rep(201) }
				local count = 0
				for _, v in ipairs{ 0, 1023, 1024, -5, 2^53, 0.1, 1e300 } do
					local alone = tostring(v)
					for _, t in ipairs(texts) do
						local short, long = t .. v, v .. t .. v .. '-' .. v
						assert(short == t .. alone and long == table.concat({ alone, t, alone, '-', alone }), alone)
						assert(v .. v == alone .. alone and v .. t == alone .. t, alone)
					end
					count = count + 1
				end
				log(count .. ' numbers')");
			Budget("join_numbers", "local a, x = 'hp ', 0.1\nreturn function(n) for i = 1, n do local s = a .. x .. '/' .. 123456 end end", Script.DefaultOptions.RegisterVm ? 56 : 200);
		}

		// find, match and gmatch from register code write their results where the call wants them.
		[Test]
		public void Text_EveryNumberOfResultsIsTheSameAsStackCode()
		{
			const string source = @"
				local s = 'key = value, k2=v2'
				for _, p in ipairs{ '(%w+)%s*=%s*(%w+)', '%w+', '()=()', 'none', 'e', '', '(k)(e)(y)( )', '^(k)', '(' , '%', '(()' } do
					local ok, message = pcall(function()
						local a = s:find(p) log(p, a)
						local a, b = s:find(p) log(a, b)
						local a, b, c, d, e = s:find(p, 3) log(a, b, c, d, e)
						local a, b, c = s:find(p, -4, true) log(a, b, c)
						local a = s:match(p) log(a)
						local a, b, c = s:match(p, 5) log(a, b, c)
						log(s:match(p)) log((s:find(p, 100))) log(s:find(p, 1, 1)) s:find(p) s:match(p)
						for a in s:gmatch(p) do log(a) end
						for a, b, c in s:gmatch(p) do log(a, b, c) b = nil end
						local step = s:gmatch(p) step() for a in step do log(a, (step())) end
					end)
					log(ok, message)
				end
				for a in s:gmatch('k%w'), {} do log('with a state', a) end
				for _, i in ipairs{ -30, -2, 0, 1, 3, 18, 19, 1e15, -1e15 } do
					log(i, s:sub(i), s:sub(i, i), s:sub(2, i), s:byte(i), (s:byte(i, i)), #s, s:len())
					local a, b = s:sub(i, 4) log(a, b)
					local a, b, c = s:byte(i, 4) log(a, b, c, (s:byte(i, 4)), (s:byte(2, i))) log(s:byte(i, 4))
				end
				log(pcall(s.sub, s)) log(pcall(s.find, s)) log(pcall(function() return s:find({}) end)) log(pcall(function() return (5):x() end))
				log(('5'):find(5), ('12'):sub('1', '1'))
				for _, v in ipairs{ '0x10', ' 12 ', '1e2', '1.5', 'x', '', 7, 2.5, true, {}, print, '9223372036854775807', '1e999' } do
					local a, b = tonumber(v) log(a, b, (tonumber(v))) tonumber(v)
				end
				log(tonumber(nil), tonumber('z', 36), pcall(tonumber))
				local find = string.find
				string.find = function(...) return 'mine' end
				log(s:find('k')) string.find = find log(s:find('k'))";

			string[] results = new string[2];

			for (int registers = 0; registers < 2; registers++)
			{
				Script script = new Script(CoreModules.Preset_Complete);
				script.Options.RegisterVm = registers == 1;
				results[registers] = script.DoString(LogSource(source)).String;
			}

			Assert.AreEqual(results[0], results[1]);
			StringAssert.Contains("|key value|", results[1]);
		}

		[Test]
		public void Text_PatternsThatAScriptKeepsAreBoundedAndCounted()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			script.DoString("for i = 1, 100 do assert(('x' .. i):find('[x]' .. i .. '%f[%z]')) end");
			long before = script.MeasureMemory();
			script.MemoryLimit = before + 200000;
			script.DoString("for i = 1, 20000 do assert(('x' .. i):find('[x]' .. i .. '%f[%z]')) end collectgarbage()");
			Assert.Less(script.MeasureMemory(), before + 20000);

			// 20,000 sets of 256 characters, of a pattern of 160 KB.
			script.MemoryLimit = before + 1000000;
			var error = Assert.Throws<ScriptRuntimeException>(() => script.DoString("local p = ('[ab]'):rep(20000) return ('ab'):find(p)"));
			StringAssert.Contains("not enough memory", error.Message);
		}

		[Test]
		public void Text_AJoinThatFailsLeavesNothingToTheNextOne()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			script.MemoryLimit = script.MeasureMemory() + 3000000;
			DynValue r = script.DoString(@"
				local big, a, b, c = ('x'):rep(500000), 'a', 'b', ('c'):rep(150)
				local ok, e = pcall(function() return a .. b .. a .. big .. big .. big end)
				return ok, tostring(e):find('not enough memory', 1, true) ~= nil, a .. b .. a, a .. b .. a .. b, #(c .. c .. a)");
			Assert.AreEqual(false, r.Tuple[0].Boolean);
			Assert.AreEqual(true, r.Tuple[1].Boolean);
			Assert.AreEqual("aba", r.Tuple[2].String);
			Assert.AreEqual("abab", r.Tuple[3].String);
			Assert.AreEqual(301, r.Tuple[4].Number); // too long for the buffer of short texts
		}

		[Test]
		public void Text_AJoinCountsAsManyInstructionsAsItsParts()
		{
			long seen = 0;
			Script script = new Script(CoreModules.Preset_Complete);
			script.Options.InterruptHandler = n => { seen = n; return false; };
			script.DoString("local a, x = 'a' for i = 1, 100000 do x = a .. a .. a .. a .. a end");
			Assert.Greater(seen, 400000);
		}

		[Test]
		public void Text_AHandlerThatCallsLuaInALongMatchLeavesTheRegistersAlone()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			int calls = 0;
			DynValue deep = script.DoString("local function deep(n) if n > 0 then return 1 + deep(n - 1) end return ('zz'):find('(z)()') end return deep");
			script.Options.InterruptHandler = n =>
			{
				if (calls++ < 3)
					script.Call(deep, 3000);

				return false;
			};

			DynValue r = script.DoString(@"
				local s = ('ab '):rep(200000) .. 'end'
				local before, a, b, c, d, after = 1, 0, 0, 0, 0, 2
				a, b, c, d = s:find('(e)n()d')
				local n = 0
				for w, at in s:gmatch('(%w+)()') do n = n + #w end
				return table.concat({ before, a, b, c, d, after, n }, ' ')");
			Assert.AreEqual("1 600001 600003 e 600003 2 400003", r.String);
			Assert.Greater(calls, 3);
		}

		[Lua52]
		[Test]
		public void LibraryResults_Bit32AllocatesNothing()
		{
			Budget("band", "local f = bit32.band\nreturn function(n) for i = 1, n do local x = f(255, 3) end end", NoAllocation);
		}

		static readonly string[] s_Lua55Results =
		{
			"local a, b = math.modf(i + 5000.5) x = a + b",
			"local a, b = math.modf(i + 5000) x = a + b",
			"local a, b = math.frexp(i + 5000.5) x = a + b",
			"local a, b = math.randomseed(i + 5000, 7) x = a + b",
			"local a, b, c = string.byte('hello', 1, 3) x = a + b + c",
			"x = utf8.codepoint('hello', 2)",
			"local a, b = utf8.offset('hello', 3) x = a + b",
			"for p, c in utf8.codes('hello') do x = p + c end",
		};

		[Test]
		public void LibraryResults_OfLua55AllocateNothing()
		{
			// 40 to 640 bytes before: a tuple, its array and a DynValue for each number above 4,095.
			AllocationBudgetTests.SkipUnlessMeasurable();

			foreach (string line in s_Lua55Results)
			{
				Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				AllocationBudgetTests.AssertBudget(line, AllocationBudgetTests.LuaLoop(script, "return function(n) local x for i = 1, n do " + line + " end return x end"), 1000, line.Contains("frexp") ? 40 : NoAllocation);
			}
		}

		[Test]
		public void LibraryResults_OfLua55AreTheSameHoweverTheFunctionIsCalled()
		{
			// A result on the value stack must reach a tuple, a tail call, pcall, a coroutine and C# too.
			const string Calls = @"
				local function tail(f, ...) return f(...) end
				local function all(f, ...)
					local t = table.pack(f(...))
					local s = math.type(t[1]) == 'float' and 'f' or 'i'
					for i = 1, t.n do s = s .. ' ' .. tostring(t[i]) end
					for _, u in ipairs({ table.pack(tail(f, ...)), table.pack(select(2, pcall(f, ...))), table.pack(coroutine.wrap(f)(...)), table.pack(cs(f, ...)) }) do
						assert(u.n == t.n)
						for i = 1, t.n do assert(u[i] == t[i] and math.type(u[i]) == math.type(t[i])) end
					end
					return s
				end
				local out = {}
				for _, s in ipairs({ all(math.modf, -3.5), all(math.modf, 7), all(math.modf, 1 / 0), all(math.frexp, 8), all(math.frexp, 0.0), all(math.randomseed, 5, 6), all(string.byte, 'abc', 1, 3),
					all(string.byte, 'abc', 2), all(utf8.codepoint, 'abc', 2), all(utf8.codepoint, 'abc', 1, 3), all(utf8.offset, 'abc', 2), all(utf8.len, 'a\u{d800}'),
					all(string.upper, 'aZ{\u{e4}'), all(string.upper, 'aZ{'), all(string.lower, 'aZ[') }) do out[#out + 1] = s end
				for p, c in utf8.codes('ab') do out[#out + 1] = p .. c end
				return table.concat(out, '|')";
			Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			script.Globals["cs"] = DynValue.NewCallback((context, args) => context.Call(args[0], args.GetArray(1)));
			Assert.AreEqual("i -3 -0.5|i 7 0.0|f inf 0.0|f 0.5 4|f 0.0 0|i 5 6|i 97 98 99|i 98|i 98|i 97 98 99|i 2 2|i nil 2|i AZ{\u00e4|i AZ{|i az[|197|298", script.DoString(Calls).String);
		}

		[Test]
		public void LibraryResults_CoroutinesAllocateNothing()
		{
			// 312 and 40 bytes before.
			Budget("resume", "return function(n) local co = coroutine.create(function(x) while true do x = coroutine.yield(x) end end) "
				+ "for i = 1, n do local ok, v = coroutine.resume(co, i + 5000) end end", NoAllocation);
			Budget("resume_no_values", "return function(n) local co = coroutine.create(function() while true do coroutine.yield() end end) "
				+ "for i = 1, n do coroutine.resume(co) end end", NoAllocation);
			Budget("status", "return function(n) local co = coroutine.create(print) for i = 1, n do local s = coroutine.status(co) end end", NoAllocation);
		}

		[Test]
		public void LibraryResults_ResumeGivesWhatItGave()
		{
			AssertLog("true 1|true 2 3|true|true nil|true x nil|true 9|false cannot resume dead coroutine|false e|dead"
				+ "|true true 7|true 5|true 1|true a b|suspended|true running normal|false bad argument #1 to 'coroutine.resume' (coroutine expected, got number)|true 4",
				@"
				local c = coroutine
				local co = c.create(function(a) local b = c.yield(a) local d, e = c.yield(b, 3) c.yield() c.yield(nil) c.yield(d, e) return (c.yield()) end) local fail = c.create(function() error('e', 0) end)
				log(c.resume(co, 1)) log(c.resume(co, 2)) log(c.resume(co, 'x')) log(c.resume(co)) log(c.resume(co, 0)) c.resume(co) log(c.resume(co, 9)) log(c.resume(co, 1))
				log(c.resume(fail, 1)) log(c.status(fail))
				co = c.create(function() return pcall(c.yield) end) c.resume(co) log(c.resume(co, 7))
				co = c.create(c.yield) c.resume(co, 1) log(c.resume(co, 5))
				co = c.create(select) log(c.resume(co, '#', 1))
				co = c.create(function(...) return ... end) log(c.resume(co, 'a', 'b'))
				co = c.create(print) log(c.status(co))
				local outer outer = c.create(function() local inner = c.create(function() return c.status(outer) end) return c.status(outer), select(2, c.resume(inner)) end) log(c.resume(outer))
				log(pcall(c.resume, 1))
				co = c.create(function(x) return (c.yield(x)) end) c.resume(co, 1) log(c.resume(co, (function() return 4 end)()))
				");
		}

		[Test]
		public void AllocationBudget_TableConstructorOfNamedFields()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();
			Func<string, double> bytes = body =>
			{
				Script script = new Script();
				script.Options.RegisterVm = true;
				return AllocationBudgetTests.BytesPerIteration(AllocationBudgetTests.LuaLoop(script, "return function(n) for i = 1, n do local t = " + body + " end end"), 1000);
			};

			// As many entries as there are names, 2 at least: 4 at least before, in powers of two.
			double two = bytes("{ a = 1, b = 2 }"), entry = bytes("{ a = 1, b = 2, c = 3 }") - two;
			Assert.IsTrue(entry > 40 && entry < 60, "bytes of an entry: " + entry);
			Near(two, bytes("{ a = 1 }"), 1);
			Near(two + 3 * entry, bytes("{ a = 1, b = 2, c = 3, d = 4, e = 5 }"), 1);

			// The tables of a constructor get room for another key once one of them got one: 4 entries, not 2 and then 4.
			Near(two + 2 * entry, bytes("{ a = 1, b = 2 } t.c = 3"), 2);
		}

		// The NUnit of Unity's package has no AreEqual with a tolerance.
		static void Near(double expected, double bytes, double by)
		{
			Assert.IsTrue(Math.Abs(bytes - expected) <= by, "expected " + expected + " bytes, got " + bytes);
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

		[Lua52]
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

		[Lua52]
		[Test]
		public void Iteration_SameStepsAndErrorsAsTheLibraryFunctions()
		{
			AssertLog(IterationLog, IterationCases);
		}

		[Lua52]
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

		// ---------------------------------------------------------------------------------------------
		// table.unpack and table.sort move LuaValues.

		[Test]
		public void Unpack_AllocatesOneArray()
		{
			// Before: 248 bytes (a tuple, an array and a DynValue per string and for the table), 112, 128 and 208.
			Budget("unpack_3_strings", "local u, t = table.unpack, { 'a', 'b', 'c' }\nreturn function(n) for i = 1, n do local a, b, c = u(t) end end", 128);
			Budget("unpack_1_string", "local u, t = table.unpack, { 'a' }\nreturn function(n) for i = 1, n do local a, b, c = u(t) end end", NoAllocation);
			// Small integers have shared DynValues, so a tuple of them is the smaller one.
			Budget("unpack_3_small_integers", "local u, t = table.unpack, { 1, 2, 3 }\nreturn function(n) for i = 1, n do local a, b, c = u(t) end end", 88);
			// return 1, ... shares the code that reads such a tuple.
			Budget("return_value_and_varargs", "local function f(...) return 1, ... end\nreturn function(n) for i = 1, n do local a, b, c = f(2, 3) end end", 88);
		}

		[Test]
		public void Sort_ComparisonsAllocateNothing()
		{
			// 64 values, set anew each time. 3,848 bytes before without a comparator, 37,008 with a Lua one and
			// 53,528 with __lt: a DynValue per value, and an array and a DynValue per call. The sort
			// moves the values in the table itself; the 40 bytes are the table as an argument, and 40 more the comparator.
			const string Fill = "local t, u = {}, {} for j = 1, 64 do u[j] = 's' .. ((j * 37) % 64) end\n";
			const string Loop = "return function(n) for i = 1, n do for j = 1, 64 do t[j] = u[j] end table.sort(t";
			Budget("sort_64_strings", Fill + Loop + ") end end", 40);
			Budget("sort_64_numbers", "local t, u = {}, {} for j = 1, 64 do u[j] = (j * 37) % 64 + 0.5 end\n" + Loop + ") end end", 40);
			Budget("sort_64_strings_lua_comparator", Fill + "local function lt(a, b) return a < b end\n" + Loop + ", lt) end end", 80);
			Budget("sort_64_objects_lt_metamethod", "local mt = { __lt = function(a, b) return a.v < b.v end }\n"
				+ "local t, u = {}, {} for j = 1, 64 do u[j] = setmetatable({ v = (j * 37) % 64 }, mt) end\n" + Loop + ") end end", 40);
		}

		// A value for each character of a text of 50 million was an OutOfMemoryException of the host on a small heap.
		[EveryLuaVersion]
		[Test]
		public void StringByte_RefusesMoreResultsThanLuasStackHolds()
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				DynValue r = new Script(version).DoString(@"
					local s = ('x'):rep(1000005)
					local ok, e = pcall(string.byte, s, 1, -1)
					local ok2, e2 = pcall(function() return s:byte(5, -1) end)
					return tostring(ok) .. ' ' .. e .. '|' .. tostring(ok2) .. ' ' .. e2:match('[^:]*$') .. '|' .. select('#', s:byte(1, 300))");

				Assert.AreEqual("false stack overflow (string slice too long)|false  stack overflow (string slice too long)|300", r.String, version.ToString());
			}
		}

		// The log of the next test was recorded with a DynValue per element.

		[Lua52]
		[Test]
		public void Unpack_SameValuesOnEveryPath()
		{
			AssertLog("a 1.5 false nil table nil nil 6|x||p|2 3|nil nil x|p q r|1 p q r|3 p q r|4 p p q r|4 1 p q r"
				+ "|3 4 4|true p q r|true p q r|p q r|p q r|p q r|p p -1.5 true 1|p r nil|5 x-x|k|a b|c nil"
				+ "|3 p z y|false bad argument #1 to 'unpack' (table expected, got number)"
				+ "|false too many results to unpack",
				@"
				-- values and holes, one, none, a range, on every path a result can take
				local unpack = table.unpack
				local t = { 'a', 1.5, false, nil, { 1 }, n = 6 }
				local a, b, c, d, e, f, g = unpack(t, 1, 6)
				log(a, b, c, d, type(e), f, g, select('#', unpack(t, 1, 6)))
				log(unpack({ 'x' })) log(unpack({})) log((unpack({ 'p', 'q' }))) log(unpack({ 1, 2, 3, 4 }, 2, 3)) log(unpack({ 'x', 'y' }, -1, 1))
				local s = { 'p', 'q', 'r' }
				local function ret() return unpack(s) end
				local function ret1() return 1, unpack(s) end
				local function varargs(...) return select('#', ...), ... end
				log(ret()) log(ret1()) log(varargs(unpack(s))) log(varargs(unpack(s), unpack(s))) log(varargs(ret1()))
				log(#{ unpack(s) }, #{ unpack(s), unpack(s) }, #{ 1, ret() })
				log(pcall(unpack, s)) log(pcall(ret)) log(coroutine.wrap(ret)()) log(coroutine.wrap(unpack)(s)) log(coroutine.wrap(function() coroutine.yield(unpack(s)) end)())
				local x = unpack(s) local y = unpack(s) .. '' local z = setmetatable({}, { __index = unpack }) log(x, y, -unpack({ 1.5, 2 }), unpack(s) == 'p', unpack(s) and 1)
				local w = {} w[1], w[2], w[3], w[4] = unpack(s) log(w[1], w[3], w[4])
				w[unpack(s)] = 5 log(w.p, ('x'):rep(unpack({ 2, '-' })))
				for k in unpack({ next, { k = 1.5 }, nil }, 1, 3) do log(k) end
				local mt = setmetatable({ 'a', 'b', 'c' }, { __len = function() return 2 end, __index = function() return 'no' end }) log(unpack(mt)) log(unpack(mt, 3, 4))
				-- one table keeps its values when the other's are read before either is used
				log(varargs((unpack(s)), unpack({ 'z', 'y' })))
				fails(function() unpack(5) end) fails(function() unpack({}, 1, 1e7) end)
				");
		}

		[Test]
		public void Sort_SameOrderAndErrors()
		{
			// Lua 5.2.4 gives the same lines but for 1e+300 and 'string.rep'.
			AssertLog("-2,0,1.5,3,3,1e+300|,B,a10,a9,b|3,2,1|ccc,bb,a|1,2,3|v1,v2,v3|v1,v2,v3|v1|2,2|2,3| one"
				+ "|false attempt to compare string with number|false attempt to compare two table values|false attempt to compare nil with number"
				+ "|true nil|false own"
				+ "|false bad argument #2 to 'sort' (function expected, got number)"
				+ "|false attempt to compare nil with number|true nil"
				+ "|false bad argument #2 to 'rep' (number expected, got string)|1,2|false",
				@"
				local function sorted(t, lt) table.sort(t, lt) for i = 1, #t do t[i] = tostring(t[i]) end return table.concat(t, ',') end
				log(sorted({ 3, 1.5, -2, 1e300, 0, 3 })) log(sorted({ 'b', 'B', '', 'a10', 'a9' }))
				log(sorted({ 3, 1, 2 }, function(a, b) return a > b end))
				log(sorted({ 'bb', 'a', 'ccc' }, function(a, b) return #a > #b, 'ignored' end))
				log(sorted({ 3, 1, 2 }, math.max == nil and 1 or function(a, b) if a < b then return 'yes' end end))
				local mlt = { __lt = function(a, b) return a.v < b.v end, __tostring = function(a) return 'v' .. a.v end }
				local function V(v) return setmetatable({ v = v }, mlt) end
				log(sorted({ V(3), V(1), V(2) }))
				-- a callable table as __lt, and a C# function
				local called = setmetatable({}, { __call = function(self, a, b) return a.v < b.v end })
				mlt.__lt = called log(sorted({ V(3), V(1), V(2) }))
				mlt.__lt = rawequal log(sorted({ V(1) }))
				log(sorted({ 2, 2 }, rawequal == nil and 1 or function() return false end))
				log(sorted(setmetatable({ 3, 2, 1 }, { __len = function() return 2 end })))
				log(sorted({}), sorted({ 'one' }))
				fails(function() table.sort({ 1, 'a' }) end) fails(function() table.sort({ {}, {} }) end) fails(function() table.sort({ 1, nil, 3 }) end)
				fails(function() table.sort({ 1, 2, 3 }, function() return true end) end)
				fails(function() table.sort({ 1, 2, 3 }, function() error('own', 0) end) end)
				fails(function() table.sort({ 1, 2 }, 5) end) fails(function() table.sort(setmetatable({ 1, 2 }, { __len = function() return 3 end })) end)
				fails(function() table.sort({ 1, 2, 3 }, rawequal) end) fails(function() table.sort({ 'a', 'b' }, string.rep) end)
				-- sorting inside a coroutine; the comparator cannot yield
				log(coroutine.wrap(function() return sorted({ 2, 1 }, function(a, b) return a < b end) end)())
				log(coroutine.wrap(function() return (pcall(table.sort, { 2, 1 }, function(a, b) coroutine.yield() end)) end)())
				");
		}

		[Test]
		public void Sort_TypeMetatableWithLessThanIsNotAsked()
		{
			// As the < operator (lua_lessthan): two numbers or two strings compare as such, whatever the __lt a
			// host gave their type.
			Script script = new Script(CoreModules.Preset_Complete);
			Table reversed = script.DoString("return { __lt = function(a, b) return string.byte(a) > string.byte(b) end }").Table;
			script.SetTypeMetatable(DataType.String, reversed);
			script.SetTypeMetatable(DataType.Number, script.DoString("return { __lt = function(a, b) return 0 - a < 0 - b end }").Table);
			Assert.AreEqual("abc123true", script.DoString("local t, u = { 'a', 'c', 'b' }, { 1, 3, 2 } table.sort(t) table.sort(u) return table.concat(t) .. table.concat(u) .. tostring('a' < 'b')").String);
		}

		[Test]
		public void Sort_CSharpComparatorAndHostCalls()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			script.Globals["less"] = DynValue.NewCallback((ctx, args) => DynValue.NewBoolean(args[0].Number < args[1].Number));
			Assert.AreEqual("1 1.5 2 3", script.DoString("local t = { 3, 1, 2, 1.5 } table.sort(t, less) return table.concat(t, ' ')").String);

			// From C#, unpack gives an ordinary tuple of DynValues, and sort no value.
			DynValue list = script.DoString("return { 'b', 'a' }");
			DynValue table = script.Globals.Get("table");
			Assert.IsTrue(script.Call(table.Table.Get("sort"), list).IsVoid());
			DynValue values = script.Call(table.Table.Get("unpack"), list);
			Assert.AreEqual(DataType.Tuple, values.Type);
			Assert.AreEqual("a", values.Tuple[0].String);
			Assert.AreEqual("b", values.Tuple[1].String);
			Assert.AreEqual("a", script.Call(script.DoString("return function(t) return table.unpack(t) end"), list).Tuple[0].String);
		}

		// ---------------------------------------------------------------------------------------------
		// gsub with a function or a table passes captures and takes results as LuaValues.

		// The builder is the script's own.
		[Test]
		public void Text_ConcatRepAndCharAllocateTheirResultOnly()
		{
			Budget("concat_separator", "local t = { 'a', 'b', 'c' }\nreturn function(n) for i = 1, n do local s = table.concat(t, ',') end end", 32);
			Budget("rep", "return function(n) for i = 1, n do local s = ('ab'):rep(3) end end", 40);
			Budget("char", "return function(n) for i = 1, n do local s = string.char(72, 105) end end", 32);
			Budget("char_one", "return function(n) for i = 1, n do local s = string.char(65) end end", 0);
			Budget("remove", "local t = {}\nreturn function(n) for i = 1, n do t[1] = i table.remove(t) end end", 0);
		}

		[Test]
		public void GMatch_ALoopAllocatesTheFunctionAndItsStateOnly()
		{
			// Before: 232, with a delegate that no loop calls and a DynValue around the function. Stack code calls the delegate.
			Budget("gmatch_loop", "return function(n) for i = 1, n do for w in ('ab'):gmatch('a') do end end end", Script.DefaultOptions.RegisterVm ? 144 : 352);
		}

		// Whoever calls the iterator otherwise gets the delegate, also when a host has given the function other data.
		[Test]
		public void GMatch_TheIteratorWorksForEverybody()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			AssertLog("a b c nil|true a true b|a b|a b c|1 2", @"
				local f = ('a b c'):gmatch('%a') log(f(), f(), f(), f())
				local g = ('a b'):gmatch('%a') local ok, x = pcall(g) local ok2, y = pcall(g) log(ok, x, ok2, y)
				local h = coroutine.wrap(('a b'):gmatch('%a')) log(h(), 'b')
				local t = {} for w in ('a b c'):gmatch('%a') do t[#t + 1] = w end log(table.concat(t, ' '))
				local k, v = ('1=2'):gmatch('(%d)=(%d)')() log(k, v)");

			DynValue iterator = script.DoString("return ('a b c'):gmatch('%a')");
			Assert.AreEqual("a", script.Call(iterator).String);
			iterator.Callback.AdditionalData = "of the host";
			Assert.AreEqual("b", script.Call(iterator).String);
			script.Globals["it"] = iterator;
			Assert.AreEqual("c", script.DoString("local s = '' for w in it do s = s .. w end return s").String);
			Assert.AreEqual("of the host", iterator.Callback.AdditionalData);
			Assert.IsNotNull(iterator.Callback.ClrCallback);
			Assert.Greater(script.MeasureMemory(), 0);
		}

		// The builder of one call is not that of the call inside it, nor of the call after an error.
		[Test]
		public void Text_TheBuilderIsUsedByOneCallAtATime()
		{
			AssertLog("a,b|x-y|false|1;2|abab|ab 10000", @"
				log(table.concat({ 'a', 'b' }, ',')) log(table.concat({ 'x', 'y' }, '-'))
				log((pcall(table.concat, { 'left', {} }))) log(table.concat({ 1, 2 }, ';')) log(('ab'):rep(2))
				log(string.char(97, 98), #('ab'):rep(5000))");

			Script script = new Script();
			int asked = 0;
			script.Options.InterruptHandler = n => { asked++; Assert.AreEqual("1,2", script.DoString("return table.concat({ 1, 2 }, ',')").String); return false; };
			Assert.IsTrue(script.DoString("local t = {} for i = 1, 60000 do t[i] = 'ab' end return table.concat(t) == ('ab'):rep(60000)").Boolean);
			Assert.Greater(asked, 5);
		}

		[Test]
		public void Gsub_FunctionCallsAllocateTheCapturesOnly()
		{
			// The capture strings, gsub's arguments, buffer, result and its tuple are left. Before: 536 bytes
			// (two calls: an array, a DynValue per capture and one for the result), 648 and 424.
			Budget("gsub_function_1_capture", "local function r(w) return w end\nreturn function(n) for i = 1, n do local s = string.gsub('hello world', '%a+', r) end end", 312);
			Budget("gsub_function_2_captures", "local function r(k, v) return v end\nreturn function(n) for i = 1, n do local s = string.gsub('a=b c=d', '(%a)=(%a)', r) end end", 328);
			Budget("gsub_table", "local r = { hello = 'x' }\nreturn function(n) for i = 1, n do local s = string.gsub('hello world', '%a+', r) end end", 304);
		}

		[Lua52]
		[Test]
		public void Gsub_SameReplacementsAndErrors()
		{
			// Recorded with a DynValue array per call; Lua 5.2.4 gives the same lines.
			AssertLog("<hello> <world> 2|1anil 2bnil 2|4abcdef 1|5abcdef 1|1a2b3 3|1.53 2|abc 3"
				+ "|false invalid replacement value (a boolean)|false invalid replacement value (a table)"
				+ "|false own|aabb 2|ab 2|AB 2|9798 2|aa.b 2|1 0.5 c 3|xaby 3|no 1"
				+ "|false invalid replacement value (a table)|p1 q2|a!b! 2|false",
				@"
				log(string.gsub('hello world', '%a+', function(w) return '<' .. w .. '>' end))
				log(string.gsub('a=1 b=2', '(%a)=(%d)', function(k, v, x) return v .. k .. tostring(x) end))
				log(string.gsub('abcdef', '(a)(b)(c)(d)', function(...) return select('#', ...) .. table.concat({ ... }) end))
				log(string.gsub('abcdef', '(a)(b)(c)(d)(e)', function(...) return select('#', ...) .. table.concat({ ... }) end))
				log(string.gsub('ab', '()', function(p) return p end)) log(string.gsub('ab', '()(.)', function(p, c) return p * 1.5, c end))
				-- nil, false, no value, true, a table; the first of several values
				log(string.gsub('abc', '.', function(c) if c == 'a' then return nil elseif c == 'b' then return false end end))
				fails(function() string.gsub('a', '.', function() return true end) end) fails(function() string.gsub('a', '.', function() return {} end) end)
				fails(function() string.gsub('a', '.', function() error('own', 0) end) end)
				log(string.gsub('ab', '.', function(c) return c .. c, 'ignored' end)) log(string.gsub('ab', '.', function(...) return ... end))
				-- library functions, and nested gsub and match calls
				log(string.gsub('ab', '.', string.upper)) log(string.gsub('ab', '(.)', string.byte)) log(string.gsub('a.b', '%a', function(c) return (c:gsub('a', function() return c:rep(2) end)) end))
				-- tables: string and position keys, __index
				log(string.gsub('a b c', '%a', { a = 1, b = 0.5, c = false })) log(string.gsub('ab', '()', { 'x', [3] = 'y' })) log(string.gsub('a', '.', setmetatable({}, { __index = function() return 'no' end })))
				fails(function() string.gsub('a', '.', { a = {} }) end)
				-- captures kept by the function stay as they were
				local kept = {} string.gsub('p1 q2', '(%a)(%d)', function(a, b) kept[#kept + 1] = function() return a .. b end end) log(kept[1](), kept[2]())
				-- in a coroutine; the function cannot yield
				log(coroutine.wrap(function() return string.gsub('ab', '.', function(c) return c .. '!' end) end)()) log(coroutine.wrap(function() return (pcall(string.gsub, 'a', '.', function() coroutine.yield() end)) end)())
				");
		}
	}
}
