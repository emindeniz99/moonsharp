using System;
using System.Linq;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Script.MemoryLimit: a script that holds too much gets an error it can catch, one that only makes garbage
	/// runs on, and MeasureMemory counts what the script can reach, once.
	/// </summary>
	[TestFixture]
	[EveryLuaVersion]
	public class MemoryLimitTests
	{
		const long MB = 1024 * 1024;
		const long Limit = 4 * MB;

		static Script Limited(long limit = Limit)
		{
			Script s = new Script(CoreModules.Preset_Complete).AllowingDumps();
			s.Options.DebugPrint = text => { };
			s.MemoryLimit = limit;
			return s;
		}

		// Each script needs far more than the limit, in one way.
		static void AssertStopped(string code, bool frees = true, bool stackCode = false)
		{
			Script s = Limited();

			if (stackCode)
				s.Options.RegisterVm = false;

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
			// lists of numbers, which get their size from the constructor
			AssertStopped("held = {} for i = 1, 1e7 do held[#held + 1] = { " + string.Join(", ", Enumerable.Range(1, 200)) + " } end");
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
			AssertStopped("local s = ('x'):rep(1e6) local t = {} held = t for i = 1, 1000 do t[i] = { s:find('(x(x+))') } end");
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
		public void MemoryLimit_StringsOfAHostFunctionWithSeveralResults()
		{
			foreach (string call in new[] { "local ok, a = two() t[i] = a", "t[i] = { two() }", "local ok, a, b = pcall(two) assert(ok, a) t[i] = b" })
			{
				Script s = Limited();
				s.Globals["two"] = DynValue.NewCallback((c, a) => c.Return(1, new string('x', 100000)));
				Assert.Throws<ScriptRuntimeException>(() => s.DoString("local t = {} held = t for i = 1, 200 do " + call + " end"), call);
			}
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

		// An expression for every library function that gives a new string: i is the round, s has 20,000 characters.
		static readonly Dictionary<string, string> StringMakers = new Dictionary<string, string>
		{
			{ "string.rep", "('x'):rep(20000)" },
			{ "string.format", "('%s%d'):format(s, i)" },
			{ "string.gsub", "(s:gsub('x', 'y', 1))" },
			{ "string.find", "select(3, s:find('x(x+)'))" },
			{ "string.match", "s:match('x(x+)')" },
			{ "string.gmatch", "s:gmatch('x(x+)')()" },
			{ "string.sub", "s:sub(2)" },
			{ "string.char", "string.char(65, 66, 67, i % 200)" },
			{ "string.reverse", "s:reverse()" },
			{ "string.upper", "s:upper()" },
			{ "string.lower", "upper:lower()" },
			{ "string.dump", "string.dump(f)" },
			{ "table.concat", "table.concat({ s, i })" },
			{ "tostring", "tostring(i + 0.123456)" },
			{ "os.date", "os.date('%c %c %c', i)" },
			{ "json.parse", "json.parse(document)[1]" },
			{ "json.serialize", "json.serialize({ s })" },
			{ "int64.tostring", "int64.tostring(i)" },
			{ "uint64.tostring", "uint64.tostring(i)" },
			{ "dynamic.eval", "dynamic.eval(quoted)" },
			{ "debug.traceback", "debug.traceback(s)" },
			{ "debug.getinfo", "debug.getinfo(named).short_src" },
			{ "load", "select(2, load('x = = ' .. s))" },
			{ "loadsafe", "select(2, loadsafe('x = = ' .. s))" },
			{ "loadstring", "select(2, loadstring('x = = ' .. s))" },
			{ "error", "select(2, pcall(error, s, 2))" },
			{ "pcall", "select(2, pcall(string.upper, s))" },
			{ "xpcall", "select(2, xpcall(f, string.reverse, s))" },
			{ "assert", "select(2, pcall(assert, false, s .. i))" },
			{ "coroutine.wrap", "coroutine.wrap(string.upper)(s)" },
			{ "coroutine.resume", "select(2, coroutine.resume(coroutine.create(string.upper), s))" },
			// written in Lua or by the VM
			{ "a concatenation", "s .. i" },
			{ "a metamethod", "tostring(setmetatable({}, { __tostring = function() return s .. i end }))" },
			{ "a message", "select(2, pcall(function() error(s) end))" },
			{ "a message handler", "select(2, xpcall(function() error('x') end, function(m) return debug.traceback(s) end))" },
			{ "a C# function", "host(s)" },
		};

		// The others give no string, one of a fixed set, one that they got, or an error's.
		static readonly string[] NoStringMakers = (@"__require_clr_impl collectgarbage dofile getmetatable ipairs loadfile loadfilesafe next pack pairs print
			rawequal rawget rawlen rawset require select setmetatable tonumber type unpack
			coroutine.create coroutine.running coroutine.status coroutine.yield
			debug.debug debug.getlocal debug.getmetatable debug.getregistry debug.getupvalue debug.getuservalue debug.setlocal debug.setmetatable debug.setupvalue debug.setuservalue
			debug.upvalueid debug.upvaluejoin dynamic.prepare json.emptyarray json.isemptyarray json.isnull json.null
			os.clock os.difftime os.execute os.exit os.getenv os.remove os.rename os.setlocale os.time os.tmpname
			string.byte string.contains string.endsWith string.len string.startsWith string.unicode
			table.insert table.maxn table.pack table.remove table.sort table.unpack").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

		[Lua52]
		[Test]
		public void MemoryLimit_EveryNewStringOfTheLibraryCounts()
		{
			foreach (KeyValuePair<string, string> maker in StringMakers)
			{
				Script s = new Script(CoreModules.Preset_Complete | CoreModules.Int64);
				s.Globals["host"] = (Func<string, string>)(text => text.Substring(1));

				// The table has its size already, so that only the strings are new.
				s.DoString(@"
					s = ('x'):rep(20000) upper = s:upper()
					document, quoted = '[' .. string.char(34) .. s .. string.char(34) .. ']', string.char(34) .. s .. string.char(34) .. ' .. 1'
					named = load('return 1', '@' .. s)
					f = function(m) error(m, 0) end
					t = {} for i = 1, 100000 do t[i] = true end");
				// A caught message is "not enough memory" when it does not fit, and the loop goes on: 100 times, because
				// each time measures all that the script holds.
				DynValue loop = s.LoadString(@"
					local caught = 0
					return pcall(function()
						for i = 1, 100000 do
							t[i] = " + maker.Value + @"
							if t[i] == 'not enough memory' then
								caught = caught + 1
								if caught == 100 then return t[i] end
							end
						end
						return 'not stopped'
					end)");
				s.MemoryLimit = s.MeasureMemory() + MB;

				StringAssert.EndsWith("not enough memory", s.Call(loop).Tuple[1].String, maker.Key);

				Assert.Less(s.MeasureMemory(), s.MemoryLimit + s.MemoryLimit / 4, maker.Key);
			}
		}

		[Lua52]
		[Test]
		public void MemoryLimit_EveryLibraryFunctionIsSorted()
		{
			// Whoever adds a function says here whether it makes strings; one that does needs a loop above.
			DynValue names = new Script(CoreModules.Preset_Complete | CoreModules.Int64).DoString(@"
				local names = {}
				for module, t in pairs(_G) do
					if type(t) == 'function' then names[#names + 1] = module end
					if type(t) == 'table' and module ~= '_G' and module ~= 'package' then
						for name, f in pairs(t) do if type(f) == 'function' then names[#names + 1] = module .. '.' .. name end end
					end
				end
				return table.concat(names, ' ')");

			foreach (string name in names.String.Split(' '))
			{
				bool isNumeric = name.StartsWith("math.") || name.StartsWith("bit32.") || (name.Contains("int64.") && !name.EndsWith("tostring"));

				// io reads files, which the test cannot rely on; its results go through the VM like those of a C# function.
				Assert.IsTrue(isNumeric || name.StartsWith("io.") || StringMakers.ContainsKey(name) || Array.IndexOf(NoStringMakers, name) >= 0, name);
			}
		}

		[Lua52]
		[Test]
		public void MemoryLimit_AStringThatTheScriptHoldsCostsNothing()
		{
			// 2.4 of 4 MB are held: a second one would not fit, and no expression makes one.
			foreach (string same in new[] {
				"rawget(t, 1)", "select(2, next(t))", "table.unpack(t)", "select(1, s, 2)", "(function(...) return (select(2, ...)) end)(1, s)", "tostring(s)", "s:sub(1)", "s:sub(1, -1)", "string.sub(s, -1e9)",
				"s:match('.*')", "s:match('x*')", "select(2, pcall(rawget, t, 1))", "assert(s)", "s .. ''", "'' .. s", "host(s)", "other()", "coroutine.wrap(function() return s end)()",
				"select(2, pcall(error, s, 0))", "select(2, pcall(function() error(s, 0) end))", "table.remove({ s })", "getmetatable(setmetatable({}, { __metatable = s }))", "select(2, coroutine.resume(coroutine.create(error), s, 0))",
			})
			{
				Script s = Limited();
				s.Globals["host"] = (Func<string, string>)(text => text);
				s.Globals["other"] = DynValue.NewCallback((c, a) => c.GetScript().Globals.Get("s"));
				s.DoString("s = ('x'):rep(12e5) t = { s }");
				Assert.AreEqual(1200000, s.DoString("local v for i = 1, 20 do v = " + same + " end return #v").Number, same);
			}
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

		// A function or a userdata that a C# function returns is an object as well. Nothing counted them, so a table
		// of them held several times the limit before the next measurement: its slots are 24 bytes each.
		[Test]
		public void MemoryLimit_FunctionsAndUserDataThatACSharpFunctionReturns()
		{
			var over = new List<string>();

			foreach (string make in new[] {
				"('ab'):gmatch('.')",
				"json.null()",
				"host()",
				"select(2, hosts())",
				"select(2, pcall(json.null))",
			})
			{
				Script s = Limited();
				s.Globals["host"] = DynValue.NewCallback((c, a) => MoonSharp.Interpreter.Serialization.Json.JsonNull.Create());
				s.Globals["hosts"] = DynValue.NewCallback((c, a) => DynValue.NewTuple(DynValue.True, MoonSharp.Interpreter.Serialization.Json.JsonNull.Create()));
				DynValue r = s.DoString("return pcall(function() local t = {} held = t for i = 1, 1e7 do t[i] = " + make + " end end)");
				Assert.IsFalse(r.Tuple[0].Boolean, make + " did not fail");
				StringAssert.EndsWith("not enough memory", r.Tuple[1].String, make);

				if (s.MeasureMemory() >= Limit + Limit / 4)
					over.Add(make + " holds " + s.MeasureMemory());
			}

			Assert.AreEqual("", string.Join("; ", over.ToArray()));
		}

		// A load that failed kept its text and what it was charged for it, for as long as the Script lived: after
		// enough of them the Script refused everything.
		[Test]
		public void MemoryLimit_ALoadThatFailsKeepsNothing()
		{
			Script s = Limited();
			string bad = "return '" + new string('x', 100000) + "' +"; // 200 KB as text
			string name = new string('n', 50000);
			var dump = new System.IO.MemoryStream();
			Script other = new Script();
			other.Dump(other.LoadString("return 1"), dump);
			byte[] notADump = new byte[dump.Length / 2]; // cut off
			Array.Copy(dump.ToArray(), notADump, notADump.Length);
			s.Globals["bad"] = bad;
			s.Globals["name"] = name;
			int sources = s.SourceCodeCount;
			long before = s.MeasureMemory();

			// 100 times the limit in all
			for (int i = 0; i < 1000; i++)
			{
				Assert.Throws<SyntaxErrorException>(() => s.LoadString(bad, null, name), "load " + i);
				Assert.Throws<SyntaxErrorException>(() => s.LoadFunction("function() " + bad + " end", null, name), "function " + i);
				Assert.Throws<SyntaxErrorException>(() => s.LoadStream(new System.IO.MemoryStream(notADump), null, name), "dump " + i);
			}

			Assert.AreEqual(1000, s.DoString("local n = 0 for i = 1, 1000 do if not load(bad, name) then n = n + 1 end end return n").Number);
			Assert.AreEqual(sources + 1, s.SourceCodeCount);
			// the chunk above stays, and each failed load would be 200 KB
			Assert.IsTrue(s.MeasureMemory() < before + 16384, "holds " + (s.MeasureMemory() - before) + " bytes more");

			// loads that the limit stops: each chunk is 2.4 MB, and the first one stays
			s.Globals["big"] = new string(' ', 1200000);
			DynValue r = s.DoString("local t, m = {} for i = 1, 5 do local ok, f, e = pcall(load, big) if ok and f then t[#t + 1] = f else m = e or f end end return #t, m");
			Assert.AreEqual(1, r.Tuple[0].Number);
			StringAssert.Contains("not enough memory", r.Tuple[1].String);
			s.Globals["big"] = DynValue.Nil;
			long more = s.MeasureMemory() - before - 2400000;
			Assert.IsTrue(more < 65536, "holds " + more + " bytes more");
			Assert.AreEqual(1000, s.DoString("local t = {} for i = 1, 1000 do t[i] = {} end return #t").Number);
		}

		// The lines of a source are made for whoever asks for them, a debugger or GetCodeSnippet, and are the
		// script's memory then: 24 bytes and its characters for each line, and the array.
		[Test]
		public void MemoryLimit_TheLinesOfASourceAreCountedWhenTheyAreMade()
		{
			Script s = Limited();
			DynValue function = s.LoadString(new System.Text.StringBuilder().Insert(0, "-- 10 chars\n", 1000).ToString(), null, "lines");
			s.Globals["held"] = function;
			long before = s.MeasureMemory();
			string[] lines = s.GetSourceCode(s.SourceCodeCount - 1).Lines;

			Assert.AreEqual(1002, lines.Length);
			long expected = 24 + 8 * 1002 + 1000 * (24 + 2 * 11) + (24 + 2 * lines[0].Length) + 24;
			Assert.AreEqual(expected, s.MeasureMemory() - before);
			Assert.AreSame(lines, s.GetSourceCode(s.SourceCodeCount - 1).Lines);
			Assert.AreEqual(expected, s.MeasureMemory() - before);

			// 5 million lines in 10 MB of text are 240 MB as strings: over any limit that the text fits in
			s = Limited(64 * MB);
			s.Globals["held"] = s.LoadString(new System.Text.StringBuilder().Insert(0, " \n", 5000000).ToString(), null, "lines");
			Debugging.SourceCode source = s.GetSourceCode(s.SourceCodeCount - 1);
			ScriptRuntimeException e = Assert.Throws<ScriptRuntimeException>(() => GC.KeepAlive(source.Lines));
			StringAssert.EndsWith("not enough memory", e.Message);
			Assert.IsTrue(s.MeasureMemory() < 64 * MB);
		}

		// Nothing in the engine reads the text after a load, so ASCII is held as bytes and is a string again for who asks.
		[Test]
		public void MemoryLimit_ATextOfAsciiIsHeldAsBytes()
		{
			foreach (string end in new[] { "", "\u007f", "\u0080", "\u00e9", "\ud83d\ude00", ((char)0xd83d).ToString() })
			{
				bool ascii = end.Length == 0 || end[0] < 128;
				string code = new System.Text.StringBuilder().Insert(0, "-- ten chars\n", 10000).ToString() + "error('x') -- " + end;
				Script s = Limited();
				long before = s.MeasureMemory();
				DynValue function = s.LoadString(code, null, "text");
				s.Globals["held"] = function;
				long held = s.MeasureMemory() - before;
				Assert.Less(Math.Abs((ascii ? 1 : 2) * code.Length - held), 5000, end);

				Debugging.SourceCode source = s.GetSourceCode(s.SourceCodeCount - 1);
				string text = source.Code;
				Assert.AreEqual(code, text);
				Assert.AreSame(text, source.Code);
				Assert.AreEqual(held, s.MeasureMemory() - before); // the string is of who asked
				ScriptRuntimeException e = Assert.Throws<ScriptRuntimeException>(() => s.Call(function));
				Assert.AreEqual("text:(10001,5-10): x", e.DecoratedMessage);
				Assert.AreEqual("error('x') -- " + end, source.Lines[10001]);
				GC.KeepAlive(text);
			}
		}

		// Every load split its source into lines before it compiled it, and charged the text once more for them:
		// 10 MB of text in 5 million lines took 240 MB under a limit of 64 MB, and ended a host with a hard cap.
		[Test]
		public void MemoryLimit_ALoadDoesNotMakeTheLinesOfItsSource()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();
			Script s = Limited(64 * MB);
			string code = new System.Text.StringBuilder().Insert(0, " \n", 5000000).ToString();
			long before = AllocationBudgetTests.AllocatedBytes();
			s.LoadString(code, null, "lines");
			long allocated = AllocationBudgetTests.AllocatedBytes() - before;
			Assert.IsTrue(allocated < code.Length + 1 * MB, "allocated " + allocated); // the text as bytes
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
			// a call of a function with a fixed number of parameters, which has a way of its own in register code
			AssertStopped("local function f(f, n) " + string.Concat(Enumerable.Repeat("local a, b, c, d, e, g, h, i, j, k ", 18)) + " if n == 0 then return 0 end local r = f(f, n - 1) return r end f(f, 1500)");
			// the values of an argument list wait on the stack while its next argument runs
			AssertStopped(@"local t = {} held = t for i = 1, 1000 do t[i] = i + 0.5 end
				local function v(...) return ... end
				local function f(n) if n > 0 then v(v(table.unpack(t)), f(n - 1)) end end f(5000)", stackCode: true); // register code keeps one value of the first call
			AssertStopped(@"local s = ('x'):rep(10000)
				local function v() end
				local function f(n) if n > 0 then v(s:byte(1, -1), f(n - 1)) end end f(5000)", stackCode: true); // register code keeps one value of the first call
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
			// a chunk counts while something holds one of its functions
			AssertStopped("held = {} for i = 1, 1e6 do held[i] = load('return ' .. i) end");
			AssertStopped("local d = string.dump(function() local t = {} t.a = 1 t.b = 2 t.c = 3 return t end) held = {} for i = 1, 1e6 do held[i] = load(d) end");

			// Not after that. 3,000 times this chunk are 20 MB.
			Script s = Limited();
			Assert.AreEqual(3000, s.DoString("local n = 0 for i = 1, 3000 do local f = load('local x = 1 ' .. ('x = x + 1 '):rep(20) .. 'return x') if f() == 21 then n = n + 1 end end return n").Number);
			Assert.Less(s.MeasureMemory(), Limit / 2);

			// The Script keeps the name of every chunk. That counts too, so a script that loads forever still ends.
			AssertStopped("for i = 1, 1e6 do load('return ' .. i) end", false);
			AssertStopped("local s = ('x'):rep(1000) load(function() return s end)");
		}

		// The strings in the code of a chunk are another copy of a part of its text, which is held as bytes: 100 KB.
		[Test]
		public void MemoryLimit_TheConstantsAndNamesOfAChunkAreCounted()
		{
			const string text = "('x'):rep(100000)"; // 200 KB
			AssertAbout(20 * 300000, "held = {} for i = 1, 20 do held[i] = load('return \"' .. i .. " + text + " .. '\"') end");
			AssertAbout(20 * 300000, "held = {} for i = 1, 20 do held[i] = load(" + text + " .. i .. ' = 1') end");
			AssertAbout(20 * 300000, "held = {} for i = 1, 20 do held[i] = load('return a.' .. " + text + " .. i) end");
			// the constant of the dump; the chunk that was dumped is gone, with its text and its constant
			AssertAbout(200000, "local s = " + text + " local d = string.dump(load('return \"' .. s .. '\"')) s = nil held = load(d)");
			// the script holds the constant itself, once with its chunk and once without
			AssertAbout(300000, "chunk = load('return \"' .. " + text + " .. '\"') held = chunk()");
			AssertAbout(200000, "held = load('return \"' .. " + text + " .. '\"')()");
		}

		public class Texts
		{
			static int s_Made;
			static string Make() { return new string('s', 100000) + s_Made++; }
			public string Text { get { return Make(); } }
			public string this[int i] { get { return Make(); } }
			public Dictionary<string, int> Map { get { return new Dictionary<string, int> { { Make(), 1 } }; } }
		}

		// What a C# function returned was counted, but not a string that a property gave or that C# put into a table.
		[Test]
		public void MemoryLimit_StringsFromCSharpAreCounted()
		{
			UserData.RegisterType<Texts>(InteropAccessMode.Reflection);

			foreach (string value in new[] { "o.Text", "o[1]", "o.Map", "list()", "named()" })
			{
				Script s = Limited();
				s.Globals["o"] = new Texts();
				s.Globals["list"] = DynValue.NewCallback((c, a) => DynValue.NewTable(c.GetScript(), DynValue.NewString(new Texts().Text)));
				s.Globals["named"] = DynValue.NewCallback((c, a) => { var t = new Table(c.GetScript()); t["x"] = new Texts().Text; return DynValue.NewTable(t); });
				// 60 MB
				DynValue r = s.DoString("held = {} return pcall(function() for i = 1, 300 do held[i] = " + value + " end end)");
				Assert.IsFalse(r.ToScalar().Boolean, value);
				StringAssert.Contains("not enough memory", r.Tuple[1].String);
				Assert.Less(s.MeasureMemory(), Limit + Limit / 4, value);
				// garbage is no reason to stop
				Assert.AreEqual(300, s.DoString("held = nil local n = 0 for i = 1, 300 do local v = " + value + " n = n + 1 end return n").Number, value);
			}
		}

		// Each place in the code with { [s] = v } kept the first s it saw.
		[Test]
		public void MemoryLimit_CodeKeepsNoKeysOfTheScript()
		{
			Script s = Limited();
			s.DoString("code = {} for i = 1, 200 do code[i] = 'do local t = { [key(' .. i .. ')] = 1 } end ' end code = load(table.concat(code)) function key(i) return ('x'):rep(100000) .. i end");
			long before = GC.GetTotalMemory(true);
			s.DoString("code()");
			// 40 MB of keys
			Assert.Less(GC.GetTotalMemory(true) - before, 15 * MB);
		}

		// The names of a load that failed stayed for as long as the Script, and no measurement found them.
		[Test]
		public void MemoryLimit_AFailedLoadKeepsNoNames()
		{
			Script s = Limited();
			s.DoString("old = 1 function make(i) return ('n'):rep(100000) .. i end");
			long before = GC.GetTotalMemory(true);
			s.DoString("for i = 1, 200 do assert(not load(make(i))) assert(not pcall(dynamic.eval, make(i) .. ' 1')) dynamic.eval(make(i)) end");

			for (int i = 0; i < 200; i++)
				s.CheckString(new string('n', 100000) + i + " = 1");

			// 160 MB of names under a limit of 4 MB
			Assert.Less(GC.GetTotalMemory(true) - before, 30 * MB);
			// many short ones, so that the table of names grows and shrinks; it still finds those it had
			s.MemoryLimit = 0;
			s.DoString("local t = {} for i = 1, 5000 do t[i] = 'n' .. i end t = table.concat(t, ' = 1 ') assert(not load(t)) assert(not load(t))");
			Assert.AreEqual(6, s.DoString("local n1, new = 2, 3 return old + n1 + new").Number);

			AssertStopped("held = {} for i = 1, 1e6 do held[i] = load('return a' .. i) end");
		}

		// The context of a C# function's call is used again by the next call at its depth. Until then it kept the last
		// function, and an iterator of gmatch keeps its text: one text for each depth, which no measurement found.
		[Test]
		public void MemoryLimit_AnIteratorThatIsDoneKeepsNoText()
		{
			Script s = Limited();
			var texts = new List<WeakReference>();
			s.Globals["seen"] = DynValue.NewCallback((c, a) => { texts.Add(new WeakReference(a[0].String)); return DynValue.Void; });
			s.Globals["alive"] = (Func<double>)(() => { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return texts.FindAll(t => t.IsAlive).Count; });
			double alive = s.DoString(@"
				local function at(depth, text)
					if depth > 0 then local r = at(depth - 1, text) return r end
					seen(text)
					for a in text:gmatch('^y') do end
				end
				for i = 60, 1, -1 do at(i * 12, ('x'):rep(100000) .. i) end
				return alive()").Number;
			// 60 texts of 200 KB under a limit of 4 MB
			Assert.Less(alive, 30);
		}

		// What a C# function at that depth used stayed for good and counted: 0.3 MB for 5,000 levels, 3 MB for 50,000.
		[Test]
		public void MemoryLimit_ADeepRecursionLeavesNothing()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.MemoryLimit = 100 * MB;
			s.DoString("function f(n) if n == 0 then return 0 end return 1 + tonumber(f(n - 1)) end f(10)");
			DynValue call = s.LoadString("return f(20000)");
			long before = s.MeasureMemory();
			Assert.AreEqual(20000, s.Call(call).Number);
			Assert.Less(s.MeasureMemory() - before, 10000);
		}

		// A coroutine that waits holds what its variables hold and not the last text that a C# function gave it. Without a
		// memory limit: a measurement would let go of more.
		[Test]
		public void Coroutine_AWaitKeepsNoTextOfACSharpFunction()
		{
			foreach (bool registers in new[] { true, false })
			{
				foreach (string body in new[] { "pcall(load(text())) coroutine.yield()", "load(text()) coroutine.yield()", "text() coroutine.yield()",
					"pcall(text) coroutine.yield()", "pcall(string.len, text()) coroutine.yield()", "do local t = text() end coroutine.yield()",
					"local t = text() coroutine.yield() return t" })
				{
					Script s = new Script();
					s.Options.RegisterVm = registers;
					var texts = new List<WeakReference>();
					s.Globals["text"] = DynValue.NewCallback((c, a) =>
					{
						string text = "local x = 1 --" + new string('x', 100000 + texts.Count);
						texts.Add(new WeakReference(text));
						return DynValue.NewString(text);
					});
					// The collector of Mono can take a stale place of the stack for a reference: many, and most have to go.
					s.DoString("keep = {} for i = 1, 40 do keep[i] = coroutine.create(function() " + body + " end) assert(coroutine.resume(keep[i])) end");

					for (int i = 0; i < 3; i++)
					{
						GC.Collect();
						GC.WaitForPendingFinalizers();
					}

					int alive = texts.FindAll(t => t.IsAlive).Count;
					GC.KeepAlive(s);

					if (body.EndsWith("return t"))
						Assert.AreEqual(40, alive, body);
					else
						Assert.Less(alive, 10, body + ", register code " + registers);
				}
			}
		}

		// The dead keys of a table go into an array of the same size or a smaller one, which takes the place of the old one.
		[Test]
		public void MemoryLimit_CollectingDeadKeysNeedsNoRoom()
		{
			foreach (int dead in new[] { 59000, 20000, 0 })
			{
				Script s = new Script();
				s.DoString("t = {} for i = 1, 60000 do t['k' .. i] = i end for i = 1, " + dead + " do t['k' .. i] = nil end");
				long before = s.MeasureMemory();
				s.MemoryLimit = before + 100000;
				Table t = s.Globals.Get("t").Table;
				t.CollectDeadKeys();
				long after = s.MeasureMemory();
				Assert.LessOrEqual(after, before, dead + " dead keys");

				if (dead == 59000)
					Assert.Less(after, before / 4, "1,000 keys are left");

				Assert.AreEqual(60000 - dead, s.DoString("local n = 0 for k, v in pairs(t) do assert(k == 'k' .. v) n = n + 1 end return n").Number);
				Assert.AreEqual(60000, t.Get("k60000").Number);
				t.Set("new", DynValue.True);
				Assert.IsTrue(t.Get("new").Boolean);
			}
		}

		// A table whose keys come and go stays as large as it is, also when it takes more than half of the limit.
		[Test]
		public void MemoryLimit_KeysThatComeAndGoNeedNoRoom()
		{
			Script s = new Script();
			s.DoString("t = {} for i = 1, 20000 do t['k' .. i] = true end for i = 1, 60000 do t['k' .. i] = true t['k' .. i - 15000] = nil end collectgarbage()");
			s.MemoryLimit = s.MeasureMemory() + 600000;
			Assert.AreEqual(15000, s.DoString(@"
				for i = 60001, 200000 do t['k' .. i] = true t['k' .. i - 15000] = nil end
				local n = 0 for k in pairs(t) do n = n + 1 end return n").Number);
		}

		// The same for the context that pcall of a C# function uses again: each coroutine has one, so a script held as many
		// texts as it had coroutines. The second is a coroutine that is dead: nothing measures it and lets go of its contexts.
		[Test]
		public void MemoryLimit_AProtectedCallThatIsDoneKeepsNoText()
		{
			foreach (string body in new[]
			{
				"pcall(text:gmatch('y'))",
				"local iterator = text:gmatch('y') pcall(coroutine.wrap(function() pcall(iterator) error('x', 0) end)) iterator = nil"
			})
			{
				Script s = Limited();
				var texts = new List<WeakReference>();
				s.Globals["seen"] = DynValue.NewCallback((c, a) => { texts.Add(new WeakReference(a[0].String)); return DynValue.Void; });
				s.Globals["alive"] = (Func<double>)(() => { s.MeasureMemory(); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return texts.FindAll(t => t.IsAlive).Count; });
				double alive = s.DoString(@"
					keep = {}
					for i = 1, 60 do
						keep[i] = coroutine.create(function()
							local text = ('x'):rep(100000) .. i
							seen(text)
							" + body + @"
							text = nil
							coroutine.yield()
						end)
						assert(coroutine.resume(keep[i]))
					end
					return alive()").Number;
				// 60 texts of 200 KB under a limit of 4 MB
				Assert.Less(alive, 10, body);
			}
		}

		[Test]
		public void MemoryLimit_CodeTheHostLoads()
		{
			// the text is counted once: its lines are made, and counted, when somebody asks for them
			Assert.Throws<ScriptRuntimeException>(() => Limited().LoadString(new string(' ', 2500000)));
			Limited().LoadString(new string(' ', 1500000));

			Script s = Limited();
			Assert.Throws<ScriptRuntimeException>(() =>
			{
				for (int i = 0; i < 1000000; i++)
					s.LoadFunction("function() local t = {} t.a = 1 t.b = 2 t.c = 3 return t end", null, "f");
			});
			Assert.Less(s.MeasureMemory(), Limit + Limit / 4);
		}

		// 900,000 results that are nil were 7 MB under any limit, and 400,000 of which half are numbers 10 MB. A table
		// with a metatable takes another way in Lua 5.5.
		[Test]
		public void MemoryLimit_StopsUnpackBeforeItMakesTheResults()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();

			foreach (string[] c in new[] { new[] { "1", "{}", "900000" }, new[] { "1", "setmetatable({}, {})", "900000" }, new[] { "8", "(function() local t = {} for i = 1, 200000 do t[i] = i + 0.5 end return t end)()", "400000" } })
			{
				Script s = new Script();
				DynValue f = s.DoString("local t = " + c[1] + " return function() return select('#', table.unpack(t, 1, " + c[2] + ")) end");
				s.MemoryLimit = int.Parse(c[0]) * MB;

				long before = AllocationBudgetTests.AllocatedBytes();
				StringAssert.Contains("not enough memory", Assert.Throws<ScriptRuntimeException>(() => s.Call(f), c[2]).Message);
				Assert.Less(AllocationBudgetTests.AllocatedBytes() - before, MB, c[2]);
			}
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
			s.DoString("function fill() held = {} for i = 1, 10000 do held[i] = { i, 'a' } end end");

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
			Script s = new Script(CoreModules.Preset_Complete).AllowingDumps();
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
			// The sizes of 64-bit .NET: 24 bytes per value of an array, 8 in a list of numbers, 2 per character, 104 for a table.
			AssertAbout(262144 * 8, "held = {} for i = 1, 200000 do held[i] = i end");
			AssertAbout(262144 * 24, "held = {} for i = 1, 200000 do held[i] = i end held[7] = true");
			AssertAbout(16384 * 24 + 10000 * 160, "held = {} for i = 1, 10000 do held[i] = ('a'):gmatch('a') end"); // with their delegates
			AssertAbout(2000000, "held = ('x'):rep(1000000)");
			AssertAbout(16384 * 24 + 10000 * 104, "held = {} for i = 1, 10000 do held[i] = {} end");
			Assert.Less(Growth("('x'):rep(1000000)"), 5000); // garbage: only the chunk itself is kept
		}

		[Test]
		public void MeasureMemory_CountsCompiledCode()
		{
			// Three and four instructions, and what they refer to. .NET 8 held 372 and 534 bytes, before the 144 of the two
			// caches that x.y=z gets once it runs; and the text, 2 bytes per character.
			AssertAboutCode(350, "a=1 ", false);
			AssertAboutCode(413 + 144, "x.y=z ", false);
			// Register code, once it has run: 96 bytes of it for each cache, one and three. .NET 10 held 195 and 445.
			AssertAboutCode(195, "a=1 ", true);
			AssertAboutCode(445, "x.y=z ", true);
		}

		static void AssertAboutCode(double expected, string statement, bool registers)
		{
			const int count = 5000;
			StringBuilder text = new StringBuilder();

			for (int i = 0; i < count; i++)
				text.Append(statement);

			Script s = new Script(CoreModules.Preset_Complete);
			s.Options.RegisterVm = registers;
			long before = s.MeasureMemory();
			s.Globals["held"] = s.LoadString(text.ToString());
			double measured = (double)(s.MeasureMemory() - before) / count - statement.Length;
			Assert.IsTrue(Math.Abs(measured - expected) <= 0.1 * expected, statement + ": " + measured + " bytes, expected about " + expected);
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
			// the 1,001 arguments of the yield, on the stack and in the buffer the coroutine keeps, and 8 KB for the rest, 1 KB more with register code
			AssertAbout(2 * 1024 * 24 + 8500, "held = coroutine.create(function() coroutine.yield(('x'):byte(1), table.unpack(ones)) end) ones = {} for i = 1, 1000 do ones[i] = 0.5 end coroutine.resume(held) ones = nil");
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

		[Lua52]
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
			// 8,192 frames of 72 bytes, 16,384 values of 24, and the two arrays for the C# call at the top
			AssertMeasuredInside(8192 * 72 + 16384 * 24 + 2 * 10000 * 8, "local function f(n) if n == 0 then return measure() end return (f(n - 1)) end return f(5000)");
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

		// pairs and ipairs make nothing: they return their table and an iterator that every loop shares. Counting
		// that iterator as a new function at every call, 72 bytes, used up the room to the next measurement twice as
		// fast as the three values on the stack alone do.
		[Test]
		public void MemoryLimit_PairsAndIpairsCountNoFunction()
		{
			System.Reflection.FieldInfo left = typeof(Script).GetField("MemoryLeft", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

			foreach (string loop in new[] { "for k, v in pairs(t) do end", "for k, v in ipairs(t) do end", "local f, s, c = pairs(t)", "local f, s, c = ipairs(t)" })
			{
				Script s = new Script();
				DynValue run = s.DoString("local t = { 1, 2, 3 } return function() for i = 1, 1000 do " + loop + " end end");
				s.MemoryLimit = 64 * MB;
				s.Call(run);

				long before = (long)left.GetValue(s);
				s.Call(run);
				long each = (before - (long)left.GetValue(s)) / 1000;

				// 24 bytes a value on the stack; in Lua 5.5 pairs gives a fourth, the value to close.
				int values = s.Options.LanguageVersion == LuaVersion.Lua55 && loop.Contains(" pairs(t)") ? 4 : 3;
				Assert.IsTrue(each <= 24 * values, loop + " counts " + each + " bytes");
			}
		}

		public class HostText
		{
			public Script Script;
			public string Text = new string('x', 1500000), Other = new string('x', 1500000);
			public int Measurements;
			long m_Left = long.MaxValue;
			static readonly System.Reflection.FieldInfo s_Left = typeof(Script).GetField("MemoryLeft", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

			// The room to the next measurement grows only when there was one.
			public string Read()
			{
				long left = (long)s_Left.GetValue(Script);
				Measurements += left > m_Left ? 1 : 0;
				m_Left = left;
				return Text;
			}

			public string ReadOther() { return Other; }
			public string ReadNew() { return new string('x', 1500000); }
		}

		static HostText WithHostText(int megabytes)
		{
			Script s = new Script();
			HostText host = new HostText() { Script = s };
			UserData.RegisterType<HostText>();
			s.Globals["host"] = host;
			s.MemoryLimit = megabytes * MB;
			return host;
		}

		// The same 3 MB used up the room of 8 MB at every second read, and each time everything was measured.
		[Test]
		public void MemoryLimit_AStringThatCSharpGivesAgainIsChargedOnce()
		{
			HostText host = WithHostText(8);
			DynValue read = host.Script.DoString("return function() local s = host.Read() end");

			for (int i = 0; i < 500; i++)
				host.Script.Call(read);

			host.Script.DoString("for i = 1, 500 do local s = host.Read() end");
			Assert.IsTrue(host.Measurements <= 5, host.Measurements + " measurements for 1,000 reads");
		}

		[Test]
		public void MemoryLimit_OnlyTheSameStringIsChargedOnce()
		{
			// Two strings of 3 MB and the copy do not fit in 8 MB, whatever was read before.
			HostText host = WithHostText(8);
			host.Script.DoString("for i = 1, 10 do kept = host.Read() end other = host.ReadOther()");
			StringAssert.Contains("not enough memory", host.Script.DoString("return select(2, pcall(function() copy = host.ReadNew() end))").String);

			// A lower limit counts again what was charged under the higher one.
			host = WithHostText(8);
			host.Script.DoString("local s = host.Read()");
			host.Script.MemoryLimit = 2 * MB;
			StringAssert.Contains("not enough memory", host.Script.DoString("return select(2, pcall(function() s = host.Read() end))").String);
		}

		// One reference would be enough to fail; the collector of Mono can take an old value on the stack for one.
		[Test]
		public void MemoryLimit_AStringThatWasChargedIsNotKept()
		{
			Script s = new Script();
			s.MemoryLimit = 8 * MB;
			WeakReference[] given = new WeakReference[4];
			GiveNewStrings(s, given);
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
			Assert.IsTrue(Array.FindAll(given, w => w.IsAlive).Length < 4, "the script keeps the strings of a call that is over");
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static void GiveNewStrings(Script s, WeakReference[] given)
		{
			int n = 0;
			s.Globals["give"] = (Func<string>)(() => { string text = new string('y', 100000); given[n++] = new WeakReference(text); return text; });
			s.DoString("for i = 1, 4 do local s = give() end for i = 1, 100 do local a, b, c, d = i, i, i, i end");
		}

		// The stacks that a recursion had filled stayed until the host's call returned, so with some limits nothing after the
		// pcall could allocate: one limit in ten here, one in five with register code.
		[Test]
		public void MemoryLimit_AScriptGoesOnAfterADeepRecursion()
		{
			// The caller has more locals than the stack that is left has room for.
			string names = string.Join(", ", Enumerable.Range(0, 180).Select(i => "v" + i).ToArray());
			string code = "local function f(n) local a, b, c, d, e = n, n return 1 + f(n - 1) end "
				+ "local function caller() local " + names + " = 7 v179 = 8 local ok = pcall(f, 200000) local t = {} for k = 1, 50 do t[k] = k end return v0 + v179 + #t end "
				+ "local sum = 0 for i = 1, 3 do sum = sum + caller() end return sum + select(2, coroutine.resume(coroutine.create(caller)))";

			foreach (bool registers in new[] { false, true })
			{
				for (double room = 900000; room < 6000000; room *= 1.02)
				{
					Script s = new Script(CoreModules.Preset_Complete);
					s.Options.RegisterVm = registers;
					s.MemoryLimit = s.MeasureMemory() + (long)room;
					Assert.AreEqual(260, s.DoString(code).Number, registers + " " + room);
				}
			}
		}

		// A list of numbers takes 8 bytes a value until something else is stored in it. table.insert and table.remove moved the
		// values and then made that store: refused, the list had one value twice and had lost another.
		[TestCase(false)]
		[TestCase(true)]
		public void MemoryLimit_ARefusedInsertOrRemoveLeavesTheListAsItWas(bool lua55)
		{
			// With a field beside the list, a list cannot lose its last value without the memory either.
			foreach (string call in new[] { "table.remove, f, 1", "table.remove, f, 25000", "table.insert, t, 1, 'x'", "table.insert, t, 25000, {}", "table.insert, t, 50000, nil", "table.insert, t, 1, 0.5",
				"table.move, f, 2, 50001, 1", "table.move, t, 3, 50002, 1", "table.move, t, 1, 50001, 0", "table.remove, setmetatable(f, {}), 1", "table.insert, setmetatable(t, {}), 1, 'x'" })
			{
				if (!lua55 && (call.EndsWith("0.5") || call.StartsWith("table.move")))
					continue; // 5.2 has one kind of number and no table.move

				Script s = new Script(CoreModules.Preset_Complete, lua55 ? LuaVersion.Lua55 : LuaVersion.Lua52);
				DynValue run = s.DoString("t = {} for i = 1, 50000 do t[i] = i end if " + (call.Contains("f,") ? "true" : "false") + " then f = t f.name = 1 end return function() return (pcall(" + call + ")) end");
				DynValue wrong = s.DoString("return function() if #t ~= 50000 then return #t end for i = 1, 50000 do if t[i] ~= i then return i end end return 0 end");
				s.MemoryLimit = s.MeasureMemory() + 600000;
				Assert.IsFalse(s.Call(run).Boolean, call);
				Assert.AreEqual(0, s.Call(wrong).Number, call);
			}

			// Alone, it needs none.
			foreach (string call in new[] { "table.remove(t, 1)", "table.remove(setmetatable(t, {}), 1)", "table.move(t, 2, 50001, 1)" })
			{
				if (!lua55 && call.StartsWith("table.move"))
					continue;

				Script s = new Script(CoreModules.Preset_Complete, lua55 ? LuaVersion.Lua55 : LuaVersion.Lua52);
				DynValue run = s.DoString("t = {} for i = 1, 50000 do t[i] = i end return function() " + call + " return #t + t[1] / 10 end");
				s.MemoryLimit = s.MeasureMemory() + 600000;
				Assert.AreEqual(499992, Math.Round(s.Call(run).Number * 10), call);
			}
		}

		// The value stack doubles, and the new array was counted when it was there: a script held twice its limit. The handler of
		// xpcall sees the stacks as they are at the error.
		[TestCase(false, false)]
		[TestCase(false, true)]
		[TestCase(true, false)]
		[TestCase(true, true)]
		public void MemoryLimit_AStackIsCountedBeforeItGrows(bool lua55, bool registers)
		{
			foreach (string function in new[] {
				"function(n) local a, b, c, d, e, f2, g, h = n, n, n, n, n, n, n, n return f(n + 1) + a end",
				"function(n, ...) local a, b, c, d, e = n, n, n, n, n return f(n + 1, n, n, ...) + a end",
				"setmetatable({}, { __call = function(self, n) local a, b, c, d, e = n, n, n, n, n return f(n + 1) + a end })",
				"function(n) return f(n + 1, n, n, n, n, n, n, n, n, n, n, n, n, n, n, n, n) + 1 end",
				"function(n, ...) return n + f(n + 1, select('#', ...), ...) end",
				"function(n) return math.max(n, table.unpack({ n, n, n, n, n, n, n, n, f(n + 1) })) end" })
			{
				Script s = new Script(CoreModules.Preset_Complete, lua55 ? LuaVersion.Lua55 : LuaVersion.Lua52);
				s.Options.RegisterVm = registers;
				int refused = 0;
				long limit = 0;
				s.Globals["handler"] = DynValue.NewCallback((c, a) =>
				{
					if (a[0].String.Contains("not enough memory"))
					{
						refused++;
						Assert.LessOrEqual(s.MeasureMemory(), limit * 1.1, function);
					}

					return a[0];
				});
				DynValue run = s.DoString("local f f = " + function + " return function() xpcall(f, handler, 1) coroutine.wrap(function() xpcall(f, handler, 1) end)() end");

				for (int k = 0; k < 24; k++)
				{
					long held = s.MeasureMemory();
					s.MemoryLimit = limit = held + (long)(100000 * Math.Pow(1.15, k));
					s.Call(run);
					s.MemoryLimit = 0;
				}

				Assert.AreEqual(48, refused, function);
			}
		}

		// For a host, table.unpack makes an object for each float, five times what the list takes. It is refused before.
		[Test]
		public void MemoryLimit_UnpackForTheHostIsRefusedBeforeItMakesTheValues()
		{
			Func<long> allocated = AllocationBudgetTests.FindAllocatedBytesCounter();

			if (allocated == null)
			{
				TestRunner.Skip();
				Assert.Ignore("GC.GetAllocatedBytesForCurrentThread is not available on this runtime.");
			}

			Script s = Limited();
			DynValue list = s.DoString("local t = {} for i = 1, 200000 do t[i] = i + 0.5 end return t");
			DynValue unpack = s.DoString("return table.unpack");
			long before = allocated();
			Assert.Throws<ScriptRuntimeException>(() => s.Call(unpack, list));
			Assert.Less(allocated() - before, MB);
		}

		// A refused growth leaves the stack full, and a handler needs a place on it.
		[TestCase(false, false)]
		[TestCase(false, true)]
		[TestCase(true, false)]
		[TestCase(true, true)]
		public void MemoryLimit_ALuaHandlerSeesTheError(bool lua55, bool registers)
		{
			foreach (string call in new[] { "return function() return xpcall(f, handler, 1) end", "return function() return coroutine.wrap(function() return xpcall(f, handler, 1) end)() end" })
			{
				Script s = new Script(CoreModules.Preset_Complete, lua55 ? LuaVersion.Lua55 : LuaVersion.Lua52);
				s.Options.RegisterVm = registers;
				DynValue run = s.DoString(@"
					local function f(n) local a, b, c, d, e, f2, g, h = n, n, n, n, n, n, n, n return f(n + 1) + a end
					local function mark(m) return 'H:' .. tostring(m) end
					-- an error in it ends in its own handler, which gets no second reserve
					local function handler(m) xpcall(error, function() local t = {} for i = 1, 3 do t[i] = mark(m) end end, 1) return mark(m) end " + call);
				int handled = 0;

				for (int k = 0; k < 200; k++)
				{
					long held = s.MeasureMemory();
					s.MemoryLimit = held + 30000 + 2003 * k;
					string message = s.Call(run).Tuple[1].String;
					s.MemoryLimit = 0;
					StringAssert.Contains("not enough memory", message, "limit " + k);
					handled += message.StartsWith("H:") ? 1 : 0;
				}

				Assert.AreEqual(200, handled, call);
			}
		}

		[Test]
		public void MemoryLimit_ARefusedMoveIntoAnotherListOverwritesNothing()
		{
			Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			s.DoString("function list(n) local t = {} for i = 1, n do t[i] = i end return t end");

			foreach (string move in new[] { "{ -1, -2, 'x' }, 1, 3, 1", "{ -1, -2, 0.5 }, 1, 3, 1", "{ -1, -2 }, 1, 3, 5", "{ -1, -2, 'x' }, 1, 3, 49999", "{ [0] = -1, -2, 'x' }, 0, 2, 0", "list(10), 5, 11, 3",
				"{ -1, nil, 'x' }, 1, 3, 50000", "{ -1, nil, 7 }, 1, 3, 50000", "setmetatable({ -1, -2 }, { __index = function(t, k) return 'm' .. k end }), 1, 3, 49999" })
			{
				s.DoString("u = nil u = list(50000)");
				DynValue run = s.DoString("local move, a, from, last, to = table.move, " + move + " return function() return (pcall(move, a, from, last, to, u)) end");
				s.MemoryLimit = s.MeasureMemory() + 600000;
				Assert.IsFalse(s.Call(run).Boolean, move);
				s.MemoryLimit = 0;
				Assert.AreEqual(0, s.DoString("if #u ~= 50000 then return #u end for i = 1, 50000 do if u[i] ~= i then return i end end return 0").Number, move);
				Assert.IsTrue(s.Call(run).Boolean, move);
			}
		}

		// Both keep the 8 bytes a value: nothing of another kind comes into the list.
		[TestCase("table.move(t, #t + 2, #t + 4, #t + 1)")]
		[TestCase("table.move(t, 1, #t, 1, u)")]
		[TestCase("table.move({ 7, 8, 9 }, 1, 3, #t - 1, t)")]
		[TestCase("table.move(t, 2, #t + 1, 1)")]
		[TestCase("table.move({ 7 }, 1, 9, #t - 1, t)")]
		[TestCase("table.remove(t, 1)")]
		public void MemoryLimit_AMoveOfNumbersKeepsAListSmall(string move)
		{
			Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			DynValue run = s.DoString("t, u = {}, {} for i = 1, 50000 do t[i], u[i] = i, -i end return function() " + move + " end");
			long before = s.MeasureMemory();
			s.Call(run);
			Assert.Less(s.MeasureMemory() - before, 600000);
		}

		// The error came back as if the handler had been done with it.
		[TestCase(false)]
		[TestCase(true)]
		public void MemoryLimit_AHandlerThatRunsOutOfMemorySaysSo(bool registers)
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.Options.RegisterVm = registers;
			DynValue run = s.DoString("local t = {} for i = 1, 1500 do t[i] = i end "
				+ "local function handler(m) local a = { table.unpack(t) } return 'handled: ' .. tostring(m) end return function() return xpcall(error, handler, 'bottom') end");
			int refused = 0;

			for (int k = 0; k < 200; k++)
			{
				s.MemoryLimit = s.MeasureMemory() + 3000 + 1500 * k;
				string message = s.Call(run).Tuple[1].String;
				s.MemoryLimit = 0;

				if (message != "handled: bottom")
				{
					StringAssert.EndsWith("not enough memory", message);
					refused++;
				}
			}

			// Both happened, each many times.
			Assert.Greater(refused, 20);
			Assert.Less(refused, 100);

			// Also without a limit, when a function of the host runs out of it.
			s.Globals["full"] = (Action)(() => { throw ScriptRuntimeException.NotEnoughMemory(); });
			StringAssert.EndsWith("not enough memory", s.DoString("return select(2, xpcall(error, function() full() end, 'bottom'))").String);
		}

		[TestCase(false, false)]
		[TestCase(false, true)]
		[TestCase(true, false)]
		[TestCase(true, true)]
		public void MemoryLimit_EveryCloseIsTriedAfterTheError(bool inCoroutine, bool registers)
		{
			Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			s.Options.RegisterVm = registers;
			DynValue run = s.DoString(@"
				local t = {} for i = 1, 1500 do t[i] = i end
				local function cnt(...) return select('#', ...) end
				local big = setmetatable({}, { __close = function(o, e) closed = closed + 1 local u = { table.unpack(t) } end })
				local small = setmetatable({}, { __close = function() closed = closed + 100 end })
				local function op() local x <close> = big made = made + 1 local y <close> = small made = made + 100 return cnt(table.unpack(t)) end
				made, closed = 0, 0
				return function() made, closed = 0, 0 " + (inCoroutine ? "coroutine.wrap(function() pcall(op) end)()" : "pcall(op)") + " end");
			int ran = 0;

			for (int k = 1; k <= 600; k++)
			{
				s.MemoryLimit = s.MeasureMemory() + 300 * k;

				try { s.Call(run); }
				catch (ScriptRuntimeException) { Assert.AreEqual(0, s.Globals.Get("made").Number, "limit " + k); } // no room for the coroutine

				s.MemoryLimit = 0;
				Assert.AreEqual(s.Globals.Get("made").Number, s.Globals.Get("closed").Number, "limit " + k);
				ran += s.Globals.Get("made").Number > 0 ? 1 : 0;
			}

			Assert.Greater(ran, 400);
		}

		// The reserve goes back: errors in handlers, one after the other or one in the other, do not add up.
		[TestCase(false)]
		[TestCase(true)]
		public void MemoryLimit_TheReserveOfAHandlerGoesBack(bool registers)
		{
			Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			s.Options.RegisterVm = registers;
			long most = 0;
			s.Globals["measure"] = (Action)(() => most = Math.Max(most, s.MeasureMemory()));
			DynValue run = s.DoString(@"
				local function deep(n) local a, b, c, d = n, n, n, n return deep(n + 1) + a end
				local function handler(m) measure() pcall(deep, 1) coroutine.wrap(function() xpcall(deep, function(m) measure() pcall(deep, 1) measure() end, 1) end)() measure() return m end
				local function nested(n) if n > 0 then return xpcall(nested, handler, n - 1) end return deep(1) end
				return function() for i = 1, 20 do xpcall(deep, handler, 1) nested(5) measure() end end");

			int bad = 0;

			for (int k = 0; k < 100; k++)
			{
				long limit = s.MeasureMemory() + 20000 + 1511 * k;
				s.MemoryLimit = limit;
				most = 0;

				try { s.Call(run); }
				catch (ScriptRuntimeException) { most = long.MaxValue; } // no memory outside of every xpcall

				s.MemoryLimit = 0;
				bad += most > limit ? 1 : 0;
			}

			// 7 and 12: limits too small for the script, and a little more than the limit until the next measurement. When the
			// room of the 40 handlers stays, 60 and more.
			Assert.Less(bad, 25);
		}

		// Under calls that fill more than a quarter of the stack nothing else gives the room back (Processor.ShrinkStacksAfterError).
		[TestCase(false)]
		[TestCase(true)]
		public void MemoryLimit_TheReserveOfAHandlerGoesBackUnderOtherCalls(bool registers)
		{
			Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			s.Options.RegisterVm = registers;
			long most = 0;
			s.Globals["measure"] = (Action)(() => most = Math.Max(most, s.MeasureMemory()));
			DynValue run = s.DoString(@"
				local function deep(n) local a, b, c, d, e, f, g, h, i, j, k, l = n return deep(n + 1) + a end
				local function handler(m) local " + string.Join(", ", Enumerable.Range(0, 150).Select(i => "v" + i)) + @" = m return v0 end
				local function under(n)
					local a, b, c, d = n, n, n, n
					if n > 0 then under(n - 1) return end
					for i = 1, 60 do xpcall(deep, handler, 1) end
					measure()
				end
				return under");
			long over = long.MinValue;

			for (int k = 0; k < 40; k++)
			{
				long limit = s.MeasureMemory() + 200000 + 5003 * k;
				s.MemoryLimit = limit;
				most = 0;
				s.Call(run, 200);
				s.MemoryLimit = 0;
				over = Math.Max(over, most - limit);
			}

			// 26 KB below it. When the room stays, 3 KB above with stack code; register code runs out of memory outside of every xpcall.
			Assert.LessOrEqual(over, 0);
		}

		// A coroutine has stacks of its own. With a reserve for each, a script could hold as many as it nests handlers.
		[TestCase(false)]
		[TestCase(true)]
		public void MemoryLimit_OneHandlerAtATimeHasAReserve(bool registers)
		{
			Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			s.Options.RegisterVm = registers;
			DynValue run = s.DoString(@"
				local function deep(n) local a, b, c, d = n, n, n, n return deep(n + 1) + a end
				local function inner(m) return 'inner ' .. m end
				local function outer(m) return select(2, coroutine.wrap(function() return xpcall(deep, inner, 1) end)()) end
				return function() return select(2, xpcall(deep, outer, 1)) end");
			int ran = 0, limits = 200;

			for (int k = 0; k < limits; k++)
			{
				s.MemoryLimit = s.MeasureMemory() + 21511 + 1511 * k;
				string message;

				try { message = s.Call(run).String; }
				catch (ScriptRuntimeException ex) { message = ex.Message; } // the limit is too small for the calls around it

				s.MemoryLimit = 0;
				StringAssert.Contains("not enough memory", message);
				ran += message.StartsWith("inner") ? 1 : 0;
			}

			// 0 and 43, where the stack had room without one; 125 when each stack gets one.
			Assert.Less(ran, 70);
		}
	}
}
