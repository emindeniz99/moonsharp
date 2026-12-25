using System;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Library calls that worked for seconds without a look at the time limit, or took many times the memory limit
	/// before it was asked. src/TestRunners/LibraryLoops finds the loops and buffers; this says that what they report
	/// is in proportion to the work.
	/// </summary>
	[TestFixture]
	public class LibraryLimitTests
	{
		static Script Sandbox(LuaVersion version, long memoryLimit, bool registers = true)
		{
			Script s = Script.CreateSandboxed(CoreModules.Preset_SoftSandbox | CoreModules.LoadMethods, 0, memoryLimit, version);
			s.Options.DebugPrint = text => { };
			s.Options.RegisterVm = registers;
			return s;
		}

		// How often the interrupt handler gets its turn while the code runs, which a time limit needs.
		static void AssertLooks(int least, string setup, string code, LuaVersion version = LuaVersion.Lua55)
		{
			foreach (bool registers in new[] { true, false })
			{
				Script s = Sandbox(version, 0, registers);
				s.DoString(setup);
				int looks = 0;
				s.Options.InterruptHandler = n => { looks++; return false; };
				s.DoString(code);
				Assert.GreaterOrEqual(looks, least, code + (registers ? " as register code" : ""));
			}
		}

		// "not enough memory" before the function has allocated more than a few times the limit of 4 MB.
		static void AssertRefusedEarly(int megabytes, string setup, string code, LuaVersion version = LuaVersion.Lua55)
		{
			AllocationBudgetTests.SkipUnlessMeasurable();
			Script s = Sandbox(version, 4 * 1024 * 1024);
			s.DoString(setup);
			DynValue f = s.LoadString(code);
			long before = AllocationBudgetTests.AllocatedBytes();
			ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => s.Call(f), code);
			long bytes = AllocationBudgetTests.AllocatedBytes() - before;
			StringAssert.EndsWith("not enough memory", ex.Message, code);
			Assert.Less(bytes / (1024.0 * 1024.0), megabytes, code);
		}

		// 200,000 characters are 12,500 steps: more than one look for each call.
		[Test]
		public void Limits_ALongStringCountsAsAnyArgument()
		{
			const string number = "s = (' '):rep(2e5) .. '1'";
			AssertLooks(100, number, "for i = 1, 100 do math.fmod(1, s) end");
			AssertLooks(100, number, "for i = 1, 100 do pcall(math.fmod, 1, s) end");
			AssertLooks(100, number, "for i = 1, 100 do math.max(1, s) end", LuaVersion.Lua52);
			AssertLooks(100, number, "for i = 1, 100 do bit32.band(1, s) end", LuaVersion.Lua52);
			AssertLooks(100, number, "for i = 1, 100 do print('', s) end");
			AssertLooks(100, number, "for i = 1, 100 do warn('', s) end");
			AssertLooks(100, number, "for i = 1, 100 do string.format('%.1s', s) end");
		}

		[Test]
		public void Limits_TheTextOfTostringCountsForPrint()
		{
			AssertLooks(100, "s = ('a'):rep(2e5) t = setmetatable({}, { __tostring = function() return s end })", "for i = 1, 100 do print('', t) end");
		}

		[Test]
		public void Limits_PatternsCountEachLookAtALongSetOrCapture()
		{
			// A set of 100,000 characters for each of 1,000 of the subject, which are above 255: a table answers for the others.
			string set = "s = ('\u0101'):rep(1000) p = '^[' .. ('a'):rep(1e5) .. '\u0101]'";
			AssertLooks(1000, set, "s:find(p .. '-c')");
			AssertLooks(1000, set, "s:find(p .. '*c')");

			// 10,000 comparisons of 20,000 characters and fewer.
			AssertLooks(1000, "s = ('a'):rep(4e4)", "s:find('^(a*)%1b')");
			AssertLooks(100, "r = ('%1'):rep(1e6)", "('a'):gsub('()', r)");
		}

		// Each goes over two million characters once: none may do that between two looks.
		[Test]
		public void Limits_ALongPatternCountsWhileItIsTakenApart()
		{
			AssertLooks(40, "p = ('a'):rep(2e6) .. '%d'", "('b'):find(p)"); // one literal
			AssertLooks(40, "p = '[' .. ('ab'):rep(1e6) .. ']'", "('1'):find(p)"); // one set: its end, then its members
			AssertLooks(20, "p = '[' .. ('%a'):rep(1e6)", "pcall(string.find, 'b', p)"); // a set without an end
			AssertLooks(4, "p = ('a?'):rep(3e5) .. 'c'", "('b'):find(p)"); // items
			AssertLooks(15, "p = ('[a]'):rep(1e4) .. 'c'", "('b'):find(p)"); // sets, of 256 places each
		}

		[Test]
		public void Limits_ALongPatternCountsWhileItIsMatched()
		{
			AssertLooks(150, "p = '^' .. ('a'):rep(2e6) .. '%d' s = ('a'):rep(2e6)", "s:find(p)");

			// The members above 255 are looked for in the text of the set.
			AssertLooks(1000, "p = '^[' .. ('ab'):rep(1e6) .. '\\u{103}]*$' s = ('\\u{101}'):rep(100)", "for i = 1, 100 do s:find(p) end");
			AssertLooks(20, "p = '[' .. ('ab'):rep(1e6) .. '\\u{103}]' s = '\\u{101}' f = s:gmatch(p)", "for i = 1, 2 do f() end");
		}

		// The handler says stop inside the matcher: nothing of the script runs any more, and the script works afterwards.
		[Test]
		public void Limits_AStopInsideAPatternGoesThroughEverything()
		{
			string slow = "s = ('a'):rep(3e4) after = false function f() return s:find('.-.-b') end ";

			foreach (bool registers in new[] { true, false })
			foreach (string code in new[]
			{
				"f()", "s:match('.-.-b')", "for w in s:gmatch('a*a*b') do end", "s:gsub('a*a*b', '')",
				"pcall(f) after = true", "pcall(string.find, s, '.-.-b') after = true", "xpcall(f, function() after = true end) after = true",
				"for i = 1, 10 do pcall(f) after = true end",
				"s:gsub('a', function() pcall(f) after = true return 'b' end) after = true",
				"pcall(string.gsub, s, 'a', function() pcall(f) after = true end) after = true",
				"s:gsub('.', setmetatable({}, { __index = function() pcall(f) after = true end })) after = true",
				"coroutine.wrap(function() pcall(f) after = true end)() after = true",
			})
			{
				Script script = Sandbox(LuaVersion.Lua55, 0, registers);
				script.DoString(slow);
				int asked = 0;
				script.Options.InterruptHandler = n => ++asked >= 3;
				Assert.Throws<ScriptInterruptedException>(() => script.DoString(code), code);
				Assert.AreEqual(3, asked, code);
				Assert.IsFalse(script.Globals.Get("after").Boolean, code);

				script.Options.InterruptHandler = null;
				Assert.AreEqual("b1,2;3;x", script.DoString("local a, b = ('b12'):find('%d+') return ('a1'):gsub('a', 'b') .. ',' .. a .. ';' .. b .. ';' .. ('x y'):match('%a')").String, code);
			}
		}

		// The bytes of a pattern count for the memory while it is taken apart, and no longer.
		[Test]
		public void Limits_AStopWhileAPatternIsTakenApartLeavesNothing()
		{
			Script script = Sandbox(LuaVersion.Lua55, 0);
			script.DoString("p = ('[a]'):rep(1e5) .. 'c' function f() return ('b'):find(p) end pcall(string.find, 'b', '[a]')");
			long before = script.MeasureMemory();
			int asked = 0;
			script.Options.InterruptHandler = n => ++asked >= 20;
			Assert.Throws<ScriptInterruptedException>(() => script.Call(script.Globals["f"]));
			script.Options.InterruptHandler = null;
			Assert.Less(script.MeasureMemory() - before, 100000);
		}

		// Few results wanted, or none: still Lua's error of too many.
		[Test]
		public void Limits_ByteOfTooManyCharactersIsAnError()
		{
			foreach (string code in new[] { "s:byte(1, -1)", "local a = s:byte(1, -1)", "local a, b = s:byte(1, -1)", "return (s:byte(1, -1))" })
			foreach (LuaVersion version in new[] { LuaVersion.Lua55, LuaVersion.Lua52 })
			{
				Script script = Sandbox(version, 0);
				script.DoString("s = ('x'):rep(3e6)");
				StringAssert.EndsWith("string slice too long)", Assert.Throws<ScriptRuntimeException>(() => script.DoString(code), code).Message);
			}
		}

		[Test]
		public void Limits_SortComparesLongStringsOfATableWithAMetatable()
		{
			AssertLooks(20, "t = setmetatable({}, {}) a = ('a'):rep(2e5) for i = 1, 10 do t[i] = a .. (10 - i) end", "table.sort(t)");
		}

		[Test]
		public void Limits_PlacesOfRemovedKeysCount()
		{
			AssertLooks(100, "t = {} for i = 1, 1e5 do t[i] = i end for i = 2, 1e5 do t[i] = nil end", "for i = 1, 100 do json.serialize(t) end");
			AssertLooks(100, "t = {} for i = 1, 1e5 do t['k' .. i] = i end for i = 2, 1e5 do t['k' .. i] = nil end", "for i = 1, 100 do table.maxn(t) end", LuaVersion.Lua52);
		}

		[Test]
		public void Limits_ManyFieldsOfAFormatCount()
		{
			AssertLooks(50, "f = ('%c'):rep(1e4)", "os.date(f)");
			AssertLooks(20, "f = ('%%'):rep(5e4)", "string.format(f)");
			AssertLooks(20, "s = ('a'):rep(2e6)", "string.format('%q', s)");
			AssertLooks(20, "f = ('x'):rep(2e5)", "string.pack(f) string.packsize(f)");
		}

		[Test]
		public void Limits_RequireCountsEachPathAndSearcher()
		{
			const string paths = "local t = {} for i = 1, 1000 do t[i] = i .. '?' end LUA_PATH = table.concat(t, ';') n = ('n'):rep(1e4)";
			AssertLooks(100, paths, "pcall(require, n)");
			AssertLooks(100, paths, "package.searchpath(n, LUA_PATH)");
			AssertLooks(100, "n = ('n'):rep(2e5) for i = 1, 100 do package.searchers[i] = tostring end", "pcall(require, n)");
		}

		// One look before a long call works is not enough.
		[Test]
		public void Limits_OneCallLooksOnTheWay()
		{
			AssertLooks(12, "s = ('a'):rep(2e6)", "s:upper()");
			AssertLooks(12, "s = ('A'):rep(2e6)", "s:lower()");
			AssertLooks(40, "t = {} for i = 1, 999000 do t[i] = i end", "local first = table.unpack(t)");
			AssertLooks(50, "s = ('a'):rep(1e6)", "s:rep(100)");
			AssertLooks(40, "s = ('a'):rep(2e5) t = {} for i = 1, 50 do t[i] = s end", "table.concat(t)");
			AssertLooks(60, "s = ('x'):rep(9e5) f = ('b'):rep(9e5)", "string.unpack(f, s)");
		}

		[Test]
		public void Limits_AFunctionAsksForMemoryBeforeItTakesIt()
		{
			// A short name and one path, which is long.
			AssertRefusedEarly(12, "LUA_PATH = ('?'):rep(5e4) n = ('n'):rep(255)", "require(n)");
			AssertRefusedEarly(1, "", "string.pack('c400000000', 'x')");
			AssertRefusedEarly(12, "s = ('x'):rep(1e5) t = {} for i = 1, 200 do t[i] = s end f = ('z'):rep(200)", "string.pack(f, table.unpack(t))");
			AssertRefusedEarly(1, "s = ('x'):rep(1.2e6)", "string.pack('z', s)");
			AssertRefusedEarly(1, "s = ('x'):rep(1.2e6)", "string.pack('s4', s)");
			AssertRefusedEarly(1, "s = ('x'):rep(1.2e6)", "s:upper()");
			AssertRefusedEarly(12, "s = ('x'):rep(1e5) t = {} for i = 1, 200 do t[i] = s end", "warn(table.unpack(t))");
			AssertRefusedEarly(12, "s = ('x'):rep(9e5)", "string.unpack(('b'):rep(9e5), s)");
			AssertRefusedEarly(2, "s = ('x'):rep(9e5)", "local t = { s:byte(1, -1) }"); // nothing is made when nobody wants it
			AssertRefusedEarly(2, "s = ('x'):rep(9e5)", "local t = { s:byte(1, -1) }", LuaVersion.Lua52);
			AssertRefusedEarly(2, "s = ('x'):rep(9e5)", "s:unicode(1, -1)", LuaVersion.Lua52);
			AssertRefusedEarly(12, "s = ('x'):rep(9e5)", "utf8.codepoint(s, 1, -1)");
			AssertRefusedEarly(60, "f = ('%c'):rep(5e5)", "os.date(f)");
			AssertRefusedEarly(8, "s = ('\\0'):rep(1e6)", "string.format('%q', s)");
			AssertRefusedEarly(16, "n = ('n'):rep(1e5)", "package.searchpath(n, ('?;'):rep(1e5))");
			AssertRefusedEarly(1, "n = ('n'):rep(1e5) p = ('?'):rep(1e5)", "package.searchpath(n, p)");
			AssertRefusedEarly(8, "n = ('a'):rep(1e5) r = ('b'):rep(1e5)", "package.searchpath(n, '?', 'a', r)");
			AssertRefusedEarly(8, "LUA_PATH = ('?;'):rep(5e5)", "require('x')");
			AssertRefusedEarly(16, "n = ('n'):rep(2e5) for i = 1, 500 do package.searchers[i] = tostring end", "require(n)");
		}

		// The answers of what was rewritten for the limits.
		[Test]
		public void Limits_TheResultsAreTheSame()
		{
			Script s = Sandbox(LuaVersion.Lua55, 0);
			s.Options.ScriptLoader = new OneFile();
			string name = new string('n', 70000);
			s.Globals["n"] = name;
			Assert.AreEqual("dir/" + name + ".lua", s.DoString("return (package.searchpath(n, 'x?;;dir/?.lua'))").String);
			Assert.AreEqual("dir/" + name + ".lua", s.DoString("return (package.searchpath((n:gsub('n', 'bb')), 'x?;dir/?.lua', 'bb', 'n'))").String);
			Assert.AreEqual(7, s.DoString("LUA_PATH = 'x?;dir/?.lua' return (require(n))").Number);
			Assert.IsTrue(s.DoString("local t = ('aZ\\u{e9}[`{'):rep(3e5) return t:upper() == ('AZ\\u{e9}[`{'):rep(3e5) and t:lower() == ('az\\u{e9}[`{'):rep(3e5)").Boolean);
			Assert.AreEqual("a|abc|", Sandbox(LuaVersion.Lua52, 0).DoString("return string.format('%.3s|%.3s|', 'a\\0bc', 'abcd')").String);
			Assert.IsTrue(s.DoString("return string.contains(('a'):rep(3e4) .. 'b', ('a'):rep(1e4) .. 'b') and string.contains('a', '') and not string.contains('a', 'b')").Boolean);
		}

		class OneFile : Loaders.ScriptLoaderBase
		{
			public override bool ScriptFileExists(string name) { return name.StartsWith("dir/", StringComparison.Ordinal); }
			public override object LoadFile(string file, Table globalContext) { return "return 7"; }
		}

		// string.format keeps its buffer for the next call. The handler comes in the middle of one and can format too: %-3d is one that needs it.
		[Test]
		public void Limits_AHandlerThatFormatsInsideAFormat()
		{
			Script s = Sandbox(LuaVersion.Lua55, 0);
			DynValue inner = s.DoString("return function() return string.format('%s-%d', 'inner', 5) .. string.format('%-3d|', 5) end");
			DynValue outer = s.DoString("q = ('ab'):rep(5e5) p = ('x%%'):rep(5e4) return function() return string.format('%q', q) == '\"' .. q .. '\"', string.format(p) == ('x%'):rep(5e4) end");
			int looks = 0;
			s.Options.InterruptHandler = n => { looks++; Assert.AreEqual("inner-55  |", s.Call(inner).String); return false; };
			DynValue same = s.Call(outer);
			Assert.Greater(looks, 10);
			Assert.IsTrue(same.Tuple[0].Boolean, "%q");
			Assert.IsTrue(same.Tuple[1].Boolean, "many fields");
		}
	}
}
