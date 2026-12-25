using System;
using System.Linq;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class Lua55HostTests
	{
		static Script Lua55()
		{
			return new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
		}

		static Script Lua52()
		{
			return new Script(CoreModules.Preset_Default, LuaVersion.Lua52);
		}

		[Test]
		public void Lua55_IsTheDefaultAndLua52AChoice()
		{
			// The runner can make Lua 5.2 the default of a whole run (MOONSHARP_TEST_LUA).
			if (Environment.GetEnvironmentVariable("MOONSHARP_TEST_LUA") == null)
				Assert.AreEqual(LuaVersion.Lua55, Script.DefaultOptions.LanguageVersion);

			Assert.AreEqual(Script.DefaultOptions.LanguageVersion, new Script().Options.LanguageVersion);
			Assert.AreEqual(Script.DefaultOptions.LanguageVersion, new Script(CoreModules.Preset_HardSandbox).Options.LanguageVersion);

			Script script = Lua52();
			Assert.AreEqual(LuaVersion.Lua52, script.Options.LanguageVersion);
			// What a Lua 5.2 script has and a Lua 5.5 one has not, and the reverse.
			Assert.AreEqual("function nil nil", script.DoString("return type(bit32.band) .. ' ' .. tostring(math.type) .. ' ' .. tostring(math.maxinteger)").String);
			Assert.AreEqual("nil function integer", Lua55().DoString("return tostring(bit32) .. ' ' .. type(math.type) .. ' ' .. math.type(math.maxinteger)").String);
		}

		[Test]
		public void Lua55_ScriptKeepsItsVersion()
		{
			Script script = Lua55();

			Assert.AreEqual(LuaVersion.Lua55, script.Options.LanguageVersion);
			Assert.Throws<InvalidOperationException>(() => script.Options.LanguageVersion = LuaVersion.Lua52);
			Assert.Throws<ArgumentOutOfRangeException>(() => new Script(CoreModules.None, (LuaVersion)53));
			// Setting the version it has is not a change.
			script.Options.LanguageVersion = LuaVersion.Lua55;
		}

		[Test]
		public void Lua55_Lua52ScriptNeverMakesAnInteger()
		{
			Script script = Lua52();

			foreach (string code in new string[] { "1", "#'abc'", "3 % 2", "select('#', 1, 2)", "math.floor(2.5)", "tonumber('7')", "string.len('ab')", "#{1, 2}", "({string.find('abc', 'b')})[1]", "math.random(3, 3)", "tonumber('ff', 16)" })
			{
				DynValue v = script.DoString("return " + code);

				Assert.AreEqual(DataType.Number, v.Type, code);
				Assert.IsFalse(v.IsInteger, code);
			}

			DynValue keys = script.DoString("local t = {10, 20, x = 1} local n = 0 for k in pairs(t) do if type(k) == 'number' then n = n + k end end return n, (next({5}))");
			Assert.IsFalse(keys.Tuple[0].IsInteger);
			Assert.IsFalse(keys.Tuple[1].IsInteger);

			// The operators of Lua 5.3 are no syntax here: '|' starts the fork's lambda, '//' is nothing.
			Assert.Throws<SyntaxErrorException>(() => script.DoString("return 7 // 2"));
			Assert.Throws<SyntaxErrorException>(() => script.DoString("return 1 << 2"));
		}

		[Test]
		public void Lua55_IntegerIsANumberForTheHost()
		{
			Script script = Lua55();
			DynValue i = script.DoString("return 9007199254740993");
			DynValue f = script.DoString("return 3.0");

			Assert.AreEqual(DataType.Number, i.Type);
			Assert.IsTrue(i.IsInteger);
			Assert.AreEqual(9007199254740993L, i.Integer);
			// The nearest double, as a host that knows only doubles has always got.
			Assert.AreEqual(9007199254740992.0, i.Number);
			Assert.AreEqual("9007199254740993", i.ToPrintString());

			Assert.AreEqual(DataType.Number, f.Type);
			Assert.IsFalse(f.IsInteger);
			Assert.AreEqual(3.0, f.Number);
		}

		[Test]
		public void Lua55_HostGivesIntegers()
		{
			Script script = Lua55();
			script.Globals["big"] = DynValue.NewInteger(long.MaxValue);
			script.Globals["three"] = DynValue.NewInteger(3);
			script.Globals["half"] = DynValue.NewNumber(0.5);

			Assert.AreEqual("integer 9223372036854775807 -9223372036854775808 integer 6 float 3.5",
				script.DoString("return math.type(big) .. ' ' .. big .. ' ' .. big + 1 .. ' ' .. math.type(three * 2) .. ' ' .. three * 2 .. ' ' .. math.type(three + half) .. ' ' .. three + half").String);

			Assert.IsTrue(DynValue.NewInteger(3).Equals(DynValue.NewNumber(3)));
			Assert.IsFalse(DynValue.NewInteger(9007199254740993L).Equals(DynValue.NewNumber(9007199254740992.0)));
			Assert.AreEqual(DynValue.NewInteger(3).GetHashCode(), DynValue.NewNumber(3).GetHashCode());
		}

		[Test]
		public void Lua55_TableKeysFromTheHost()
		{
			Script script = Lua55();
			Table t = script.DoString("return { 'a', 'b', [2^53] = 'c', [1.5] = 'd' }").Table;

			Assert.AreEqual("a", t.Get(1).String);
			Assert.AreEqual("a", t.Get(DynValue.NewInteger(1)).String);
			Assert.AreEqual("b", t.Get(DynValue.NewNumber(2.0)).String);
			Assert.AreEqual("c", t.Get(DynValue.NewInteger(9007199254740992L)).String);
			Assert.AreEqual(2, t.Length);

			int integers = 0, floats = 0;

			foreach (TablePair pair in t.Pairs)
			{
				if (pair.Key.IsInteger) integers++; else floats++;
			}

			// 1, 2 and 2^53 come back as integers, as next gives them to the script; 1.5 stays a float.
			Assert.AreEqual(3, integers);
			Assert.AreEqual(1, floats);

			t.Set(DynValue.NewInteger(long.MaxValue), DynValue.NewString("max"));
			Assert.AreEqual("max", script.Call(script.DoString("return function(t) return t[math.maxinteger] end"), t).String);
			Assert.IsTrue(t.Get(DynValue.NewNumber(9223372036854775808.0)).IsNil());
		}

		[Test]
		public void Lua55_AnIntegerInALua52ScriptStaysANumber()
		{
			// Not a supported mix, but it must not break anything: the script sees a number and computes with it.
			Script script = Lua52();
			script.Globals["n"] = DynValue.NewInteger(41);
			DynValue r = script.DoString("local t = {} t[n] = 'x' return type(n), n + 1, n < 42.5, n == 41, tostring(n), t[41], n .. ''");

			Assert.AreEqual("number", r.Tuple[0].String);
			Assert.AreEqual(42, r.Tuple[1].Number);
			Assert.IsTrue(r.Tuple[2].Boolean);
			Assert.IsTrue(r.Tuple[3].Boolean);
			Assert.AreEqual("41", r.Tuple[4].String);
			Assert.AreEqual("x", r.Tuple[5].String);
			Assert.AreEqual("41", r.Tuple[6].String);
		}

		[Test]
		public void Lua55_LimitsCountIntegerCode()
		{
			// The integer instructions are instructions like the others: the host's budget stops them, in the
			// loop of Lua 5.5 and in its operators.
			foreach (string code in new string[] {
				"local s = 0 for i = 1, math.maxinteger do s = (s + i * 3) // 2 | 1 end",
				"local i = 0 while true do i = i + 1 end",
				"for i = math.maxinteger, math.mininteger, -1 do end" })
			{
				Script script = Lua55();
				script.Options.InterruptHandler = n => n >= 100000;

				ScriptInterruptedException ex = Assert.Throws<ScriptInterruptedException>(() => script.DoString(code), code);
				Assert.Less(ex.Instructions, 110000, code);
			}

			Script limited = Lua55();
			limited.MemoryLimit = 4 * 1024 * 1024;
			DynValue r = limited.DoString("return pcall(function() local t = {} for i = 1, math.maxinteger do t[i] = i << 3 end end)");

			Assert.IsFalse(r.Tuple[0].Boolean);
			StringAssert.EndsWith("not enough memory", r.Tuple[1].String);
		}

		[Test]
		public void Lua55_Lua52ScriptHasNoLua55Library()
		{
			Script script = Lua52();

			Assert.AreEqual("nil nil nil nil nil nil function function function",
				script.DoString("return table.concat({ tostring(utf8), tostring(warn), tostring(string.pack), tostring(math.type), tostring(table.move), tostring(coroutine.isyieldable), type(unpack), type(loadstring), type(table.maxn) }, ' ')").String);
			Assert.AreEqual(DataType.Table, script.Globals.Get("bit32").Type);
		}

		[Test]
		public void Lua55_SandboxPresetsKeepTheirShape()
		{
			// The Lua 5.5 library replaces what a preset holds and adds utf8 next to string; it adds no module.
			Script script = new Script(CoreModules.Preset_HardSandbox, LuaVersion.Lua55);

			Assert.AreEqual("table nil nil nil nil nil function",
				script.DoString("return table.concat({ type(utf8), type(os), type(io), type(load), type(coroutine), type(bit32), type(string.pack) }, ' ')").String);

			Script bare = new Script(CoreModules.None, LuaVersion.Lua55);
			Assert.AreEqual(DataType.Nil, bare.Globals.Get("utf8").Type);
			Assert.AreEqual(DataType.Nil, bare.Globals.Get("warn").Type);
			Assert.AreEqual(3, bare.DoString("return 7 // 2").Integer);
		}

		[Test]
		public void Lua55_WarningsGoToTheHost()
		{
			Script script = Lua55();
			string printed = "", warned = "";
			script.Options.DebugPrint = s => printed += s + "|";

			script.DoString("warn('off by default') warn('@on') warn('a', 'b', 1) warn('@unknown') warn('@off') warn('c')");
			Assert.AreEqual("Lua warning: ab1|", printed);

			script.Options.WarningHandler = s => warned += s + "|";
			script.DoString("warn('@on') warn('to the handler')");
			Assert.AreEqual("Lua warning: to the handler|", warned);
			Assert.AreEqual("Lua warning: ab1|", printed);
		}

		[Test]
		public void Lua55_Utf8ReadsText()
		{
			Script script = Lua55();

			// What utf8.char writes is the character, as a literal and a text from C# have it.
			Assert.AreEqual("\u20AC", script.DoString("return utf8.char(0x20AC)").String);
			Assert.AreEqual(1, script.DoString("return #utf8.char(0x20AC)").Integer);

			// A char is one code point, a surrogate pair is one.
			script.Globals["text"] = "a\u20AC\U0001F600\u00E9";
			Assert.AreEqual("4 97 8364 128512 233", script.DoString("return utf8.len(text) .. ' ' .. table.concat({ utf8.codepoint(text, 1, -1) }, ' ')").String);
			Assert.AreEqual("1:97 2:8364 3:128512 5:233 ", script.DoString("local r = '' for p, c in utf8.codes(text) do r = r .. p .. ':' .. c .. ' ' end return r").String);
			Assert.AreEqual(1, script.DoString("return utf8.len('\u00E9')").Integer);
			Assert.AreEqual(1, script.DoString(@"return utf8.len('\u{20AC}')").Integer);

			// UTF-8 bytes from a file or a socket: the host decodes them, the script gets text.
			script.Globals["decoded"] = System.Text.Encoding.UTF8.GetString(new byte[] { 0xC3, 0xA9, 0xE2, 0x82, 0xAC });
			Assert.AreEqual("2 233 8364", script.DoString("return utf8.len(decoded) .. ' ' .. table.concat({ utf8.codepoint(decoded, 1, -1) }, ' ')").String);

			// The rest of the library on text. Lua 5.5.1 gives other results for these, since its strings are
			// bytes; what is the same in both is in Lua55LibraryTests. The last one: UTF-8 bytes that a script
			// holds, one in each char, are chars of their own.
			string[] cases =
			{
				@"local s = utf8.char(72, 228, 8364, 0x10FFFF) return #s, utf8.codepoint(s, 1, -1)",
				@"5 72 228 8364 1114111",
				@"return utf8.codepoint(utf8.charpattern, 1, -1, true)",
				@"91 94 56320 45 57343 93 91 56320 45 57343 93 42",
				@"return utf8.char(0xe9) == ""\u{e9}"", utf8.char(0xe9) == ""é"", #utf8.char(0x1F600), utf8.char(0x1F600) == ""\u{1F600}"", pcall(utf8.char, 0x110000)",
				@"true true 2 true false bad argument #1 to 'utf8.char' (value out of range)",
				@"return utf8.len(""h\u{e4}l\u{20AC}""), utf8.len(utf8.char(0xD800)), utf8.len(""h\u{e4}l"", -1), utf8.len(""\u{1F600}x"", 2)",
				@"4 nil 1 nil 2",
				@"return utf8.codepoint(""h\u{e4}l\u{20AC}\u{1F600}"", 1, -1)",
				@"104 228 108 8364 128512",
				@"return pcall(utf8.codepoint, utf8.char(0xDC00))",
				@"false invalid UTF-8 code",
				@"return utf8.codepoint(utf8.char(0xDC00), 1, 1, true), utf8.len(utf8.char(0xD800), 1, -1, true), utf8.len(""\u{D800}\u{DC00}""), ""\u{D800}\u{DC00}"" == utf8.char(0x10000)",
				@"56320 1 1 true",
				@"local s = ""h\u{1F600}l\u{e4}"" return utf8.offset(s, 3), utf8.offset(s, -1), utf8.offset(s, 0, 3), utf8.offset(s, 2)",
				@"4 5 2 2 3",
				@"return pcall(utf8.offset, ""h\u{1F600}"", 1, 3)",
				@"false initial position is a continuation byte",
				@"local t = {} for p, c in utf8.codes(""h\u{e4}\u{1F600}x"") do t[#t + 1] = p .. "":"" .. c end return table.concat(t, "" "")",
				@"1:104 2:228 3:128512 5:120",
				@"return select(2, pcall(function() for p, c in utf8.codes(""a"" .. utf8.char(0xD800) .. ""b"") do end end)):match(""invalid UTF%-8 code$"")",
				@"invalid UTF-8 code",
				@"local n = 0 for p, c in utf8.codes(""a"" .. utf8.char(0xD800) .. ""b"", true) do n = n + c end return n",
				@"55491",
				@"local t = {} for ch in (""h\u{e4}\u{1F600}x""):gmatch(utf8.charpattern) do t[#t + 1] = #ch end return table.concat(t, "" "")",
				@"1 1 2 1",
				@"return utf8.len(""\xC3\xA9""), utf8.codepoint(""\xC3\xA9"", 1, -1)",
				@"2 195 169",
			};

			for (int i = 0; i < cases.Length; i += 2)
			{
				DynValue v = script.DoString(cases[i]);
				string got = string.Join(" ", (v.Type == DataType.Tuple ? v.Tuple : new[] { v }).Select(x => x.ToPrintString(script)).ToArray());
				Assert.AreEqual(cases[i + 1], got, cases[i]);
			}
		}

		[Test]
		public void Lua55_LibraryWorkCountsForTheLimits()
		{
			foreach (string code in new string[] {
				"local s = ('a'):rep(100000) while true do utf8.len(s) end",
				"local s = ('a'):rep(100000) while true do string.unpack(('b'):rep(1000), s) end",
				"local t = setmetatable({}, { __index = function(t, i) return i end }) for i, v in ipairs(t) do end",
				"local t = {} while true do table.move({1, 2, 3}, 1, 3, 1, t) end" })
			{
				Script script = Lua55();
				int looks = 0;
				script.Options.InterruptHandler = n => ++looks == 10;

				ScriptInterruptedException ex = Assert.Throws<ScriptInterruptedException>(() => script.DoString(code), code);

				// The handler looks every 10,000 instructions, and far more often where a call goes over a long string.
				if (code.Contains("100000"))
					Assert.Less(ex.Instructions, 5000, code);
			}
		}

		const string Closer = @"
			log = {}
			function mk(name) return setmetatable({}, { __close = function(_, e) log[#log + 1] = name .. ':' .. tostring(e) end }) end
			function seen() local s = table.concat(log, ' ') log = {} return s end";

		[Test]
		public void Lua55_AttributesAreNoLua52Syntax()
		{
			Script script = Lua52();

			Assert.Throws<SyntaxErrorException>(() => script.DoString("local x <const> = 1"));
			Assert.Throws<SyntaxErrorException>(() => script.DoString("local x <close> = nil"));
			// The loop variable of Lua 5.2 is an ordinary local.
			Assert.AreEqual(12, script.DoString("local s = 0 for i = 1, 2 do i = i * 4 s = s + i end for k in pairs({ 1 }) do k = 5 end return s").Number);
			Assert.IsTrue(script.DoString("return coroutine.close == nil").Boolean);
		}

		[Test]
		public void Lua55_ToBeClosedSurvivesADump()
		{
			Script script = Lua55();
			script.DoString(Closer);
			DynValue f = script.LoadString(@"
				local c <const> = '2'
				for v in function(_, i) if not i then return 1 end end, nil, nil, mk('loop') do
					local x <close> = mk('x' .. c)
					if v == 1 then break end
				end
				local function g() local y <close> = mk('y') return 'r' end
				return g() .. ' ' .. seen()");

			using (System.IO.MemoryStream ms = new System.IO.MemoryStream())
			{
				script.Dump(f, ms);
				ms.Seek(0, System.IO.SeekOrigin.Begin);

				Assert.AreEqual("r x2:nil loop:nil y:nil", script.Call(script.LoadStream(ms)).String);
			}
		}

		[Test]
		public void Lua55_ClosingAndTheHost()
		{
			Script script = Lua55();
			script.DoString(Closer);
			script.Globals["fail"] = (Action)(() => { throw new ScriptRuntimeException("from the host"); });
			script.Globals["crash"] = (Action)(() => { throw new InvalidOperationException("not a script error"); });

			// An error that leaves the script for the host closes on its way.
			ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => script.DoString("local x <close> = mk('x') fail()"));
			StringAssert.Contains("from the host", ex.Message);
			StringAssert.Contains("x:", script.DoString("return seen()").String);
			StringAssert.Contains("from the host", script.DoString("return (select(2, pcall(function() local y <close> = mk('y') fail() end))) .. seen()").String);

			// The error of a __close is the error the host gets.
			ex = Assert.Throws<ScriptRuntimeException>(() => script.DoString("local x <close> = setmetatable({}, { __close = function() error('closing', 0) end }) error('body', 0)"));
			Assert.AreEqual("closing", ex.Message);

			// An exception that is no script error is the host stopping the script: no Lua code runs any more, so the
			// Lua handlers are not called, through the frames of functions and of pcall, which does not catch it.
			InvalidOperationException crash = Assert.Throws<InvalidOperationException>(() => script.DoString(@"
				local outer <close> = mk('outer')
				local function f()
					local inner <close> = mk('inner')
					local failing <close> = setmetatable({}, { __close = function() error('in a handler') end })
					crash()
				end
				pcall(f)
				ran = true"));
			Assert.AreEqual("not a script error", crash.Message);
			Assert.AreEqual("| a:nil nil",
				script.DoString("local s = seen() do local a <close> = mk('a') end return s .. '| ' .. seen() .. ' ' .. tostring(ran)").String);

			// In a coroutine, which is dead afterwards.
			Assert.Throws<InvalidOperationException>(() => script.DoString(@"
				co = coroutine.create(function() local c <close> = mk('co') coroutine.yield() crash() end)
				coroutine.resume(co)
				local main <close> = mk('main')
				coroutine.resume(co)"));
			Assert.AreEqual(" dead", script.DoString("return seen() .. ' ' .. coroutine.status(co)").String);

			// A Lua function that the host calls directly.
			DynValue direct = script.DoString("return function() local d <close> = mk('direct') crash() end");
			Assert.Throws<InvalidOperationException>(() => script.Call(direct));
			Assert.Throws<InvalidOperationException>(() => direct.Function.Call());
			Assert.AreEqual("", script.DoString("return seen()").String);

			// A __close that is a C# function is the host's own clean-up: each is called once, the last declared
			// first, with the exception's message, whatever one of them throws. A call into the script from one
			// is refused with a stop.
			var hostLog = new System.Collections.Generic.List<string>();
			script.Globals["hostClose"] = (Action<Table, string>)((t, e) => hostLog.Add(t.Get("name").String + ":" + e));
			script.Globals["hostThrows"] = (Action<Table, string>)((t, e) => { hostLog.Add("throws"); throw new InvalidOperationException("in clean-up"); });
			script.Globals["hostCalls"] = DynValue.NewCallback((context, args) =>
			{
				try
				{
					context.Call(args[0].Table.Get("fn"));
					hostLog.Add("called");
				}
				catch (ScriptInterruptedException refused)
				{
					hostLog.Add("refused:" + refused.Message);
					throw;
				}

				return DynValue.Nil;
			});

			string hostClosers = @"
				luaRan = false
				local function h(name, close) return setmetatable({ name = name, fn = function() luaRan = true end }, { __close = close }) end
				local a <close> = h('a', hostClose)
				local l <close> = mk('lua')
				local function f()
					local b <close> = h('b', hostCalls)
					local c <close> = h('c', hostThrows)
					local d <close> = h('d', hostClose)
					STOP
				end
				pcall(f)";

			Assert.Throws<InvalidOperationException>(() => script.DoString(hostClosers.Replace("STOP", "crash()")));
			Assert.AreEqual("d:not a script error|throws|refused:the script is being stopped: not a script error|a:not a script error", string.Join("|", hostLog));
			Assert.AreEqual("false ", script.DoString("return tostring(luaRan) .. ' ' .. seen()").String);

			// The same for an interrupt, and the host can call the script again afterwards.
			hostLog.Clear();
			script.Options.InterruptHandler = n => n >= 20000;
			Assert.Throws<ScriptInterruptedException>(() => script.DoString(hostClosers.Replace("STOP", "while true do end")));
			script.Options.InterruptHandler = null;
			Assert.AreEqual(4, hostLog.Count);
			StringAssert.StartsWith("d:script interrupted by the host after ", hostLog[0]);
			StringAssert.StartsWith("refused:the script is being stopped: script interrupted", hostLog[2]);
			Assert.AreEqual("false ", script.DoString("return tostring(luaRan) .. ' ' .. seen()").String);

			// For a script error they are called as the Lua ones are, and may call the script.
			hostLog.Clear();
			script.Globals["hostThrows"] = script.Globals["hostClose"];
			Assert.Throws<ScriptRuntimeException>(() => script.DoString(hostClosers.Replace("STOP", "error('e', 0)").Replace("pcall(f)", "f()")));
			Assert.AreEqual("d:e|c:e|called|a:e", string.Join("|", hostLog));
			Assert.AreEqual("true lua:e", script.DoString("return tostring(luaRan) .. ' ' .. seen()").String);

			// A function the host calls closes as any other.
			DynValue f = script.DoString("return function(v) local x <close> = mk('call') return v + 1 end");
			Assert.AreEqual(8, script.Call(f, 7).Number);
			Assert.AreEqual("call:nil", script.DoString("return seen()").String);

			// __close is called from C#, as a metamethod of the fork is: it cannot yield.
			DynValue r = script.DoString(@"
				local co = coroutine.create(function() local x <close> = setmetatable({}, { __close = function() coroutine.yield(1) end }) end)
				return coroutine.resume(co)");
			Assert.IsFalse(r.Tuple[0].Boolean);
			StringAssert.Contains("yield", r.Tuple[1].String);
		}

		[Test]
		public void Lua55_ClosingCountsForTheLimits()
		{
			foreach (string code in new string[] {
				"local x <close> = setmetatable({}, { __close = function() while true do end end })",
				"while true do local x <close> = setmetatable({}, { __close = function() end }) end",
				"for v in function() return 1 end, nil, nil, setmetatable({}, { __close = function() end }) do end",
				"local x <close> = setmetatable({}, { __close = function() while true do end end }) error('e')" })
			{
				Script script = Lua55();
				script.Options.InterruptHandler = n => n >= 100000;

				Assert.Throws<ScriptInterruptedException>(() => script.DoString(code), code);
				// Nothing of the interrupted run is closed later.
				Assert.AreEqual(1, script.DoString("do local y <close> = nil end return 1").Number, code);
			}

			// After an interrupt no handler runs: the host has stopped the script.
			Script stopped = Lua55();
			stopped.Options.InterruptHandler = n => n >= 100000;
			stopped.DoString(@"
				log = ''
				function run()
					local a <close> = setmetatable({}, { __close = function() log = log .. 'a' end })
					local b <close> = setmetatable({}, { __close = function() log = log .. 'b' while true do end end })
					local c <close> = setmetatable({}, { __close = function(_, e) log = log .. 'c' .. tostring(e ~= nil) end })
					while true do end
				end");
			Assert.Throws<ScriptInterruptedException>(() => stopped.DoString("run()"));
			stopped.Options.InterruptHandler = null;
			Assert.AreEqual("", stopped.DoString("return log").String);
			Assert.AreEqual(1, stopped.DoString("do local y <close> = nil end return 1").Number);

			// The list of waiting values is counted memory like the stack: a deep recursion that holds one per
			// frame ends as a stack overflow or as not enough memory, never as a crash of the host.
			Script limited = Lua55();
			limited.MemoryLimit = 8 * 1024 * 1024;
			DynValue r = limited.DoString(@"
				local m = { __close = function() end }
				local function f(n) local x <close> = setmetatable({}, m) return f(n + 1) end
				return pcall(f, 1)");
			Assert.IsFalse(r.Tuple[0].Boolean);
		}

		// A value that is opened at the last level of the native stack is closed like the others when its handler is
		// a C# function: a recursion through gsub opened 200 and closed 199, and a file or a lock of the host stayed
		// open. On a small stack the last level is the one that the stack allows.
		[Test]
		public void Lua55_ACSharpCloseRunsAtTheLastNativeLevel()
		{
			foreach (int kilobytes in new[] { 0, 256 })
			{
				string result = null;
				int closed = 0;

				var thread = new System.Threading.Thread(() =>
				{
					Script script = Lua55();
					script.Globals["hostClose"] = DynValue.NewCallback((c, a) => { closed++; return DynValue.Nil; });
					result = script.DoString(@"
						local opened, mt = 0, { __close = hostClose }
						local function f(s)
							opened = opened + 1
							local c <close> = setmetatable({}, mt)
							return (s:gsub('.', f))
						end
						local ok, e = pcall(f, 'a')
						return opened .. ' ' .. tostring(ok) .. ' ' .. tostring(e):match('C stack overflow')").String;
				}, kilobytes * 1024);

				thread.Start();
				thread.Join();
				Assert.AreEqual(closed + " false C stack overflow", result, kilobytes + " KB");
				Assert.Greater(closed, 10, kilobytes + " KB");
			}
		}

		// Every way that Lua code could run while a stop by the host travels up: close handlers, the closing value
		// of a generic for, message handlers, coroutines that wait or run, nested and mutual, inside library
		// functions that call back. Stopped at the 1st to the 20th look of the handler and at some later ones, each run
		// ends at once, and no Lua code runs after the stop: the first shape, which starts itself again from its
		// handler inside gsub, ran for minutes when the handlers were still called.
		[Test]
		public void Lua55_NoLuaCodeRunsAfterAStopByTheHost()
		{
			string[] shapes = {
				@"local function f(s)
					local x <close> = setmetatable({}, { __close = function() mark() f(s) end })
					return (s:gsub('.', f))
				end
				return f('a')",
				@"local function f(n)
					local x <close> = setmetatable({}, { __close = function() mark() while true do end end })
					local y <close> = setmetatable({}, { __close = function() mark() f(n + 1) end })
					return f(n + 1) + 1
				end
				return f(1)",
				@"local function f()
					for i in function() return 1 end, nil, nil, setmetatable({}, { __close = function() mark() f() end }) do
						table.sort({ 3, 2, 1 }, function(a, b) f() return a < b end)
					end
				end
				f()",
				@"local function f()
					return xpcall(function() local x <close> = setmetatable({}, { __close = function() mark() f() end }) error('e') end,
						function(m) mark() f() error(m) end)
				end
				f() while true do end",
				@"local function f()
					local co = coroutine.wrap(function()
						local x <close> = setmetatable({}, { __close = function() mark() f() end })
						coroutine.yield(1)
						f()
					end)
					local waiting = coroutine.create(function() local w <close> = setmetatable({}, { __close = function() mark() f() end }) coroutine.yield() end)
					coroutine.resume(waiting)
					co() co()
				end
				f()",
				@"local g
				local function f()
					local x <close> = setmetatable({}, { __close = function() mark() g() end })
					return pcall(g)
				end
				g = function()
					local co = coroutine.create(function() local y <close> = setmetatable({}, { __close = function() mark() f() end }) f() end)
					coroutine.resume(co)
					coroutine.close(co)
					return setmetatable({}, { __index = function() return f() end }).k
				end
				f()",
				@"local keep = {}
				local function f()
					local x <close> = setmetatable({}, { __close = function() mark() for i = 1, 1e9 do keep[#keep + 1] = ('x'):rep(1000) .. i end end })
					for i = 1, 1e9 do keep[#keep + 1] = { i } if i % 50 == 0 then pcall(f) end end
				end
				f()",
				@"local function f()
					local x <close> = setmetatable({}, { __close = function() mark() f() end })
					host(f)
				end
				f()",
			};

			foreach (string shape in shapes)
			{
				foreach (int at in Enumerable.Range(1, 20).Concat(new[] { 30, 60, 100, 200 }))
				{
					Script script = Lua55();
					bool stop = false;
					int after = 0, asked = 0, looks = 0;
					int point = at;

					// From the stop on: what the script does before it is its own time (errors through 100 levels
					// of xpcall take two seconds on Mono).
					var watch = new System.Diagnostics.Stopwatch();

					script.MemoryLimit = 16 * 1024 * 1024;
					script.Options.InterruptHandler = n =>
					{
						if (stop)
							asked++;
						else if (++looks == point)
						{
							stop = true;
							watch.Start();
						}

						return stop;
					};
					script.Globals["mark"] = (Action)(() => { if (stop) after++; });
					script.Globals["host"] = (Action<Closure>)(f => f.Call());

					Exception ended = null;

					try
					{
						script.DoString(shape);
					}
					catch (Exception ex)
					{
						ended = ex;
					}

					string where = shape.Substring(0, 60) + " stopped at look " + at;
					Assert.IsTrue(ended is ScriptInterruptedException || ended is ScriptRuntimeException, where + ": " + ended);
					Assert.AreEqual(0, after, where + ": Lua code after the stop");
					Assert.IsTrue(asked <= 2, where + ": the handler was asked " + asked + " times after it said stop");
					// Close handlers that ran on took minutes. Mono on a busy machine needs up to 2 s to unwind.
					Assert.IsTrue(watch.ElapsedMilliseconds < 10000, where + ": ended " + watch.ElapsedMilliseconds + " ms after the stop");

					// The script is usable, and nothing of the stopped run is closed later.
					script.Options.InterruptHandler = null;
					after = 0;
					stop = true;
					Assert.AreEqual(1, script.DoString("do local y <close> = nil end return 1").Number, where);
					Assert.AreEqual(0, after, where);
				}
			}
		}

		// What a script and a host read about the version: _VERSION is Lua's own text in a Lua 5.5 script, because
		// libraries match it; _MOONSHARP.luacompat follows the script; a value without a script writes a float as
		// the default version does.
		[Test]
		public void Lua55_TheVersionAsScriptAndHostReadIt()
		{
			Assert.AreEqual("Lua 5.5|5.5|5", new Script(LuaVersion.Lua55).DoString("return _VERSION .. '|' .. _MOONSHARP.luacompat .. '|' .. _VERSION:match('Lua (%d)%.%d')").String);
			Assert.AreEqual("MoonSharp " + Script.VERSION + "|5.2", new Script(LuaVersion.Lua52).DoString("return _VERSION .. '|' .. _MOONSHARP.luacompat").String);
			Assert.AreEqual(Script.VERSION, new Script(LuaVersion.Lua55).DoString("return _MOONSHARP.version").String);
			Assert.AreEqual("5.5", Script.LUA_VERSION);
			Assert.IsNotNull(new Script(LuaVersion.Lua52).Globals.Get("string").Table);
			Assert.Throws<ArgumentOutOfRangeException>(() => new Script((LuaVersion)53));

			var ex = Assert.Throws<InvalidOperationException>(() => new Script(LuaVersion.Lua55).Options.LanguageVersion = LuaVersion.Lua52);
			StringAssert.Contains("new Script(LuaVersion.Lua52)", ex.Message);

			LuaVersion saved = Script.DefaultOptions.LanguageVersion;

			try
			{
				DynValue five = DynValue.NewNumber(5.0), whole = DynValue.NewNumber(5), tuple = DynValue.NewTuple(DynValue.NewNumber(1.0), DynValue.NewString("a"));

				Script.DefaultOptions.LanguageVersion = LuaVersion.Lua55;
				Assert.AreEqual("5.0|5.0|5|5|1.0\ta", five.CastToString() + "|" + five.ToPrintString() + "|" + whole.CastToString() + "|" + whole.ToPrintString() + "|" + tuple.ToPrintString());

				Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;
				Assert.AreEqual("5|5|5|5|1\ta", five.CastToString() + "|" + five.ToPrintString() + "|" + whole.CastToString() + "|" + whole.ToPrintString() + "|" + tuple.ToPrintString());

				// With a script, its version; a Lua 5.2 script prints as ever whatever the default is.
				Script.DefaultOptions.LanguageVersion = LuaVersion.Lua55;
				Assert.AreEqual("5", five.CastToString(new Script(LuaVersion.Lua52)));
				Assert.AreEqual("5 5", new Script(LuaVersion.Lua52).DoString("return tostring(10 / 2) .. ' ' .. (10 / 2)").String);
			}
			finally
			{
				Script.DefaultOptions.LanguageVersion = saved;
			}
		}

		[Test]
		public void Lua55_DeclarationsAreNoLua52Syntax()
		{
			Script script = Lua52();

			// 'global' is a name like any other, and a declaration is two names in a row.
			Assert.AreEqual(3, script.DoString("global = 3 return global").Number);
			Assert.Throws<SyntaxErrorException>(() => script.DoString("global x"));
			Assert.Throws<SyntaxErrorException>(() => script.DoString("global function f() end"));
			Assert.Throws<SyntaxErrorException>(() => script.DoString("local function f(...t) end"));

			// What Lua 5.4 changed stays as Lua 5.2 has it: a label may repeat one of a block around it,
			// 'a <= b' falls back to 'not (b < a)', and __eq is asked only when both operands share it.
			Assert.AreEqual(1, script.DoString("::a:: do ::a:: end return 1").Number);
			Assert.IsTrue(script.DoString("local m = { __lt = function() return false end } return setmetatable({}, m) <= setmetatable({}, m)").Boolean);
			Assert.IsFalse(script.DoString("return setmetatable({}, { __eq = function() return true end }) == {}").Boolean);
		}

		[Test]
		public void Lua55_DeclarationsSurviveADump()
		{
			Script script = Lua55();
			DynValue f = script.LoadString(@"
				global <const> *
				global total = 'sum'
				local function count(...values) values.n = select('#', 'a', 'b') return select('#', ...), values[1] end
				local a, b = count('x', 'y', 'z')
				return total .. ' ' .. a .. ' ' .. b .. ' ' .. tostring(pcall(load, 'global total = 2'))");

			using (System.IO.MemoryStream ms = new System.IO.MemoryStream())
			{
				script.Dump(f, ms);
				ms.Seek(0, System.IO.SeekOrigin.Begin);

				DynValue loaded = script.LoadStream(ms);
				Assert.AreEqual("sum 2 x true", script.Call(loaded).String);

				// The definition runs again: the global is there now.
				ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => script.Call(loaded));
				StringAssert.Contains("global 'total' already defined", ex.Message);
			}

			// The table of a named vararg parameter is counted memory.
			Script limited = Lua55();
			limited.MemoryLimit = 4 * 1024 * 1024;
			DynValue r = limited.DoString(@"
				local keep = {}
				local function f(...t) keep[#keep + 1] = t end
				return pcall(function() while true do f(1, 2, 3, 4, 5, 6, 7, 8) end end)");
			Assert.IsFalse(r.Tuple[0].Boolean);
			StringAssert.EndsWith("not enough memory", r.Tuple[1].String);
		}

		static byte[] DumpOf(Script script, string code, bool locations)
		{
			using (System.IO.MemoryStream ms = new System.IO.MemoryStream())
			{
				script.Dump(script.LoadString(code), ms, locations);
				return ms.ToArray();
			}
		}

		[Test]
		public void Lua55_DumpKeepsIntegers()
		{
			Script script = Lua55();

			foreach (bool locations in new bool[] { true, false })
			{
				byte[] dump = DumpOf(script, @"
					local n = 0
					for i = math.maxinteger - 2, math.maxinteger do n = n + 1 end
					return n, math.type(3), math.type(3.0), 9007199254740993, 7 // 2, 1 << 62, math.type(2^53)", locations);

				DynValue r = script.Call(script.LoadStream(new System.IO.MemoryStream(dump)));
				Assert.AreEqual("3|integer|float|9007199254740993|3|4611686018427387904|float",
					string.Join("|", System.Linq.Enumerable.Select(r.Tuple, v => v.ToPrintString())));
			}
		}

		[Test]
		public void Lua55_DumpNamesItsLanguageVersion()
		{
			Script lua52 = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52).AllowingDumps();
			Script lua55 = Lua55();
			lua52.Options.RegisterVm = lua55.Options.RegisterVm = false; // with it a dump has one more flag

			foreach (bool locations in new bool[] { true, false })
			{
				byte[] dump52 = DumpOf(lua52, "return 1 + 1", locations);
				byte[] dump55 = DumpOf(lua55, "return 1 + 1", locations);

				// One format number for both (it follows the eight bytes of the mark, as a 0x7F and 16 bits), and
				// a flag in the byte after it for Lua 5.5 (4), beside the one for source locations (1). Each mode
				// loads its own.
				Assert.AreEqual(new byte[] { 0x7F, 0x71, 1, (byte)(locations ? 1 : 0) }, new byte[] { dump52[8], dump52[9], dump52[10], dump52[11] });
				Assert.AreEqual(new byte[] { 0x7F, 0x71, 1, (byte)(locations ? 5 : 4) }, new byte[] { dump55[8], dump55[9], dump55[10], dump55[11] });
				Assert.AreEqual(2, lua52.Call(lua52.LoadStream(new System.IO.MemoryStream(dump52))).Number);
				Assert.AreEqual(2, lua55.Call(lua55.LoadStream(new System.IO.MemoryStream(dump55))).Number);

				SyntaxErrorException e = Assert.Throws<SyntaxErrorException>(() => lua52.LoadStream(new System.IO.MemoryStream(dump55)));
				StringAssert.Contains("bad binary format (the chunk was compiled for Lua 5.5 and this script runs Lua 5.2)", e.Message);

				e = Assert.Throws<SyntaxErrorException>(() => lua55.LoadStream(new System.IO.MemoryStream(dump52)));
				StringAssert.Contains("bad binary format (the chunk was compiled for Lua 5.2 and this script runs Lua 5.5)", e.Message);
			}

			// A refused dump leaves nothing behind, and load reports it as Lua does.
			lua52.Globals["other"] = "MoonSharp_dump_b64::" + Convert.ToBase64String(DumpOf(lua55, "return 1", true));
			DynValue r = lua52.DoString("local f, message = load(other) return f == nil, message, 1 + 1");
			Assert.IsTrue(r.Tuple[0].Boolean);
			StringAssert.Contains("compiled for Lua 5.5", r.Tuple[1].String);
			Assert.AreEqual(2, r.Tuple[2].Number);
		}

		// A block that ends with a return gave back no syntax level, so the 200th return of a chunk was
		// "chunk has too many syntax levels".
		[Test]
		public void Lua55_ManyReturnsInOneChunk()
		{
			var code = new System.Text.StringBuilder("local M = {}\n");

			for (int i = 0; i < 500; i++)
				code.Append("function M.f").Append(i).Append("(x) if x == nil then return end return x + ").Append(i).Append("; end\n");

			code.Append("return M.f499(1) + M.f0(1)");

			Assert.AreEqual(501, Lua55().DoString(code.ToString()).Integer);
			Assert.AreEqual(501, Lua52().DoString(code.ToString()).Number);
		}

		// The numeric for of Lua 5.5 had no place for Luau's continue to jump to: an IndexOutOfRangeException
		// while the chunk was compiled.
		[Test]
		public void Lua55_ContinueInANumericFor()
		{
			Script script = Lua55();
			script.Options.LuauFeatures = LuauFeatures.ContinueStatement;

			DynValue r = script.DoString(@"
				local s = 0
				for i = 1, 10 do if i % 2 == 0 then continue end s = s + i end
				for i = 1.0, 3 do if i == 2 then continue end s = s + i end
				for i = 3, 1, -1 do continue end
				return s, math.type(s)");

			Assert.AreEqual(29, r.Tuple[0].Number);
			Assert.AreEqual("float", r.Tuple[1].String);
		}

		// pairs gives four values since Lua 5.4; the fourth, from __pairs, is closed when the loop ends.
		[Test]
		public void Lua55_PairsGivesTheValueToClose()
		{
			DynValue r = Lua55().DoString(@"
				local closed = 0
				local closer = setmetatable({}, { __close = function() closed = closed + 1 end })
				local t = setmetatable({}, { __pairs = function(t) return next, t, nil, closer end })
				for k, v in pairs(t) do end
				for k, v in pairs(t) do break end
				return closed, select('#', pairs({})), select('#', pairs(t)), select('#', ipairs({}))");

			Assert.AreEqual(2, r.Tuple[0].Integer);
			Assert.AreEqual(4, r.Tuple[1].Integer);
			Assert.AreEqual(4, r.Tuple[2].Integer);
			Assert.AreEqual(3, r.Tuple[3].Integer);

			Assert.AreEqual(3, Lua52().DoString("return select('#', pairs(setmetatable({}, { __pairs = function(t) return next, t, nil, 4 end })))").Number);
		}

		// The loop keeps its first three values on the stack. The fourth is closed wherever it comes from: written
		// out, among the results of a call, in '...', or behind other values; a fifth is evaluated and dropped.
		[Test]
		public void Lua55_AGenericForClosesItsFourthValueHoweverItIsWritten()
		{
			DynValue r = Lua55().DoString(@"
				local log = {}
				local function closer(name) return setmetatable({}, { __close = function() log[#log + 1] = name end }) end
				local function note(name, v) log[#log + 1] = name return v end
				local t = { 10, 20 }
				local function four(name) return next, t, nil, closer(name) end
				local function rest(name) return t, nil, closer(name) end
				local function viaVarargs(...) for k in ... do end end

				for k in next, t, nil, closer('written') do end
				for k in next, t, nil, closer('break') do break end
				for k in note('f', next), note('s', t), note('c', nil), note('x', closer('fifth')), note('dropped', 1) do end
				for k in four('call') do end
				for k in next, rest('tail') do break end
				viaVarargs(four('varargs'))
				for k in next, t, nil, nil do end
				for k in next, t do end

				local ok, e = pcall(function() for k in next, t, nil, 4 do end end)
				return table.concat(log, ' '), ok, e");

			Assert.AreEqual("written break f s c x dropped fifth call tail varargs", r.Tuple[0].String);
			Assert.IsFalse(r.Tuple[1].Boolean);
			StringAssert.EndsWith("variable '(for state)' got a non-closable value", r.Tuple[2].String);
		}

		// While coroutine.close runs the handlers, the coroutine cannot be resumed or closed again, and it is
		// dead afterwards whatever left the handlers.
		[Test]
		public void Lua55_ACoroutineBeingClosedCannotBeResumed()
		{
			Script script = Lua55();

			DynValue r = script.DoString(@"
				local log = {}
				local function mk(f) return setmetatable({}, { __close = f }) end
				local co
				co = coroutine.create(function()
					local a <close> = mk(function()
						log[#log + 1] = coroutine.status(co)
						log[#log + 1] = tostring(select(2, coroutine.resume(co)))
						log[#log + 1] = tostring(pcall(coroutine.close, co))
					end)
					coroutine.yield()
					log[#log + 1] = 'resumed!'
				end)
				coroutine.resume(co)
				local closed = tostring(coroutine.close(co)) -- it adds to the log
				log[#log + 1] = closed
				log[#log + 1] = coroutine.status(co)
				log[#log + 1] = tostring(select(2, coroutine.resume(co)))
				return table.concat(log, '|')");

			// Lua says "running" where this says "normal": the handlers run on the thread that called close. And
			// Lua ends the handler at its own coroutine.close(co); here that call answers true and the handler goes on.
			Assert.AreEqual("normal|cannot resume non-suspended coroutine|true|true|dead|cannot resume dead coroutine", r.String);

			// An exception of the host in the middle of the handlers.
			script.Globals["fail"] = (System.Action)(() => { throw new System.InvalidOperationException("host"); });
			script.DoString(@"
				co2 = coroutine.create(function()
					local a <close> = setmetatable({}, { __close = function() ran = true end })
					local b <close> = setmetatable({}, { __close = function() fail() end })
					coroutine.yield()
					ran = 'body'
				end)
				coroutine.resume(co2)");

			Assert.Throws<System.InvalidOperationException>(() => script.DoString("coroutine.close(co2)"));
			Assert.AreEqual("dead|cannot resume dead coroutine|nil", script.DoString("return coroutine.status(co2) .. '|' .. select(2, coroutine.resume(co2)) .. '|' .. tostring(ran)").String);
		}

		// With Luau's syntax in a Lua 5.5 script: an attribute after a type, binary literals and the keys of a loop
		// over a table as integers, and the fourth value of __iter closed.
		[Test]
		public void Lua55_LuauFormsFollowLua55()
		{
			Script script = Lua55();
			script.Options.LuauFeatures = LuauFeatures.All;

			DynValue r = script.DoString(@"
				local closed = 0
				local function mk() return setmetatable({}, { __close = function() closed += 1 end }) end
				do local x: any <close> = mk() end
				do local y: { n: number } <close>, z: Map<string, number> <const> = mk(), 1 end
				local keys = ''
				for k, v in { 10, 20, x = 1 } do keys ..= math.type(k) or k end
				local iterable = setmetatable({}, { __iter = function(t) return next, t, nil, mk() end })
				for k in iterable do end
				for k in iterable do break end
				return closed, keys, math.type(0b101), 0b101, 0b1111111111111111111111111111111111111111111111111111111111111111, math.type(1_000)");

			Assert.AreEqual(4, r.Tuple[0].Integer);
			Assert.AreEqual("integerintegerx", r.Tuple[1].String);
			Assert.AreEqual("integer", r.Tuple[2].String);
			Assert.AreEqual(5, r.Tuple[3].Integer);
			Assert.AreEqual(-1, r.Tuple[4].Integer);
			Assert.AreEqual("integer", r.Tuple[5].String);

			Assert.Throws<SyntaxErrorException>(() => script.DoString("local x: number <const> = 1 x = 2"));

			// A Lua 5.2 script reads the same text as type arguments, and its numbers stay floats.
			var old = Lua52();
			old.Options.LuauFeatures = LuauFeatures.All;
			Assert.AreEqual(7, old.DoString("local x: Foo<const> = 2 return x + 0b101").Number);
		}

		// A numeric for whose limit, start or step is not a number does not run. Lua 5.5.1 as released counts
		// toward the smallest integer with a NaN limit and a negative step.
		[Test]
		public void Lua55_ForWithANaNDoesNotRun()
		{
			DynValue r = Lua55().DoString(@"
				local n = 0
				local nan = 0/0
				for i = 1, nan do n = n + 1 end
				for i = 1, nan, -1 do n = n + 1 end
				for i = 1, 3, nan do n = n + 1 end
				for i = nan, 3 do n = n + 1 end
				for i = 1.0, nan do n = n + 1 end
				for i = 1.0, nan, -1 do n = n + 1 end
				for i = 1, 2.5 do n = n + 1 end
				for i = 3, 1.5, -1 do n = n + 1 end
				for i = 1.0, 2 do n = n + 1 end
				return n");

			Assert.AreEqual(6, r.Integer);
		}

		// What C# reads from a number: Integer of a float is its value when it has one, never the bits of the
		// double, and the text a script's print shows is there for both versions.
		[Test]
		public void Lua55_IntegerAndTextOfANumberFromCSharp()
		{
			Assert.AreEqual(3, DynValue.NewNumber(3.0).Integer);
			Assert.AreEqual(-9007199254740992, DynValue.NewNumber(-9007199254740992.0).Integer);
			Assert.AreEqual(long.MinValue, DynValue.NewNumber(-9223372036854775808.0).Integer);
			Assert.AreEqual(long.MaxValue, DynValue.NewInteger(long.MaxValue).Integer);
			Assert.AreEqual(0, DynValue.NewString("7").Integer);
			Assert.AreEqual(0, DynValue.Nil.Integer);

			foreach (double f in new double[] { 1.5, 9223372036854775808.0, double.NaN, double.PositiveInfinity, -1e300 })
			{
				double d = f;
				Assert.Throws<InvalidOperationException>(() => { long unused = DynValue.NewNumber(d).Integer; });
			}

			Script old = Lua52(), now = Lua55();

			foreach (string[] c in new string[][] {
				new[] { "1.0", "1", "1.0" }, new[] { "10 / 2", "5", "5.0" }, new[] { "-0.0", "-0", "-0.0" },
				new[] { "1e100", "1e+100", "1e+100" }, new[] { "2^53", "9007199254740992", "9007199254740992.0" }, new[] { "7", "7", "7" },
				new[] { "0.1", "0.1", "0.1" }, new[] { "'x'", "x", "x" } })
			{
				DynValue a = old.DoString("return " + c[0]), b = now.DoString("return " + c[0]);

				Assert.AreEqual(c[1], a.ToPrintString(old), c[0]);
				Assert.AreEqual(c[1], a.CastToString(old), c[0]);
				Assert.AreEqual(c[2], b.ToPrintString(now), c[0]);
				Assert.AreEqual(c[2], b.CastToString(now), c[0]);
				Assert.AreEqual(now.DoString("return tostring(" + c[0] + ")").String, b.ToPrintString(now), c[0]);
				Assert.AreEqual(old.DoString("return tostring(" + c[0] + ")").String, a.ToPrintString(old), c[0]);
				Assert.AreEqual(a.ToPrintString(), a.ToPrintString(null), c[0]);
			}

			Assert.AreEqual("nil", DynValue.Nil.ToPrintString(now));
			Assert.IsNull(DynValue.Nil.CastToString(now));
		}

		// An integer lives in the bits of the value's double. Bits that are a NaN as a double, signaling ones too,
		// have to come back unchanged from every place a value passes: a runtime that moved them through a
		// floating-point register which quiets a NaN would change the integer.
		[Test]
		public void Lua55_IntegersWithTheBitsOfANaNKeepThem()
		{
			Script script = Lua55();

			const string code = @"
				local x = ...
				local t = { x, [x] = x }
				local function id(...) return ... end
				local viaCoroutine = coroutine.wrap(function(v) local w = coroutine.yield(v) return w end)
				local a = viaCoroutine(x)
				local b = viaCoroutine(a)
				local up = x
				local function closure() return up end
				local packed = string.unpack('j', string.pack('j', x))
				return x, t[1], t[x], id(x), a, b, closure(), packed, x + 0, x | 0, x ~ 0, -(-x), math.tointeger(x),
					select(2, pcall(error, x)), table.unpack({ x }), tonumber(tostring(x)), load('return ' .. string.format('0x%x', x))(),
					next({ [x] = true }), math.max(x, x), (x << 1) >> 1 == x & math.maxinteger";

			foreach (long bits in new long[] { 0x7FF0000000000001, 0x7FF4000000000000, 0x7FF8000000000000, 0x7FFFFFFFFFFFFFFF,
				unchecked((long)0xFFF0000000000001UL), unchecked((long)0xFFF8000000000001UL), unchecked((long)0xFFFFFFFFFFFFFFFFUL) })
			{
				DynValue given = DynValue.NewInteger(bits);
				Assert.AreEqual(bits, given.Integer);
				Assert.AreEqual(bits, given.Clone().Integer);

				DynValue[] results = script.Call(script.LoadString(code), given).Tuple;

				for (int i = 0; i < results.Length - 1; i++)
				{
					Assert.IsTrue(results[i].IsInteger);
					Assert.AreEqual(bits, results[i].Integer);
				}

				Assert.IsTrue(results[results.Length - 1].Boolean);
				Assert.AreEqual(19, results.Length - 1);

				// From a dump: the constant is written as an integer.
				string constant = "return " + (bits < 0 ? "-" : "") + "0x" + (bits < 0 ? unchecked((ulong)(-bits)) : (ulong)bits).ToString("x");
				var dump = new System.IO.MemoryStream();
				script.Dump(script.LoadString(constant), dump);
				dump.Position = 0;
				Assert.AreEqual(bits, script.Call(script.LoadStream(dump)).Integer);
			}
		}

		// The memory limit counts what a Lua 5.5 script makes: integers in a table, and the texts of the
		// functions that only this version has.
		[Test]
		public void Lua55_MemoryLimitCounts()
		{
			foreach (string value in new string[] {
				"i // 1 | 0",
				"string.pack('i8 c100', i, 'z')",
				"string.pack('z', ('q'):rep(100) .. i)",
				"utf8.char(65, 66, i % 1000 + 256) .. ('u'):rep(100)",
				"table.concat({ ('y'):rep(100), i })",
				"tostring(i + 0.5) .. ('w'):rep(100)" })
			{
				Script script = Lua55();
				script.MemoryLimit = script.MeasureMemory() + (4 << 20);

				ScriptRuntimeException e = Assert.Throws<ScriptRuntimeException>(
					() => script.DoString("local t = {} for i = 1, 400000 do t[i] = " + value + " end"), value);
				StringAssert.Contains("not enough memory", e.Message, value);
				Assert.AreEqual(2, script.DoString("t = nil return 1 + 1").Integer, value);
			}
		}

		// Luau's syntax in a Lua 5.5 script: // and % and their compound forms are those of Lua 5.5 (integers
		// stay integers, a division by zero is an error), and a dump names both.
		[Test]
		public void Lua55_WithLuauSyntax()
		{
			Script script = Lua55();
			script.Options.LuauFeatures = LuauFeatures.All;

			const string code = @"
				type Both = { a: number } & { b: string }
				local a: number | string, b, c, d = 7, 7, 7.5, -7
				a //= 2  b %= 4  c //= 2  d %= 3
				local s: Array<Array<number> > = 0
				for _, v in { 1, 2, 3 } do s += v end
				local ok, message = pcall(function() local z = 1 z //= 0 end)
				return `{a} {math.type(a)} {b} {c} {d} {s} {math.type(s)} {7 // 2} {(a & 3) | 8} {ok}`, message";

			DynValue r = script.DoString(code);
			Assert.AreEqual("3 integer 3 3.0 2 6 integer 3 11 false", r.Tuple[0].String);
			StringAssert.Contains("attempt to divide by zero", r.Tuple[1].String);

			foreach (bool locations in new bool[] { true, false })
			{
				byte[] dump = DumpOf(script, code, locations);
				Assert.AreEqual(new byte[] { 0x7F, 0x71, 1, (byte)((locations ? 7 : 6) | (script.Options.RegisterVm ? 8 : 0)) }, new byte[] { dump[8], dump[9], dump[10], dump[11] });

				// A Lua 5.5 script with the option runs it. One without it refuses the dump as it refuses the source,
				// and so does a Lua 5.2 script.
				Script other = Lua55();
				Assert.Throws<SyntaxErrorException>(() => other.LoadStream(new System.IO.MemoryStream(dump)));
				other.Options.LuauFeatures = LuauFeatures.All;
				Assert.AreEqual(r.Tuple[0].String, other.Call(other.LoadStream(new System.IO.MemoryStream(dump))).Tuple[0].String);
				Assert.Throws<SyntaxErrorException>(() => Lua52().LoadStream(new System.IO.MemoryStream(dump)));
			}
		}

		[Test]
		public void Lua55_ACloserIsCalledFromTheLineThatEndsTheScope()
		{
			// error(message, 2) blames that line, as in Lua; it had no position.
			DynValue r = Lua55().DoString(@"
				local late = { __close = function() error('late', 2) end }
				local function atReturn()
					local a <close> = setmetatable({}, late)
					return 1
				end
				local function atEnd()
					do
						local a <close> = setmetatable({}, late)
					end
				end
				return select(2, pcall(atReturn)), select(2, pcall(atEnd))", null, "c");

			Assert.IsTrue(r.Tuple[0].String.StartsWith("c:(5,") && r.Tuple[0].String.EndsWith("): late"), r.Tuple[0].String);
			Assert.IsTrue(r.Tuple[1].String.StartsWith("c:(10,") && r.Tuple[1].String.EndsWith("): late"), r.Tuple[1].String);
		}

		[Test]
		public void Lua55_PrintStringsOfSeveralValuesFollowTheVersion()
		{
			Script script = Lua55();
			DynValue several = script.DoString("return 5.0, 5, 'a'");
			Assert.AreEqual("5.0\t5\ta", several.ToPrintString(script));
			Assert.AreEqual("5.0\t5\ta", several.ToDebugPrintString(script));
			Assert.AreEqual("5.0", several.Tuple[0].ToDebugPrintString(script));
			Assert.AreEqual("\"a\"", several.Tuple[2].ToDebugPrintString(script));
			Assert.AreEqual("5\t5\ta", several.ToPrintString(Lua52()));
		}
	}
}
