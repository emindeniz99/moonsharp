using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Fixes from the Lua 5.2 conformance survey (docs/research/lua52-conformance.md, entry numbers there). Each
	/// expected value is what lua5.2 (5.2.4) prints for the same script, unless a comment says otherwise.
	/// </summary>
	[TestFixture]
	[Lua52]
	public class Lua52ConformanceTests
	{
		static DynValue Run(string code)
		{
			return new Script(CoreModules.Preset_Complete).AllowingDumps().DoString(code);
		}

		static string RunString(string code)
		{
			return Run(code).String;
		}

		// Entry 8: pcall() with no arguments ended the host with an OverflowException.
		[Test]
		public void Pcall_WithoutArgumentsIsAnError()
		{
			Assert.AreEqual("false bad argument #1 to 'pcall' (value expected)",
				RunString("local ok, e = pcall(pcall) return tostring(ok) .. ' ' .. e"));
		}

		[Test]
		public void Pcall_OfANonFunctionNamesItsType()
		{
			Assert.AreEqual("false attempt to call a nil value|false attempt to call a number value",
				RunString("local a, b = pcall(nil) local c, d = pcall(5) return tostring(a) .. ' ' .. b .. '|' .. tostring(c) .. ' ' .. d"));
		}

		// Entry 9: pcall called the function coroutine.wrap returns with pcall's own context, whose
		// AdditionalData is not the coroutine: a NullReferenceException ended the host.
		[Test]
		public void Pcall_OfAWrappedCoroutine()
		{
			Assert.AreEqual("false true|true 5|true 9|false cannot resume dead coroutine",
				RunString(@"
					local fails = coroutine.wrap(function() error('boom') end)
					local ok1, e1 = pcall(fails)
					local w = coroutine.wrap(function(a) coroutine.yield(a) return 9 end)
					local ok2, v2 = pcall(w, 5)
					local ok3, v3 = pcall(w)
					local ok4, e4 = pcall(w)
					return tostring(ok1) .. ' ' .. tostring(e1:find('boom') ~= nil) .. '|' .. tostring(ok2) .. ' ' .. v2 .. '|' ..
						tostring(ok3) .. ' ' .. v3 .. '|' .. tostring(ok4) .. ' ' .. e4"));
		}

		// Entry 11: xpcall with nil as the message handler returned the error's own message, as pcall does. Lua 5.2
		// manual 6.1: xpcall "sets a new message handler msgh", of any type; 4.8, lua_pcall, has a status for a handler
		// that cannot do its work, "LUA_ERRERR: error while running the message handler", and lua5.2 gives it the
		// message "error in error handling".
		[Test]
		public void Xpcall_NilHandlerGivesErrorInErrorHandling()
		{
			Assert.AreEqual("false error in error handling|true 1 2",
				RunString(@"
					local ok1, m1 = xpcall(function() error('e') end, nil)
					local ok2, a, b = xpcall(function(...) return ... end, nil, 1, 2)
					return tostring(ok1) .. ' ' .. tostring(m1) .. '|' .. tostring(ok2) .. ' ' .. a .. ' ' .. b"));
			// The same for a C# function that fails (not one of the differential cases; lua5.2 was not run on it).
			Assert.AreEqual("false error in error handling", RunString("local ok, m = xpcall(error, nil, 'e') return tostring(ok) .. ' ' .. m"));
		}

		// Entry 11: a message handler that raises an error gave its own message joined to the original one
		// ("b\n...: a"). lua5.2 returns false and "error in error handling" for the first script (differential case
		// "xpcall handler error" of errors.lua). lua5.2 was not run on the other scripts: they check that the library's
		// xpcall, a C# function under xpcall and a coroutine give the same result as that case.
		[Test]
		public void Xpcall_HandlerThatRaisesGivesErrorInErrorHandling()
		{
			const string raises = "function() error('a') end, function(m) error('b') end";

			// The VM sets up xpcall of a Lua function with a Lua handler.
			Assert.AreEqual("false error in error handling",
				RunString("local ok, m = xpcall(" + raises + ") return tostring(ok) .. ' ' .. tostring(m)"));

			// The library's xpcall, registered by the host under another name, and a C# function under xpcall.
			var s = new Script(CoreModules.Preset_Complete);
			s.Globals["xp"] = DynValue.NewCallback(MoonSharp.Interpreter.CoreLib.ErrorHandlingModule.xpcall, "xpcall");
			Assert.AreEqual("false error in error handling|false error in error handling",
				s.DoString(@"
					local ok1, m1 = xp(" + raises + @")
					local ok2, m2 = xpcall(error, function(m) error('b') end, 'a')
					return tostring(ok1) .. ' ' .. tostring(m1) .. '|' .. tostring(ok2) .. ' ' .. tostring(m2)").String);

			// Inside a coroutine, which goes on after the call.
			Assert.AreEqual("false error in error handling after",
				RunString(@"
					local co = coroutine.wrap(function()
						local ok, m = xpcall(" + raises + @")
						return tostring(ok) .. ' ' .. tostring(m) .. ' ' .. coroutine.yield()
					end)
					co()
					return co('after')"));
		}

		// Entry 11: a handler that does not raise still gets the original message and gives the result.
		[Test]
		public void Xpcall_HandlerThatReturnsGetsTheOriginalMessage()
		{
			Assert.AreEqual("false h:a|false h:a",
				RunString(@"
					local function h(m) return 'h:' .. m end
					local ok1, m1 = xpcall(function() error('a', 0) end, h)
					local ok2, m2 = xpcall(error, h, 'a', 0)
					return tostring(ok1) .. ' ' .. m1 .. '|' .. tostring(ok2) .. ' ' .. m2"));
		}

		/// <summary>Serves one chunk under every file name.</summary>
		sealed class OneChunkLoader : MoonSharp.Interpreter.Loaders.ScriptLoaderBase
		{
			readonly string m_Code;

			public OneChunkLoader(string code) { m_Code = code; }

			public override object LoadFile(string file, Table globalContext) { return m_Code; }
			public override bool ScriptFileExists(string name) { return true; }
		}

		// Entry 30, for loadfile: env had to be a table, and a nil env meant the globals. Lua 5.2 manual 6.1: loadfile is
		// "Similar to load, but gets the chunk from file filename", and for load "the first upvalue is set to the value of
		// env, if that parameter is given, or to the value of the global environment". lua5.2 was not run on this
		// script (it needs a file); the load cases with the same env values are in the differential cases.
		[Test]
		public void Loadfile_EnvCanBeAnyValue()
		{
			var s = new Script(CoreModules.Preset_Complete);
			s.Options.ScriptLoader = new OneChunkLoader("return _ENV");

			Assert.AreEqual("5|nil|true|true|true",
				s.DoString(@"
					local t = {}
					local r1 = loadfile('f.lua', 't', 5)()
					local r2 = loadfile('f.lua', 't', nil)()
					local r3 = loadfile('f.lua', 't', t)() == t
					local r4 = loadfile('f.lua')() == _G
					local r5 = loadfile('f.lua', 't')() == _G
					return tostring(r1) .. '|' .. tostring(r2) .. '|' .. tostring(r3) .. '|' .. tostring(r4) .. '|' .. tostring(r5)").String);
		}

		// Entry 31: dofile and loadfile of a missing file let the loader's FileNotFoundException end the host.
		[Test]
		public void DofileAndLoadfile_OfAMissingFile()
		{
			DynValue r = Run(@"
				local ok, e = pcall(dofile, 'no-such-file.lua')
				local f, e2 = loadfile('no-such-file.lua')
				return ok, e, f, e2");

			Assert.IsFalse(r.Tuple[0].Boolean);
			// The reason after the colon is the loader's: FileSystemScriptLoader's is "No such file or directory", as in Lua.
			StringAssert.StartsWith("cannot open no-such-file.lua", r.Tuple[1].String);
			Assert.IsTrue(r.Tuple[2].IsNil());
			StringAssert.StartsWith("cannot open no-such-file.lua", r.Tuple[3].String);
		}

		// Entry 27: string.rep built a StringBuilder of a negative capacity (2^31 copies) or more than a CLR string
		// holds, and ended the host; it also left out the separators of an empty string.
		[Test]
		public void StringRep_TooLargeIsAnErrorAndSeparatorsStay()
		{
			// Lua 5.2 tries to allocate and raises "not enough memory"; MoonSharp checks the size first.
			Assert.AreEqual("false resulting string too large|false resulting string too large",
				RunString(@"
					local a, e1 = pcall(string.rep, 'x', 2^31)
					local b, e2 = pcall(string.rep, 'ab', 1e10, ',')
					return tostring(a) .. ' ' .. e1 .. '|' .. tostring(b) .. ' ' .. e2"));
			Assert.AreEqual("..|ab,ab|", RunString("return string.rep('', 3, '.') .. '|' .. string.rep('ab', 2.9, ',') .. '|' .. string.rep('x', 1/0)"));
		}

		// Entry 27: string.sub took a nil or missing start for 1. Lua 5.2 manual 6.4, "string.sub (s, i [, j])": only j
		// is optional ("If j is absent, then it is assumed to be equal to -1"), so lua5.2 checks i as a number.
		[Test]
		public void StringSub_RequiresTheStartIndex()
		{
			Assert.AreEqual("bad argument #2 to 'string.sub' (number expected, got nil)|" +
				"bad argument #2 to 'string.sub' (number expected, got nil)|" +
				"bad argument #2 to 'string.sub' (number expected, got no value)",
				RunString(@"
					local s = 'abc'
					return select(2, pcall(string.sub, s, nil)) .. '|' .. select(2, pcall(string.sub, s, nil, 2)) .. '|' ..
						select(2, pcall(s.sub, s))"));
			// The optional end and the string forms of a number are unchanged.
			Assert.AreEqual("bc|bc|b|abc", RunString("return ('abc'):sub(2) .. '|' .. ('abc'):sub('2', nil) .. '|' .. ('abc'):sub(2, 2) .. '|' .. ('abc'):sub(-10)"));
		}

		// Entry 19: next returned the pair (nil, nil) after the last key. Lua 5.2 manual 6.1, next: "When called with
		// the last index, or with nil in an empty table, next returns nil.", one value.
		[Test]
		public void Next_ReturnsOneNilAtTheEnd()
		{
			Assert.AreEqual("1 1 1 2 nil",
				RunString(@"
					local function count(...) return select('#', ...) end
					local t = { a = 1, b = 2 }
					for k in pairs(t) do t[k] = nil end
					return table.concat({ count(next({})), count(next({ 10 }, 1)), count(next({ k = 1 }, 'k')), count(next({ 10 })) }, ' ')
						.. ' ' .. tostring(next(t))"));
			// A traversal still visits every key and stops.
			Assert.AreEqual("6 3",
				RunString(@"
					local sum, n = 0, 0
					for k, v in next, { 1, 2, x = 3 } do sum = sum + v n = n + 1 end
					return sum .. ' ' .. n"));
		}

		// Entry 27: an index of 2^31 or more wrapped through an int cast, so string.sub("abc", 1, 2^31) was "" and
		// string.sub("abc", 2^31) was "abc". Lua 5.2 manual 6.4, string.sub: "If j is greater than the string length, it
		// is corrected to that length. If, after these corrections, i is greater than j, the function returns the empty
		// string." string.byte: "These indices are corrected following the same rules of function string.sub."
		[Test]
		public void StringSubAndByte_TakeIndicesOfTwoToThe31AndMore()
		{
			Assert.AreEqual("abc|bc||||3|0",
				RunString(@"
					local s = 'abc'
					return s:sub(1, 2^31) .. '|' .. s:sub(-2, 2^53) .. '|' .. s:sub(2^31) .. '|' .. s:sub(2^53, -1) .. '|' ..
						s:sub(2^31, 2^31) .. '|' .. select('#', s:byte(1, 2^31)) .. '|' .. select('#', s:byte(2^31, 2^53))"));
			// Large negative indices count from the end as before. An infinite index is outside the 64-bit integers
			// lua5.2 reads indices as; it gives the most negative one there (x86-64), so string.sub(s, 1/0) is s.
			Assert.AreEqual("abc|ab|abc|", RunString("return ('abc'):sub(-2^31) .. '|' .. ('abc'):sub(-2^53, 2) .. '|' .. ('abc'):sub(1/0) .. '|' .. ('abc'):sub(1, -1/0)"));
		}

		// Entry 27, in the pattern functions: the init of string.find and string.match and the count of string.gsub went
		// through the same int cast, so string.find("abc", "b", 2^31) found "b" at 2 and gsub with a count of 2^31
		// replaced nothing. Lua 5.2 manual 6.4, string.find: "A third, optional numerical argument init specifies where
		// to start the search"; string.gsub: "an optional numerical argument n limits the number of substitutions to
		// occur". No differential case has these values and lua5.2 was not run on them; lstrlib.c (str_find_aux)
		// returns nil for an init past the end of the string, as string.find("abc", "b", 5) does here.
		[Test]
		public void StringFindMatchAndGsub_TakeNumbersOfTwoToThe31AndMore()
		{
			Assert.AreEqual("nil|nil|nil|2|axc 1",
				RunString(@"
					local s = 'abc'
					return tostring(s:find('b', 2^31)) .. '|' .. tostring(s:find('b', 2^53, true)) .. '|' .. tostring(s:match('b', 2^31)) .. '|' ..
						tostring(s:find('b', -2^31)) .. '|' .. table.concat({ s:gsub('b', 'x', 2^31) }, ' ')"));
		}

		// os.time with a field out of its usual range (month 13, day 0) threw ArgumentOutOfRangeException from
		// the DateTime constructor; Lua normalises it as C's mktime does.
		[Test]
		public void OsTime_NormalisesFields()
		{
			Assert.AreEqual("true true",
				RunString(@"
					local a = os.time({year = 2020, month = 13, day = 1, hour = 0}) == os.time({year = 2021, month = 1, day = 1, hour = 0})
					local b = os.time({year = 2020, month = 3, day = 0, hour = 0}) == os.time({year = 2020, month = 2, day = 29, hour = 0})
					return tostring(a) .. ' ' .. tostring(b)"));
		}

		// A time DateTime cannot hold ended the host with an OverflowException (TimeSpan) or ArgumentException
		// (NaN). Not as in Lua 5.2 on Linux, which has dates up to year 2^31: nil, as Lua gives for a time the C
		// library cannot convert.
		[Test]
		public void OsDateAndTime_OutOfRangeAreNil()
		{
			DynValue r = Run("return os.date('!%Y', 2^53), os.date('!%Y', 0/0), os.time({year = 1e10, month = 1, day = 1}), os.date('!%Y-%m-%d', 86400)");

			Assert.IsTrue(r.Tuple[0].IsNil());
			Assert.IsTrue(r.Tuple[1].IsNil());
			Assert.IsTrue(r.Tuple[2].IsNil());
			Assert.AreEqual("1970-01-02", r.Tuple[3].String);
		}

		// The answers of Lua 5.2.4. "%", "%E" and "%O" gave "", and %E or %O in front of any conversion was skipped.
		[Test]
		public void OsDate_InvalidConversions()
		{
			DynValue r = Run(@"
				local out = {}
				for _, f in ipairs { '%', '!a%', '%E', '%O', '%Ea', '%Oa', '%EO', 'x%Qy', '%E%', '%5' } do
					local ok, e = pcall(os.date, f, 0)
					out[#out + 1] = tostring(ok) .. ' ' .. e:match('%(.*%)$')
				end
				return table.concat(out, '\n'), os.date('!%%|%Ey|%Od|%OH|%EY|%Ex|%EX|%Oe|%C%n%t', 0)");

			string expected = "";

			foreach (string specifier in new[] { "%", "%", "%E", "%O", "%Ea", "%Oa", "%EO", "%Qy", "%E%", "%5" })
				expected += (expected == "" ? "" : "\n") + "false (invalid conversion specifier '" + specifier + "')";

			Assert.AreEqual(expected, r.Tuple[0].String);
			Assert.AreEqual("%|70|01|00|1970|01/01/70|00:00:00| 1|19\n\t", r.Tuple[1].String);
		}

		// os.date used the culture of the device: on a Thai phone the year 2000 was 2543, on a Saudi one 1420, so
		// a script that builds a key from the date got another key there. The expected text is lua5.2's. The dates
		// are a leap day and days around New Year, where the ISO year (%G) is not the calendar year.
		[Test]
		public void OsDate_IsLuasInEveryCulture()
		{
			string[,] expected =
			{
				{ "951782400", "2000-02-29 00:00:00|Tue Feb 29 00:00:00 2000|02/29/00 00:00:00|02/29/00 00:00:00 00:00 12:00:00 AM|Tuesday Tue February Feb AM|09 09 09 2000 00|29 060 2 2|+0000 GMT" },
				{ "1609459200", "2021-01-01 00:00:00|Fri Jan  1 00:00:00 2021|01/01/21 00:00:00|01/01/21 00:00:00 00:00 12:00:00 AM|Friday Fri January Jan AM|00 00 53 2020 20| 1 001 5 5|+0000 GMT" },
				{ "1704085506", "2024-01-01 05:05:06|Mon Jan  1 05:05:06 2024|01/01/24 05:05:06|01/01/24 05:05:06 05:05 05:05:06 AM|Monday Mon January Jan AM|00 01 01 2024 24| 1 001 1 1|+0000 GMT" },
				{ "1735603199", "2024-12-30 23:59:59|Mon Dec 30 23:59:59 2024|12/30/24 23:59:59|12/30/24 23:59:59 23:59 11:59:59 PM|Monday Mon December Dec PM|52 53 01 2025 25|30 365 1 1|+0000 GMT" },
			};

			foreach (string culture in new[] { "", "tr-TR", "ar-SA", "th-TH", "fa-IR" })
			{
				for (int i = 0; i < expected.GetLength(0); i++)
				{
					string code = "return os.date('!%Y-%m-%d %H:%M:%S|%c|%x %X|%D %T %R %r|%A %a %B %b %p|%U %W %V %G %g|%e %j %u %w|%z %Z', "
						+ expected[i, 0] + ")";
					DynValue r = Utils.WithCulture(culture, () => Run(code));

					Assert.AreEqual(expected[i, 1], r.String, "culture '" + culture + "'");
				}
			}
		}

		// Entry 1: the right operand of and/or kept every result of a call or '...' (the left one too when it was
		// returned): x or f() passed all of f's results on, and nil or f() with no results gave no value.
		[Test]
		public void AndOr_GiveOneValue()
		{
			Assert.AreEqual("1|1|1|1|1|1|7|1|0",
				RunString(@"
					local function f() return 1, 2, 3 end
					local function none() end
					local function count(...) return select('#', ...) end
					local function va(...) return false or ... end
					local t = {nil or f()}
					return table.concat({ count(nil or f()), count(true and f()), count(f() or 1), count(f() and f()),
						count(nil or none()), count(va(7, 8)), va(7, 8), #t, count() }, '|')"));
		}

		// Entry 2: a unary operator after a binary one closed before '^' joined: 1 + -x^2 was 1 + (-x)^2.
		[Test]
		public void UnaryMinus_BindsLooserThanPowerEverywhere()
		{
			Assert.AreEqual("-8|-18|-4|6|true|false|-255|-0.25|-4",
				RunString(@"
					local x = 3
					return table.concat({ 1 + -x^2, 2 * -x^2, tostring(true and -2^2), 2 - -2^2, tostring(2^-3^2 == 2^-9),
						tostring(1 == not 2^2), 1 + -2^2^3, -2^-2, - -2^2 * -1 }, '|')"));
		}

		// Entry 3: a multiple assignment evaluated each target's table and key right before storing into it, after
		// the earlier targets were stored. Lua 5.2, 3.3.3: "The assignment statement first evaluates all its
		// expressions and only then are the assignments performed"; reference Lua then stores from the last target.
		[Test]
		public void MultipleAssignment_EvaluatesTargetsFirst()
		{
			Assert.AreEqual("20,nil,4|10,nil,2|nil,1|1,2,3,4|y,x|1|v,nil",
				RunString(@"
					local i, a = 3, {}
					i, a[i] = i + 1, 20
					local r1 = tostring(a[3]) .. ',' .. tostring(a[4]) .. ',' .. i
					local c, j = {}, 1
					c[j], j = 10, 2
					local r2 = c[1] .. ',' .. tostring(c[2]) .. ',' .. j
					T = {} local old = T
					T, T.x = {}, 1
					local r3 = tostring(T.x) .. ',' .. old.x
					local calls, d = {}, {}
					local function f(n) calls[#calls + 1] = n return n end
					d[f(1)], d[f(2)] = f(3), f(4)
					local log = {}
					local m = setmetatable({}, { __newindex = function(t, k, v) log[#log + 1] = k rawset(t, k, v) end })
					m.x, m.y = 1, 2
					local z z, z = 1, 2
					local w, k = {}, 'key'
					w[k], k = 'v', 'other'
					return table.concat({ r1, r2, r3, table.concat(calls, ','), table.concat(log, ','), z, w.key .. ',' .. tostring(w.other) }, '|')"));
		}

		static string RunIn(LuaVersion version, bool registers, string code)
		{
			var script = new Script(CoreModules.Preset_Complete, version);
			script.Options.RegisterVm = registers;
			return script.DoString(code, null, "c").String;
		}

		static void InEach(string expected, string code)
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
				foreach (bool registers in new[] { false, true })
				{
					string how = version + (registers ? ", registers" : ", stack");
					Assert.AreEqual(expected, RunIn(version, registers, code), how);
					Assert.AreEqual(expected, RunDump(version, registers, code), how + ", from a dump");
				}
		}

		static string RunDump(LuaVersion version, bool registers, string code)
		{
			var from = new Script(CoreModules.Preset_Complete, version);
			from.Options.RegisterVm = registers;
			var to = new Script(CoreModules.Preset_Complete, version);
			to.Options.RegisterVm = registers;
			to.Options.BinaryChunks = BinaryChunks.Allowed;

			using (var stream = new System.IO.MemoryStream())
			{
				from.Dump(from.LoadString(code, null, "c"), stream);
				stream.Position = 0;
				return to.DoStream(stream).String;
			}
		}

		// A single assignment evaluated its value first, then the table and the key of the target. The expected texts are Lua 5.2's
		// and 5.5's.
		[Test]
		public void SingleAssignment_EvaluatesTheTargetFirst()
		{
			InEach("outer|nil,2|5,nil|1,nil|1,2,3|0,nil|v",
				@"
					local log = {}
					local function sub() log[#log + 1] = 'inner' return 'outer' end
					log[#log + 1] = sub()
					local n, t = 0, {}
					local function nxt() n = n + 1 return n end
					t[nxt()] = nxt()
					local ids = tostring(t[2]) .. ',' .. t[1]
					cur = {} local old = cur
					local function switch() cur = {} return 5 end
					cur.x = switch()
					s = { k = 'a' } local r = {}
					local function change() s.k = 'b' return 1 end
					r[s.k] = change()
					local calls, d = {}, {}
					local function f(i) calls[#calls + 1] = i return d end
					f(1)[f(2)] = f(3)
					s.t = {} local first = s.t
					local function swap() s.t = {} return 0 end
					s.t.x = swap(), 7
					local u = 'v'
					local function target() u = 'w' return d end
					local late = u
					target().u = late
					return table.concat({ table.concat(log, ','), ids, old.x .. ',' .. tostring(cur.x), r.a .. ',' .. tostring(r.b), table.concat(calls, ','),
						first.x .. ',' .. tostring(s.t.x), d.u }, '|')");
		}

		// What the instruction that stores reads is read last: a local table, a local key, an upvalue with a name as the key.
		[Test]
		public void SingleAssignment_ReadsLocalsLast()
		{
			InEach("nil,0|0,nil|nil,0|t5|7", @"
					local t, i = {}, 1 local old = t
					local function f() t = {} i = 2 return 0 end
					t.x = f()
					local r1 = tostring(old.x) .. ',' .. t.x
					s = { t = {} } local list = s.t
					i = 1
					local function g() i = 2 return 0 end
					s.t[i] = g()
					local r2 = list[2] .. ',' .. tostring(list[1])
					old = t
					local function up() t.x = f() end
					up()
					local r3 = (old == t and 'same' or 'nil') .. ',' .. t.x
					local v, d = 1, {}
					local function target() v = 5 return d end
					target().x = v
					local w = 1
					local function key() w = 7 return 1 end
					d[key()] = w
					return table.concat({ r1, r2, r3, 't' .. d.x, d[1] }, '|')");
		}

		[Test]
		public void SingleAssignment_RunsMetamethodsInTheOrderOfLua()
		{
			InEach("get a.b,f1,set b.c=1,get a.b,f2,f3,set b.2=3,f4,get a.4,f5,f6,f7,set 4.5=6,f8,set a.x=8,get a.b,get a.d,set b.c=9", @"
					local names = {}
					local function node(n)
						return setmetatable({}, {
							__index = function(_, k) names[#names + 1] = 'get ' .. n .. '.' .. k return node(k) end,
							__newindex = function(_, k, v) names[#names + 1] = 'set ' .. n .. '.' .. k .. '=' .. tostring(v) end })
					end
					local function f(v) names[#names + 1] = 'f' .. v return v end
					local a = node 'a'
					a.b.c = f(1) a.b[f(2)] = f(3) a[f(4)][f(5)] = f(6), f(7) a.x = f(8) a.b.c = a.d and 9
					return table.concat(names, ',')");
		}

		// The error of the table comes before the value runs, the one of the store after it, each with its name and its lines.
		[Test]
		public void SingleAssignment_ErrorsInTheOrderOfLua()
		{
			const string CODE = @"local names, out, t = {}, {}, {}
local function f(v) names[#names + 1] = v return v end
local function try(g) out[#out + 1] = tostring(select(2, pcall(g))) end
try(function() missing.x.y = f(1) end)
try(function() t.none.y = f(2) end)
try(function() t[nil] = f(3) end)
try(function()
	t.none
		.y =
			f(4)
end)
try(function() t.none.deep.y = f(5) end)
return table.concat(names, ',') .. '\n' .. table.concat(out, '\n')";

			foreach (bool registers in new[] { false, true })
			{
				Assert.AreEqual("2,3,4\nc:(4,15-33): attempt to index global 'missing' (a nil value)\nc:(5,15-30): attempt to index field 'none' (a nil value)\n"
					+ "c:(6,15-28): table index is nil\nc:(8,1-10,7): attempt to index field 'none' (a nil value)\nc:(12,15-35): attempt to index field 'none' (a nil value)",
					RunIn(LuaVersion.Lua52, registers, CODE));
			}
		}

		// Compound assignments had the order already; function t.a.b() end has no value that can run.
		[Test]
		public void SingleAssignment_CompoundAndFunctionStatements()
		{
			foreach (bool registers in new[] { false, true })
			{
				var script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				script.Options.RegisterVm = registers;
				script.Options.LuauFeatures = LuauFeatures.CompoundAssignment;
				Assert.AreEqual("1,2|4|7|f", script.DoString(@"
					local calls, d = {}, { 1 }
					local function f(i) calls[#calls + 1] = i return i end
					d[f(1)] += f(2) + 1
					local log = { 5 }
					local function sub() log[#log + 1] = 9 return 2 end
					log[#log] += sub()
					local m = { a = {} }
					function m.a.b() return 'f' end
					return table.concat({ table.concat(calls, ','), d[1], log[1], m.a.b() }, '|')").String);
			}
		}

		public class TwoKeys
		{
			public string Log = "";
			public int this[int a] { set { Log += a + "=" + value + ";"; } }
			public int this[int a, int b] { set { Log += a + "," + b + "=" + value + ";"; } }
		}

		// u[f()] = v gives a userdata every result of f, as always; when the value can run code, the first, as Lua.
		[Test]
		public void SingleAssignment_ACallAsTheKeyOfAUserData()
		{
			UserData.RegisterType<TwoKeys>();

			foreach (bool registers in new[] { false, true })
			{
				var script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				script.Options.RegisterVm = registers;
				var u = new TwoKeys();
				script.Globals["u"] = u;
				script.DoString("local function f() return 1, 2 end local function g() return 3 end u[f()] = 4 u[f()] = g() u[1, 2] = g()");
				Assert.AreEqual("1,2=4;1=3;1,2=3;", u.Log);
			}
		}

		public class ManyValues
		{
			public DynValue None { get { return DynValue.Void; } }
			public DynValue Two { get { return DynValue.NewTuple(DynValue.NewString("a"), DynValue.NewString("b")); } }
			public DynValue this[int i] { get { return i == 0 ? None : Two; } }
		}

		// The stack engine gave a list as many values as the getter returned.
		[Test]
		public void Index_OfAUserDataIsOneValue()
		{
			UserData.RegisterType<ManyValues>();

			foreach (bool registers in new[] { false, true })
			{
				var script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				script.Options.RegisterVm = registers;
				script.Globals["u"] = new ManyValues();
				Assert.AreEqual("1nil,1a,1nil,1a", script.DoString(@"
					local function count(...) return select('#', ...) .. tostring((...)) end
					local function get(f) return count(f()) end
					return table.concat({ get(function() return u.None end), get(function() return u.Two end), count(u[0]), count(u[1]) }, ',')").String);
			}
		}

		// Entry 4: goto to a label at the end of a block was rejected after a local ("jumps into the scope of
		// local"); Lua 5.2 treats such a label as outside the block's locals, except before 'until'.
		[Test]
		public void Goto_LabelAtTheEndOfABlock()
		{
			Assert.AreEqual("10,30,50",
				RunString(@"
					local out = {}
					for i = 1, 5 do
						if i % 2 == 0 then goto continue end
						local x = i * 10
						out[#out + 1] = x
						::continue::
					end
					return table.concat(out, ',')"));

			StringAssert.Contains("jumps into the scope of local 'x'",
				RunString("local f, e = load('repeat goto e; local x = 1; ::e:: until x') return e"));
			StringAssert.Contains("jumps into the scope of local 'x'",
				RunString("local f, e = load('do goto e; local x = 1; ::e:: print(x) end') return e"));
		}

		// Entry 35: __eq ran only when both tables had the same metatable; Lua 5.2 runs it when the two metatables'
		// __eq fields are the same value, as in class hierarchies that copy it into each class.
		[Test]
		public void Eq_SharedHandlerAcrossMetatables()
		{
			Assert.AreEqual("true|false|false|false",
				RunString(@"
					local eq = function(a, b) return a.v == b.v end
					local A = setmetatable({ v = 1 }, { __eq = eq })
					local B = setmetatable({ v = 1 }, { __eq = eq })
					local C = setmetatable({ v = 1 }, { __eq = function() return true end })
					local D = setmetatable({ v = 1 }, {})
					return table.concat({ tostring(A == B), tostring(A == C), tostring(A == D), tostring(D == A) }, '|')"));
		}

		// Entries 21 and 22: math.fmod used Math.IEEERemainder (fmod(7, 4) was -1) and math.modf floored.
		[Test]
		public void MathFmodAndModf_FollowC()
		{
			Assert.AreEqual("3|-3|3|1.5|2|-0|-3|-0.7|3|0.7|-inf|-0",
				RunString(@"
					local function s(x) if x == 0 then return 1 / x < 0 and '-0' or '0' end return string.format('%.14g', x) end
					local a, b = math.modf(-3.7)
					local c, d = math.modf(3.7)
					local e, f = math.modf(-1/0)
					return table.concat({ s(math.fmod(7, 4)), s(math.fmod(-7, 4)), s(math.fmod(7, -4)), s(math.fmod(5.5, 2)),
						s(math.fmod(2^53, 3)), s(math.fmod(-0.0, 1)), s(a), s(b), s(c), s(d), s(e), s(f) }, '|')"));
		}

		// Entry 23, the parts that need no owner decision (math.huge does): frexp returned 0 for -0 and a
		// mantissa with exponent 1025 for inf and nan; ldexp used a fractional or infinite exponent as is,
		// where Lua 5.2 rounds it to an int (x86-64 build: 0.5 -> 0, inf -> 0); max and min used Math.Max/Min,
		// which return nan as soon as one argument is nan, where Lua 5.2 keeps the first value a '>' or '<'
		// comparison picks; random accepted an empty interval and extra arguments. Expected values are
		// lua5.2's (Lua52Differential/expected/math.txt).
		[Test]
		public void MathEntry23_FollowsLua52()
		{
			Assert.AreEqual("-0 0|inf 0|-inf 0|nan 0|7|2|56|3|nan|1|3|nan|false|false|false|true",
				RunString(@"
					local function s(x) if x == 0 then return 1 / x < 0 and '-0' or '0' end
						if x ~= x then return 'nan' end return string.format('%.14g', x) end
					local function f(x) local m, e = math.frexp(x) return s(m) .. ' ' .. s(e) end
					local mx = math.max
					return table.concat({ f(-0.0), f(1/0), f(-1/0), f(0/0),
						s(math.ldexp(7, 0.5)), s(math.ldexp(2, 1/0)), s(math.ldexp(7, 3)),
						s(mx(1, 0/0, 3)), s(mx(0/0, 1)), s(math.min(1, 0/0, 3)), s(select(2, pcall(math.max, 1, 0/0, 3, 2))), s(select(2, pcall(math.min, 0/0, 1))),
						tostring(pcall(math.random, 2, 1)), tostring(pcall(math.random, 0)), tostring(pcall(math.random, 1, 2, 3)),
						tostring(pcall(math.random, 1, 1)) }, '|')"));
		}

		// Entry 24: bit32 as Lua 5.2's lbitlib. Negative numbers went through a (uint) cast of a double, which
		// .NET 9 and ARM64 saturate to 0 (bit32.band(-1) was 0 there); fractions truncated instead of rounding;
		// shifts wrapped modulo 32; arshift returned negative numbers; extract and replace refused the top bit
		// and replace did not shift; band() and friends needed an argument.
		[Test]
		public void Bit32_FollowsLua52()
		{
			Assert.AreEqual("4294967295|4294967294|4294967292|2|2|4294967294|0|0|2|0|4294967295|4160749568|10|1|4|16|4294967295|0|true",
				RunString(@"
					local b = bit32
					return table.concat({ b.band(-1), b.bor(-2), b.band(2^40 - 4), b.band(1.5), b.band(2.5), b.band(-1.5),
						b.lshift(1, 32), b.rshift(1, -32), b.lshift(1, 1.9), b.lshift(-1, 64), b.arshift(-1, 1),
						b.arshift(0x80000000, 4), b.extract(0xa0001111, 28, 4), b.extract(0xa0001111, 31),
						b.replace(0, 1, 2), b.replace(0, 3, 4), b.band(), b.bor(), tostring(b.btest()) }, '|')"));
		}

		// Entry 30: load treated "" from a reader as an error, let a reader's error through, ignored mode and
		// took only a table as env.
		[Test]
		public void Load_ReaderModeAndEnv()
		{
			Assert.AreEqual("5|nil rd|nil attempt to load a text chunk (mode is 'b')|nil attempt to load a binary chunk (mode is 't')|5|false|42",
				RunString(@"
					local parts, i = { 'return 5', '' }, 0
					local r1 = load(function() i = i + 1 return parts[i] end)()
					local f2, e2 = load(function() error('rd', 0) end)
					local f3, e3 = load('return 1', '=e', 'b')
					local f4, e4 = load(string.dump(function() return 1 end), '=e', 't')
					local r5 = load('return _ENV', '=e', 't', 5)()
					local ok6 = pcall(load('return x', '=e', 't', nil))
					local r7 = load(function() local n = 0 return function() n = n + 1 if n == 1 then return 42 end end end)
					return table.concat({ r1, tostring(f2) .. ' ' .. e2, tostring(f3) .. ' ' .. e3, tostring(f4) .. ' ' .. e4,
						r5, tostring(ok6), tostring(load('return ' .. 42)()) }, '|')"));
		}

		// Entry 20: package.loaded had no _G and no package entry; cpath, loadlib and searchpath were missing.
		[Test]
		public void Package_LoadedAndCLibraryFields()
		{
			DynValue r = Run(@"
				local f, e, w = package.loadlib('x', 'y')
				local p, tried = package.searchpath('no.such.mod', './?.lua;./?/init.lua')
				return package.loaded._G == _G, package.loaded.package == package, package.cpath, f, e, w, p, tried");

			Assert.IsTrue(r.Tuple[0].Boolean);
			Assert.IsTrue(r.Tuple[1].Boolean);
			Assert.AreEqual("", r.Tuple[2].String);
			Assert.IsTrue(r.Tuple[3].IsNil());
			Assert.AreEqual("dynamic libraries not enabled; check your Lua installation", r.Tuple[4].String);
			Assert.AreEqual("absent", r.Tuple[5].String);
			Assert.IsTrue(r.Tuple[6].IsNil());
			StringAssert.Contains("no file './no" + System.IO.Path.DirectorySeparatorChar + "such" + System.IO.Path.DirectorySeparatorChar + "mod.lua'", r.Tuple[7].String);
		}

		// Entry 10: collectgarbage("count") returned nothing, so scripts that log memory failed with "attempt to
		// perform arithmetic on a nil value". It is now the managed heap of the process, in KB, plus the
		// remainder in bytes as Lua 5.2's second result.
		[Test]
		public void CollectGarbage_CountIsTheManagedHeapInKilobytes()
		{
			// Settle the heap, so that collecting earlier tests' garbage cannot hide the growth measured below.
			System.GC.Collect();
			System.GC.WaitForPendingFinalizers();
			System.GC.Collect();

			DynValue r = Run(@"
				local before = collectgarbage('count')
				local t = {}
				for i = 1, 1000000 do t[i] = i end
				local after, bytes = collectgarbage('count')
				return before, after, bytes, select('#', collectgarbage('count')), #t");

			double before = r.Tuple[0].Number, after = r.Tuple[1].Number, bytes = r.Tuple[2].Number;

			Assert.Greater(before, 0);
			// A million live array slots take at least 8 bytes each on every runtime.
			Assert.Greater(after - before, 1000000 * 8 / 1024.0, "the count must grow with what the script allocates");
			Assert.AreEqual(2, r.Tuple[3].Number);
			// As in Lua 5.2: the KB as a float, and the bytes past the last whole KB as an integer.
			Assert.AreEqual(System.Math.Floor(bytes), bytes);
			Assert.IsTrue(bytes >= 0 && bytes < 1024);
			Assert.AreEqual(after * 1024, System.Math.Floor(after) * 1024 + bytes);
			Assert.AreEqual(1000000, r.Tuple[4].Number);
		}

		// Entry 10: collectgarbage() and "collect" returned nothing and forced a blocking full collection, a
		// stall for a script that calls it every frame. They ask for an optimized collection and return 0.
		[Test]
		public void CollectGarbage_CollectReturnsZero()
		{
			Assert.AreEqual("0 0 1 0",
				RunString("return table.concat({ collectgarbage(), collectgarbage('collect'), select('#', collectgarbage()), collectgarbage(nil) }, ' ')"));
		}

		// Entry 10: the options that tune or stop Lua's collector have nothing to act on in the CLR. They return
		// what Lua 5.2 returns for them, so code written for it runs; the differences are commented.
		[Test]
		public void CollectGarbage_TuningOptionsAreNoOpsWithLua52Results()
		{
			Assert.AreEqual("true true 0 true 0 200 200 200 200 0 0 1",
				RunString(@"
					local r = {
						-- Lua 5.2: false until a step ends a cycle. True here, so loops that wait for one end.
						tostring(collectgarbage('step')),
						tostring(collectgarbage('isrunning')),
						collectgarbage('stop'),
						-- Lua 5.2: false after 'stop'. The CLR collector cannot be stopped.
						tostring(collectgarbage('isrunning')),
						collectgarbage('restart'),
						-- Lua 5.2 returns the previous setting (200 at first); nothing is stored here.
						collectgarbage('setpause', 100),
						collectgarbage('setpause'),
						collectgarbage('setstepmul', 400),
						collectgarbage('setmajorinc'),
						collectgarbage('generational'),
						collectgarbage('incremental'),
					}
					local n = 0
					repeat n = n + 1 until collectgarbage('step') or n > 10
					r[#r + 1] = n
					return table.concat(r, ' ')"));
		}

		// Entry 10: any option was accepted, so a typo went unnoticed. Lua 5.2 checks the option before the
		// second argument, and the second argument for every option.
		[Test]
		public void CollectGarbage_InvalidArgumentsAreErrors()
		{
			Assert.AreEqual(
				"bad argument #1 to 'collectgarbage' (invalid option 'x')|" +
				"bad argument #1 to 'collectgarbage' (invalid option 'COUNT')|" +
				"bad argument #1 to 'collectgarbage' (invalid option '1')|" +
				"bad argument #1 to 'collectgarbage' (string expected, got table)|" +
				"bad argument #1 to 'collectgarbage' (string expected, got boolean)|" +
				"bad argument #2 to 'collectgarbage' (number expected, got string)|" +
				"bad argument #2 to 'collectgarbage' (number expected, got table)|" +
				"bad argument #1 to 'collectgarbage' (invalid option 'x')|" +
				"true true",
				RunString(@"
					local function e(...) local ok, m = pcall(collectgarbage, ...) return ok and 'no error' or m end
					return table.concat({ e('x'), e('COUNT'), e(1), e({}), e(true), e('count', 'x'), e(nil, {}), e('x', {}),
						tostring(pcall(collectgarbage, 'count', '10')) .. ' ' .. tostring(pcall(collectgarbage, 'collect', 2.7)) }, '|')"));
		}

		// Entry 29: Lua 5.2's default build (LUA_COMPAT_ALL) keeps loadstring as another name of load, and
		// 5.1-era scripts call it everywhere; here it was nil.
		[Test]
		public void Loadstring_IsLoadUnderItsLua51Name()
		{
			Assert.AreEqual("2|4 5|nil string|7|nil attempt to load a text chunk (mode is 'b')|" +
				"bad argument #1 to 'loadstring' (function expected, got no value)|" +
				// Lua 5.2: "(string expected, got table)"; MoonSharp names nil for every optional argument (entry 13).
				"bad argument #2 to 'loadstring' (string expected, got table)",
				RunString(@"
					local f, e = loadstring('x x')
					local i = 0
					local g = loadstring(function() i = i + 1 if i == 1 then return 'return 7' end end)
					local h, he = loadstring('return 1', '=n', 'b')
					return table.concat({ loadstring('return 1 + 1')(), table.concat({ loadstring('return ...', '=x')(4, 5) }, ' '),
						tostring(f) .. ' ' .. type(e), g(), tostring(h) .. ' ' .. he,
						select(2, pcall(loadstring)), select(2, pcall(loadstring, 'return 1', {})) }, '|')"));
		}

		// Entry 29: loadstring compiles code, so it comes with load (CoreModules.LoadMethods): a sandbox without
		// load must not gain it. table.maxn and math.log10 come with their libraries.
		[Test]
		public void Lua51Names_FollowTheirLibraries()
		{
			Script soft = new Script(CoreModules.Preset_SoftSandbox);
			Assert.IsTrue(soft.Globals.Get("load").IsNil());
			Assert.IsTrue(soft.Globals.Get("loadstring").IsNil());

			Script full = new Script(CoreModules.Preset_Default);
			Assert.AreEqual(DataType.ClrFunction, full.Globals.Get("loadstring").Type);

			Script hard = new Script(CoreModules.Preset_HardSandbox);
			Assert.AreEqual(DataType.ClrFunction, hard.Globals.Get("table").Table.Get("maxn").Type);
			Assert.AreEqual(DataType.ClrFunction, hard.Globals.Get("math").Table.Get("log10").Type);

			Assert.IsTrue(new Script(CoreModules.Preset_HardSandbox & ~CoreModules.Table).Globals.Get("table").IsNil());
		}

		// Entry 29: table.maxn, from Lua 5.1 and kept by Lua 5.2's default build: the largest positive numeric key,
		// fractional keys included, read raw.
		[Test]
		public void TableMaxn_FollowsLua52()
		{
			Assert.AreEqual("0 3 1.5 0 100 0 0 true 2 9007199254740992|" +
				"bad argument #1 to 'table.maxn' (table expected, got no value)|" +
				"bad argument #1 to 'table.maxn' (table expected, got number)",
				RunString(@"
					local m = table.maxn
					local t = { 1, 2, 3 } t[3] = nil
					local r = { m({}), m({ 1, 2, 3 }), m({ [1.5] = 1 }), m({ [-3] = 1 }), m({ [100] = 1, 2 }), m({ a = 1, ['5'] = 2 }),
						m(setmetatable({}, { __index = { [5] = 1 }, __len = function() return 9 end })), m({ [1/0] = 1 }) == 1/0, m(t) }
					for i = 1, #r do r[i] = tostring(r[i]) end
					r[#r + 1] = string.format('%.0f', m({ [2^53] = 1, [-1] = 2, [0.5] = 3 }))
					return table.concat(r, ' ') .. '|' .. select(2, pcall(m)) .. '|' .. select(2, pcall(m, 5))"));
		}

		// Entry 29: math.log10, from Lua 5.1 and kept by Lua 5.2's default build.
		[Test]
		public void MathLog10_FollowsLua52()
		{
			DynValue r = Run(@"
				return math.log10(1000), math.log10(1e-3), math.log10('100'), math.log10(0), math.log10(-1),
					select(2, pcall(math.log10)), select(2, pcall(math.log10, 'a'))");

			Assert.AreEqual(3, r.Tuple[0].Number);
			Assert.AreEqual(-3, r.Tuple[1].Number);
			Assert.AreEqual(2, r.Tuple[2].Number);
			Assert.AreEqual(double.NegativeInfinity, r.Tuple[3].Number);
			Assert.IsTrue(double.IsNaN(r.Tuple[4].Number));
			Assert.AreEqual("bad argument #1 to 'math.log10' (number expected, got no value)", r.Tuple[5].String);
			Assert.AreEqual("bad argument #1 to 'math.log10' (number expected, got string)", r.Tuple[6].String);
		}

		// lmathlib.c multiplies and divides by the constant PI / 180. Another order of the same operations
		// rounds differently: math.rad(3) was 0.052359877559829883. The numbers are those of Lua 5.2.4.
		[Test]
		public void MathRadAndDeg_RoundAsLua()
		{
			Script script = new Script(CoreModules.Preset_Complete);

			Assert.AreEqual(0.05235987755982989, script.DoString("return math.rad(3)").Number);
			Assert.AreEqual(5.7295779513082319e+101, script.DoString("return math.deg(1e100)").Number);
			Assert.AreEqual(System.Math.PI, script.DoString("return math.rad(180)").Number);
			Assert.AreEqual(180.0, script.DoString("return math.deg(math.pi)").Number);
		}

		// llex.c takes \n, \r, \r\n and \n\r each as one line break. A carriage return alone was no line break:
		// a line comment ran on over the code after it, a long string dropped it, a backslash before it failed.
		// The expected values are those of Lua 5.2.4.
		[Test]
		public void Lexer_ACarriageReturnAloneIsALineBreak()
		{
			Script script = new Script(CoreModules.Preset_Complete);

			string[,] cases =
			{
				{ "local a = 1 -- comment\rreturn a", "1" },
				{ "return #[[a\rb]]", "3" },
				{ "return #'\\\r'", "1" },
				{ "return [[\ra\r\nb\n\rc\rd]]", "aNbNcNd" },
				{ "return 'a\\\n\rb\\\r\nc\\\rd'", "aNbNcNd" },
				{ "local a = 1 --[[ long\rcomment ]] return a + 1", "2" },
				{ "local a = 1\r\n-- c\r\nreturn a + 2", "3" },
			};

			for (int i = 0; i < cases.GetLength(0); i++)
			{
				DynValue r = script.LoadString(cases[i, 0]).Function.Call();
				Assert.AreEqual(cases[i, 1], r.CastToString().Replace("\n", "N").Replace("\r", "R"), "case " + i);
			}

			// Lines are counted the same way: Lua says "c:3: x".
			ScriptRuntimeException error = Assert.Throws<ScriptRuntimeException>(() => script.DoString("local a = 1\rlocal b = 2\rerror('x')", null, "c"));
			StringAssert.StartsWith("c:(3,", error.DecoratedMessage);
			error = Assert.Throws<ScriptRuntimeException>(() => script.DoString(" \r\r\n--a\r\r--b\r\n\terror('x')", null, "c"));
			StringAssert.StartsWith("c:(6,", error.DecoratedMessage);

			Assert.Throws<SyntaxErrorException>(() => script.LoadString("return 'a\rb'"));
		}
	}
}
