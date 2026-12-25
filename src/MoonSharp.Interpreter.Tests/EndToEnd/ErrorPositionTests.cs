using System.Collections.Generic;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Where errors say they happened. The expected values of the LikeLua tests are the output of Lua 5.2.4, built
	/// from lua.org's source, for the same script loaded under the name "=c".
	/// </summary>
	[TestFixture]
	public class ErrorPositionTests
	{
		static string Run(string code, bool luaLocations, bool dumps = false)
		{
			var script = new Script(CoreModules.Preset_Complete);
			if (dumps) script.AllowingDumps();
			script.Options.UseLuaErrorLocations = luaLocations;
			DynValue result = script.DoString(code, null, "c");
			DynValue[] values = result.Type == DataType.Tuple ? result.Tuple : new[] { result };
			return string.Join(" | ", System.Array.ConvertAll(values, v => v.ToPrintString()));
		}

		static void LikeLua(string expected, string code)
		{
			Assert.AreEqual(expected, Run(code, true), code);
		}

		[Lua52]
		[Test]
		public void CoroutineResume_ErrorHasThePositionInTheCoroutine()
		{
			LikeLua("false | c:2: x", "return coroutine.resume(coroutine.create(function()\n error('x') end))");
			LikeLua("false | c:2: x", "return coroutine.resume(coroutine.create(function() local function g() error('x', 2) end\n g() end))");
			LikeLua("false | x", "return coroutine.resume(coroutine.create(function() error('x', 0) end))");
			LikeLua("false | c:2: attempt to perform arithmetic on a nil value", "return coroutine.resume(coroutine.create(function()\n local x = nil + 1 end))");
			LikeLua("false | c:1: bad argument #1 to 'len' (string expected, got table)", "return coroutine.resume(coroutine.create(function() string.len({}) end))");
			LikeLua("false | c:2: y", "local co = coroutine.create(function() coroutine.yield(1)\n error('y') end) coroutine.resume(co) return coroutine.resume(co)");
			LikeLua("false | c:1: 42 | string", "local a, b = coroutine.resume(coroutine.create(function() error(42) end)) return a, b, type(b)");

			Assert.AreEqual("false | c:(1,57-62): x", Run("return coroutine.resume(coroutine.create(function() error('x') end))", false));
		}

		[Test]
		public void CoroutineResume_ErrorWithoutLuaCodeHasNoPosition()
		{
			LikeLua("false | msg", "return coroutine.resume(coroutine.create(error), 'msg')");
			LikeLua("true | false | x", "return coroutine.resume(coroutine.create(pcall), error, 'x')");
			LikeLua("false | cannot resume dead coroutine", "local co = coroutine.create(function() end) coroutine.resume(co) return coroutine.resume(co)");
			LikeLua("false | cannot resume non-suspended coroutine", "return coroutine.resume(coroutine.running())");
		}

		[Test]
		public void CoroutineWrap_AddsThePositionOfEachCallOnce()
		{
			LikeLua("false | c:2: c:1: x", "local f = coroutine.wrap(function() error('x') end) return pcall(function()\n f() end)");
			LikeLua("false | c:4: c:2: c:1: x", "local f = coroutine.wrap(function() local g = coroutine.wrap(function() error('x') end)\n g() end) return pcall(function()\n\n f() end)");
			LikeLua("false | c:2: c:1: x", "local co = coroutine.create(function() local g = coroutine.wrap(function() error('x') end)\n g() end) return coroutine.resume(co)");
			LikeLua("false | c:2: c:1: gen", "local f = coroutine.wrap(function() coroutine.yield(1) error('gen') end) return pcall(function()\n for x in f do end end)");
			LikeLua("false | c:1: x", "local f = coroutine.wrap(function() error('x', 0) end) return pcall(function() f() end)");
			// Lua 5.5 leaves the number alone.
			LikeLua(Script.DefaultOptions.LanguageVersion == LuaVersion.Lua55 ? "false | 42 | number" : "false | c:1: 42 | string", "local f = coroutine.wrap(function() error(42, 0) end) local ok, m = pcall(function() f() end) return ok, m, type(m)");
			LikeLua("false | c:1: cannot resume dead coroutine", "local f = coroutine.wrap(function() end) f() return pcall(function() f() end)");
			LikeLua("false | Hc:1: c:1: x", "local f = coroutine.wrap(function() error('x') end) return xpcall(function() f() end, function(m) return 'H' .. m end)");
		}

		// The line was that of the statement's start, or of the first '..'.
		[Lua52]
		[Test]
		public void ConstructorAndConcat_OverSeveralLines()
		{
			LikeLua("false | c:3: table index is nil", "return pcall(function() local t = {\n a = 1,\n [nil] = 2,\n b = 3\n} end)");
			LikeLua("false | c:4: table index is nil", "return pcall(function() local f = function() end local t = {\n a = 1, f(),\n [nil] =\n f(),\n b = 3\n} end)");
			LikeLua("false | c:3: attempt to concatenate local 'a' (a table value)", "return pcall(function() local a = {} return a .. 'x' ..\n 'z'\n .. 'y' end)");
			LikeLua("false | c:2: attempt to concatenate field 'b' (a nil value)", "return pcall(function() local a = {} return 'x' .. a.b\n .. 'x' end)");
		}

		// C# code calls the function: there is no call in Lua code to name.
		[Test]
		public void CoroutineWrap_CalledFromCSharpKeepsThePositionInTheCoroutine()
		{
			LikeLua("false | c:1: x", "return pcall(coroutine.wrap(function() error('x') end))");
			LikeLua("true | false | c:2: c:1: x", "local f = coroutine.wrap(function() local g = coroutine.wrap(function() error('x') end)\n g() end) return pcall(pcall, f)");
			LikeLua("false | Hc:1: x", "return xpcall(coroutine.wrap(function() error('x') end), function(m) return 'H' .. m end)");
			LikeLua("false | c:1: x", "local f = coroutine.wrap(function() error('x') end) return pcall(function()\n table.sort({ 3, 2, 1 }, f) end)");
			LikeLua("false | c:1: x", "local f = coroutine.wrap(function() error('x') end) return pcall(function()\n string.gsub('abc', '.', f) end)");
			LikeLua("false | cannot resume dead coroutine", "local f = coroutine.wrap(function() end) f() return pcall(f)");
			LikeLua("false | m", "return pcall(coroutine.wrap(error), 'm')");
		}

		[Lua52]
		[Test]
		public void Coroutines_PassErrorValuesThatAreNotStringsByIdentity()
		{
			LikeLua("false | true", "local t = {} local ok, e = coroutine.resume(coroutine.create(function() error(t) end)) return ok, e == t");
			LikeLua("false | true", "local t = {} local f = coroutine.wrap(function() coroutine.wrap(function() error(t) end)() end) local ok, e = pcall(function() f() end) return ok, e == t");
			LikeLua("false | nil", "local f = coroutine.wrap(function() error() end) return pcall(function() f() end)");
		}

		// coroutine.wrap puts the position of its call in front of a message. For Lua 5.2 a number is a message
		// (lua_isstring), for Lua 5.5 only a string is: error(111) arrives as the number. Values of lua 5.2.4 and 5.5.1.
		[Test]
		public void CoroutineWrap_PassesANumberOnAsTheNumberInLua55()
		{
			string code = @"
				local function t(v) return type(v) .. ' ' .. tostring(v) end
				local a = t(select(2, pcall(coroutine.wrap(function() error(111) end))))
				local b = t(select(2, pcall(function() coroutine.wrap(function() error(1.5, 2) end)() end)))
				local c = t(select(2, pcall(function() coroutine.wrap(function() error('s', 0) end)() end)))
				local f = coroutine.wrap(function() error(42, 0) end)
				local d = t(select(2, pcall(function() f() end)))
				return a, b, c, d";

			foreach (bool lua55 in new[] { true, false })
			{
				var script = new Script(CoreModules.Preset_Complete, lua55 ? LuaVersion.Lua55 : LuaVersion.Lua52);
				script.Options.UseLuaErrorLocations = true;
				DynValue[] r = script.DoString(code, null, "=c").Tuple;

				Assert.AreEqual(lua55 ? "number 111 | number 1.5 | string c:5: s | number 42" : "string c:3: 111 | string c:4: 1.5 | string c:5: s | string c:7: 42",
					r[0].String + " | " + r[1].String + " | " + r[2].String + " | " + r[3].String);
			}
		}

		// The error comes from Lua code below the C# function that pcall calls.
		[Test]
		public void Pcall_OfACSharpFunctionKeepsThePosition()
		{
			LikeLua("false | c:1: x", "return pcall(table.sort, { 3, 2, 1 }, function() error('x') end)");
			LikeLua("false | c:1: x", "return pcall(string.gsub, 'abc', '.', function() error('x') end)");
			LikeLua("false | wrong number of arguments to 'insert'", "return pcall(table.insert, {})");
		}

		[Test]
		public void Pcall_OfErrorCountsPcallAsALevel()
		{
			LikeLua("false | x", "return pcall(error, 'x')");
			LikeLua("false | x", "return pcall(error, 'x', 1)");
			LikeLua("false | c:2: x", "return pcall(function()\n local ok, e = pcall(error, 'x', 2) error(e, 0) end)");
			LikeLua("true | false | c:1: x", "return pcall(function() return xpcall(error, function(m) return m end, 'x', 2) end)");
		}

		[Test]
		public void HostSeesThePositionsOfAWrappedCoroutinesError()
		{
			var script = new Script(CoreModules.Preset_Complete);
			var ex = Assert.Throws<ScriptRuntimeException>(() => script.DoString("local f = coroutine.wrap(function() error('x') end)\nf()", null, "c"));
			Assert.AreEqual("c:(2,1-3): c:(1,41-46): x", ex.DecoratedMessage);
		}

		// coroutine.wrap puts a position before a text; in Lua 5.5 not before a number, which it leaves one, or before a memory error, which has its own already.
		[Test]
		public void WrappedCoroutine_ErrorsThatAreNoText()
		{
			const string CODE = @"local out = {}
local function try(f) local _, e = pcall(function() local x = coroutine.wrap(f)() return x end) out[#out + 1] = type(e) .. ' ' .. tostring(e) end
try(function() error(2.5) end)
try(function() error('x', 0) end)
try(function() error(true) end)
try(function() local s = ('x'):rep(1e7) end)
return table.concat(out, '|')";

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				var script = new Script(CoreModules.Preset_Complete, version) { MemoryLimit = 4 << 20 };
				Assert.AreEqual(version == LuaVersion.Lua55 ? "number 2.5|string c:(2,52-81): x|boolean true|string c:(6,15-39): not enough memory"
					: "string c:(2,52-81): c:(3,20-25): 2.5|string c:(2,52-81): x|boolean true|string c:(2,52-81): c:(6,15-39): not enough memory", script.DoString(CODE, null, "c").String);
			}
		}

		// broken() raises the SyntaxErrorException of a module that does not compile, as require does.
		static Script WithBrokenModule()
		{
			var script = new Script(CoreModules.Preset_Complete);
			script.Globals["broken"] = DynValue.NewCallback((ctx, args) => ctx.GetScript().LoadString("x = = 1", null, "broken.lua"));
			return script;
		}

		const string BrokenMessage = "broken.lua:(1,4-5): unexpected symbol near '='";

		[Test]
		public void CompileErrorWhileRunning_IsCaughtByCoroutines()
		{
			Script script = WithBrokenModule();

			DynValue resumed = script.DoString("return coroutine.resume(coroutine.create(function() broken() end))");
			Assert.AreEqual(false, resumed.Tuple[0].Boolean);
			Assert.AreEqual(BrokenMessage, resumed.Tuple[1].String);

			DynValue wrapped = script.DoString("local f = coroutine.wrap(function() broken() end)\nreturn pcall(function() f() end)", null, "c");
			Assert.AreEqual("c:(2,25-27): " + BrokenMessage, wrapped.Tuple[1].String);

			Assert.AreEqual("suspended,dead", script.DoString(@"
				local co = coroutine.create(function() broken() end)
				local before = coroutine.status(co)
				coroutine.resume(co)
				return before .. ',' .. coroutine.status(co)").String);
		}

		[Test]
		public void CompileErrorInAMessageHandler_IsAnErrorInErrorHandling()
		{
			Script script = WithBrokenModule();

			foreach (string call in new[] { "xpcall(function() error('a') end, function() broken() end)", "xpcall(error, function() broken() end, 'a')", "xpcall(error, broken, 'a')" })
			{
				DynValue result = script.DoString("return " + call);
				Assert.AreEqual(false, result.Tuple[0].Boolean, call);
				Assert.AreEqual("error in error handling", result.Tuple[1].String, call);
			}
		}

		[Test]
		public void InterruptsAndHostExceptions_PassCoroutinesAndMessageHandlers()
		{
			foreach (string code in new[]
			{
				"coroutine.resume(coroutine.create(function() stop() end))",
				"coroutine.wrap(function() stop() end)()",
				"xpcall(function() error('a') end, function() stop() end)",
			})
			{
				var script = new Script(CoreModules.Preset_Complete);
				script.Globals["stop"] = DynValue.NewCallback((ctx, args) => { throw new System.InvalidOperationException("host"); });
				Assert.Throws<System.InvalidOperationException>(() => script.DoString(code), code);

				script = new Script(CoreModules.Preset_Complete);
				script.Options.InterruptHandler = executed => true;
				Assert.Throws<ScriptInterruptedException>(() => script.DoString("local function stop() while true do end end " + code), code);
			}
		}

		[Test]
		public void Dofile_CompileErrorHasThePositionInTheFile()
		{
			var script = new Script(CoreModules.Preset_Complete);
			script.Options.ScriptLoader = new BrokenFileLoader();

			foreach (string call in new[] { "pcall(dofile, 'broken.lua')", "pcall(function() dofile('broken.lua') end)" })
				Assert.AreEqual(BrokenMessage, script.DoString("return " + call).Tuple[1].String, call);
		}

		class BrokenFileLoader : Loaders.ScriptLoaderBase
		{
			public override bool ScriptFileExists(string name) { return name == "broken.lua"; }
			public override object LoadFile(string file, Table globalContext) { return "x = = 1"; }
		}

		// A call from C# into Lua (a comparator, a typed delegate) must not make the calling loop yieldable: the
		// yield then ended the host's call as if the script had returned.
		[Test]
		public void YieldOutsideACoroutine_AfterACallFromCSharp_IsAnError()
		{
			const string Message = "attempt to yield from outside a coroutine";

			foreach (string call in new[] { "table.sort({ 2, 1 }, function(a, b) return a < b end)", "typed(function(x) return x end)" })
			{
				var script = new Script(CoreModules.Preset_Complete);
				script.Globals["typed"] = DynValue.NewCallback((ctx, args) => { args[0].Function.Call<double, double>(1.0); return DynValue.Nil; });

				DynValue result = script.DoString(call + " local ok, e = pcall(coroutine.yield, 1) return ok, e, 'ran on'");
				Assert.AreEqual(false, result.Tuple[0].Boolean, call);
				Assert.IsTrue(result.Tuple[1].String.Contains(Message), call);
				Assert.AreEqual("ran on", result.Tuple[2].String, call);

				// and from a nested call, inside a coroutine
				result = script.DoString(@"
					local message
					local ok, e = coroutine.resume(coroutine.create(function()
						table.sort({ 2, 1 }, function(a, b) " + call + @" local _, m = pcall(coroutine.yield, 1) message = m return a < b end)
					end))
					return message or 'no error'");
				Assert.IsTrue(result.String.Contains("attempt to yield across a CLR-call boundary"), call);
			}
		}

		[Test]
		public void MessageHandler_SeesTheLineOfTheFailingOperator()
		{
			const string Line = "end, function(m) return debug.getinfo(2, 'l').currentline end)";

			LikeLua("false | 2", "return xpcall(function()\n local x = nil + 1 " + Line);
			LikeLua("false | 3", "return xpcall(function() local x\n\n x() " + Line);
			LikeLua("false | 2", "return xpcall(function() local x\n x.y = 1 " + Line);
			LikeLua("false | 2", "return xpcall(function()\n if {} < {} then end " + Line);
			LikeLua("false | 2", "return xpcall(function()\n for i = 1, 'x' do end " + Line);
			LikeLua("false | 3", "local f = coroutine.wrap(function() return xpcall(function()\n coroutine.yield()\n local x = nil + 1 " + Line + " end) f() return f()");
			LikeLua("false | 3,4", "return xpcall(function()\n local t = setmetatable({}, { __index = function(t, k)\n return k + 1 end })\n return t.x end, function() return debug.getinfo(2, 'l').currentline .. ',' .. debug.getinfo(3, 'l').currentline end)");
			LikeLua("false | c:2: h", "return xpcall(function()\n local x = nil + 1 end, function() local ok, e = pcall(function() error('h', 4) end) return e end)");
		}

		[Test]
		public void MessageHandler_BelowACSharpFunctionSeesItWithoutALine()
		{
			LikeLua("false | C-1,2", "return xpcall(function()\n error('x') end, function(m) return debug.getinfo(2, 'S').what .. debug.getinfo(2, 'l').currentline .. ',' .. debug.getinfo(3, 'l').currentline end)");
			LikeLua("false | -1", "return xpcall(string.rep, function(m) return debug.getinfo(2, 'l').currentline end)");
		}

		[Test]
		public void Traceback_AsTheMessageHandlerStartsAtTheError()
		{
			foreach (string error in new[] { "local x = nil + 1", "error('x')" })
			{
				string text = Run("return xpcall(function()\n " + error + " end, debug.traceback)", true);
				string[] frames = text.Substring(text.IndexOf("stack traceback:")).Split(new[] { "\n\t" }, System.StringSplitOptions.None);
				StringAssert.StartsWith("c:2: in ", frames[error[0] == 'e' ? 2 : 1], error);
			}
		}

		// Each runs in a coroutine, so the levels below the test's code are the same in both.
		static void Traceback(string expected, string body)
		{
			LikeLua("stack traceback:" + expected, "return coroutine.wrap(function() " + body + " end)()");
		}

		[Test]
		public void Traceback_NamesFunctionsAsLua()
		{
			Traceback("\n\tc:1: in function <c:1>", "return (debug.traceback())");
			Traceback("\n\tc:1: in function 'f'\n\tc:1: in function <c:1>", "local function f() return (debug.traceback()) end local s = f() return s");
			Traceback("\n\tc:1: in function 'm'\n\tc:1: in function <c:1>", "local t = { m = function() return (debug.traceback()) end } local s = t:m() return s");
			Traceback("\n\tc:1: in function '__index'\n\tc:1: in function <c:1>", "local t = setmetatable({}, { __index = function() return (debug.traceback()) end }) local s = t.x return s");
			Traceback("\n\tc:1: in function 'for iterator'\n\tc:1: in function <c:1>", "for s in function() return (debug.traceback()) end do return s end");
			Traceback("\n\tc:1: in function <c:1>\n\t[C]: in function 'sort'\n\tc:1: in function <c:1>", "local s table.sort({ 1, 2 }, function(a, b) s = s or debug.traceback() return a < b end) return s");
			Traceback("\n\t[C]: in function 'traceback'\n\tc:1: in function <c:1>", "local s = debug.traceback(nil, 0) return s");
			Traceback("\n\t[C]: in function 'pcall'\n\tc:1: in function <c:1>", "local _, s = pcall(debug.traceback) return s");
			Traceback("", "local s = debug.traceback(nil, 5) return s");
			LikeLua("m\nstack traceback:\n\tc:1: in main chunk", "local s = debug.traceback('m') return (s:gsub(\"function 'fn'.*\", 'main chunk'))");
		}

		[Test]
		public void Traceback_OfAnErrorInAMessageHandler()
		{
			Traceback("\n\tc:2: in function <c:1>\n\t[C]: in function 'xpcall'\n\tc:1: in function <c:1>", "local _, s = xpcall(function()\n local x = nil + 1\n end, debug.traceback) return (s:gsub('^.-\\n', ''))");
			Traceback("\n\t[C]: in function 'error'\n\tc:2: in function <c:1>\n\t[C]: in function 'xpcall'\n\tc:1: in function <c:1>", "local _, s = xpcall(function()\n error('x')\n end, debug.traceback) return (s:gsub('^.-\\n', ''))");
		}

		[Test]
		public void Traceback_CutsADeepStackAsLua()
		{
			string f = "\n\tc:1: in function 'f'";
			string last = "\n\tc:1: in function <c:1>";
			string code = "local function f(n) if n == 0 then return (debug.traceback()) end local s = f(n - 1) return s end local s = f(DEPTH) return s";

			Traceback(Repeat(f, 21) + last, code.Replace("DEPTH", "20"));
			Traceback(Repeat(f, 10) + "\n\t..." + Repeat(f, 10) + last, code.Replace("DEPTH", "21"));
			Traceback(Repeat(f, 10) + "\n\t..." + Repeat(f, 10) + last, code.Replace("DEPTH", "5000"));
		}

		static string Repeat(string s, int times)
		{
			return new System.Text.StringBuilder().Insert(0, s, times).ToString();
		}

		[Test]
		public void Traceback_HasPositionsInTheFormatOfErrorMessages()
		{
			Assert.AreEqual("m\nstack traceback:\n\tc:(1,19-48): in function 'f'\n\tc:(1,53-66): in main chunk", Run("local function f() return (debug.traceback('m')) end local s = f() return s", false));
		}

		[Test]
		public void Load_ReaderErrorHasThePositionOfTheCallOfLoad()
		{
			LikeLua("nil | c:1: reader function must return a string", "return load(function() return {} end)");
			Assert.AreEqual("nil | c:(1,0-37): reader function must return a string", Run("return load(function() return {} end)", false));
		}

		[Test]
		public void LuaLocations_ChunkNames()
		{
			LikeLua("false | name:1: x", "return pcall(load(\"error('x')\", '=name'))");
			LikeLua("false | dir/f.lua:1: x", "return pcall(load(\"error('x')\", '@dir/f.lua'))");
			LikeLua("nil | f.lua:2: unexpected symbol near '='", "return load('x =\\n =', '@f.lua')");
			LikeLua("false | [string \"name\"]:1: x", "return pcall(load(\"error('x')\", 'name'))");
			LikeLua("false | [string \"error('x')\"]:1: x", "return pcall(load(\"error('x')\"))");
			LikeLua("nil | [string \"x = = 1...\"]:1: unexpected symbol near '='", "return load('x = = 1\\ny = 2')");
			LikeLua("nil | [string \"x = = '" + new string('-', 38) + "...\"]:1: unexpected symbol near '='", "return load(\"x = = '\" .. ('-'):rep(38) .. \"'\")");
			LikeLua("false | (load):1: x", "return pcall(load((function() local n = 0 return function() n = n + 1 return n == 1 and \"error('x')\" or nil end end)()))");

			Assert.AreEqual("false | =name:(1,5-10): x", Run("return pcall(load(\"error('x')\", '=name'))", false));
			Assert.AreEqual("false | =(load):(1,5-10): x", Run("return pcall(load(\"error('x')\"))", false));
		}

		[Test]
		public void LuaLocations_DumpedCodeWithoutAName()
		{
			Assert.AreEqual("false | (load):1: x", Run("return pcall(load(string.dump(load(\"error('x')\"))))", true, true));
		}

		// A name the host gives is shown as it is.
		[Test]
		public void LuaLocations_HostChunkNames()
		{
			foreach (string[] name in new[] { new[] { "main.lua", "main.lua" }, new[] { "=main", "main" }, new[] { "@main.lua", "main.lua" } })
			{
				var script = new Script(CoreModules.Preset_Complete);
				script.Options.UseLuaErrorLocations = true;
				Assert.AreEqual(name[1] + ":2: x", Assert.Throws<ScriptRuntimeException>(() => script.DoString("\nerror('x')", null, name[0])).DecoratedMessage);
				Assert.AreEqual(name[1] + ":2: unexpected symbol near '='", Assert.Throws<SyntaxErrorException>(() => script.DoString("\nx = =", null, name[0])).DecoratedMessage);
			}
		}

		// Lua 5.5 gives a call the line where its arguments start, Lua 5.2 the line where the expression starts:
		// in `local r = t` / `:y()` / `:z()` the call of z is on line 4 and on line 2. The lines of lua 5.5.1 and 5.2.4.
		[Test]
		public void LuaLocations_ACallOverSeveralLinesHasTheLineOfItsVersion()
		{
			string[] code =
			{
				"a\n(\n23)",
				"local t = {y = function(s) return s end}\nlocal r = t\n  :y()\n  :z()\n",
				"local f = nil\nlocal x = f(\n1,\n2\n)",
				"local a = {x = 13}\na\n.\nx\n(\n23\n)\n",
				"local f\nf\n'x'",
				"local function g() error('e', 2) end\nlocal function f()\n  g\n  (\n  )\nend\nf()",
			};

			foreach (bool lua55 in new[] { true, false })
			{
				var script = new Script(CoreModules.Preset_Complete, lua55 ? LuaVersion.Lua55 : LuaVersion.Lua52);
				script.Options.UseLuaErrorLocations = true;
				var lines = new List<string>();

				foreach (string chunk in code)
				{
					string message = Assert.Throws<ScriptRuntimeException>(() => script.DoString(chunk, null, "=c"), chunk).DecoratedMessage;
					lines.Add(message.Substring(0, message.IndexOf(' ')));
				}

				Assert.AreEqual(lua55 ? "c:2: c:4: c:2: c:5: c:3: c:4:" : "c:1: c:2: c:2: c:2: c:2: c:3:", string.Join(" ", lines));
			}
		}

		[Lua52]
		[Test]
		public void LuaLocations_LineInsideAStatementOverSeveralLines()
		{
			LikeLua("false | c:3: x", "return pcall(function() print(\n 1,\n error('x')) end)");
			LikeLua("false | c:3: attempt to perform arithmetic on a nil value", "return pcall(function() local t = {\n a = 1,\n b = nil + 1 } end)");
			LikeLua("false | c:3: attempt to perform arithmetic on local 'x' (a nil value)", "return pcall(function() local x\n local y = x\n + 1 end)");
			LikeLua("false | c:2: attempt to concatenate a table value", "return pcall(function() local x = 'a'\n .. {}\n end)");
			LikeLua("false | c:3: attempt to index field 'b' (a nil value)", "return pcall(function() local a = {} local x = a\n .b\n .c end)");
			LikeLua("false | c:4: attempt to index field 'b' (a nil value)", "return pcall(function() local a = {}\n a.b.c = {\n 1\n } end)");
			LikeLua("false | c:2: attempt to call method 'g' (a nil value)", "return pcall(function() local a = {}\n a:g(\n 1) end)");
			LikeLua("false | c:3: attempt to get length of a number value", "return pcall(function() return 1,\n 2,\n #5 end)");
			LikeLua("false | 2", "return false, 1 and\n debug.getinfo(1, 'l').currentline");
			LikeLua("nil | c:3", "local f, e = load('x = [[a\\n\\n', '=c') return f, e:match('^c:%d+')");

			Assert.AreEqual("false | c:(1,29-3,12): x", Run("return pcall(function() print(\n 1,\n error('x')) end)", false));
		}

		// Lua gives the call of the iterator the line where the values after 'in' start, in 5.2 and in 5.5.
		[Test]
		public void LuaLocations_TheIteratorOfALoop()
		{
			LikeLua("c:2", "local ok, m = pcall(function() for x in\n nil do end end) return m:match('^c:%d+')");
			LikeLua("c:1", "local ok, m = pcall(function() for x in nil,\n 2\n do end end) return m:match('^c:%d+')");
			LikeLua("c:3", "local ok, m = pcall(function() for\n x, y in\n 5, 1, 2\n do\n break end end) return m:match('^c:%d+')");
		}

		[Test]
		public void LuaLocations_ACSharpFunctionHasNoPosition()
		{
			LikeLua("false | x", "return pcall(function() error('x', 2) end)");
			LikeLua("false | x", "return pcall(function() table.sort({ 2, 1 }, function() error('x', 2) end) end)");
			LikeLua("false | attempt to yield from outside a coroutine", "return pcall(coroutine.yield)");

			Assert.AreEqual("false | [clr]: x", Run("return pcall(function() error('x', 2) end)", false));
		}

		[Test]
		public void LuaLocations_AssertHasThePositionOfItsCall()
		{
			// Lua 5.2, unlike 5.3, adds it: luaB_assert calls luaL_error.
			LikeLua("false | c:1: m", "return pcall(function() assert(false, 'm') end)");
			LikeLua("false | m", "return pcall(assert, false, 'm')");
		}

		[Test]
		public void LuaLocations_ErrorsOfTheVmInACFunctionHaveNoPosition()
		{
			LikeLua("false | invalid key to 'next'", "return pcall(function() next({}, 1) end)");
			LikeLua("false | invalid key to 'next'", "return pcall(function() for k in next, {}, 1 do end end)");
			LikeLua("false | table index is nil", "return pcall(function() rawset({}, nil, 1) end)");
			LikeLua("false | table index is NaN", "return pcall(function() rawset({}, 0/0, 1) end)");
			LikeLua("false | attempt to compare table with number", "return pcall(function() table.sort({ 1, {} }) end)");

			LikeLua("false | attempt to call a number value", "return pcall(function() tostring(setmetatable({}, { __tostring = 5 })) end)");
			LikeLua("false | attempt to call a number value", "return pcall(function() table.concat(setmetatable({}, { __len = 5 })) end)");
			LikeLua("false | attempt to index a number value", "return pcall(function() string.gsub('a', 'a', setmetatable({}, { __index = 5 })) end)");
			LikeLua("false | loop in gettable", "return pcall(function() local t = {} setmetatable(t, { __index = t }) string.gsub('a', 'a', t) end)");
			LikeLua("false | C stack overflow", "return pcall(function() local function f() return string.gsub('a', 'a', f) end f() end)");
			LikeLua("false | c:1: attempt to yield across a CLR-call boundary", "return pcall(function() coroutine.wrap(function() table.sort({ 1, 2 }, coroutine.yield) end)() end)");
			LikeLua("false | true", "local ok, m = pcall(function() dofile('/no/such/file.lua') end) return ok, m:find('^cannot open /no') ~= nil");
			// A metamethod that the VM calls for an operator keeps the position.
			LikeLua("false | c:1: attempt to call a number value" + (Script.DefaultOptions.LanguageVersion == LuaVersion.Lua55 ? " (metamethod 'add')" : ""),
				"return pcall(function() return setmetatable({}, { __add = 5 }) + 1 end)");

			Assert.AreEqual("false | c:(1,28-35): invalid key to 'next'", Run("return pcall(function() next({}, 1) end)", false));
			Assert.AreEqual("false | c:(1,30-42): table index is nil", Run("return pcall(function() rawset({}, nil, 1) end)", false));
		}

		// The return that ends a chunk has no position: the error of its __close said "bytecode:28:". The lines are
		// those of Lua 5.5.1.
		[Test]
		public void Lua55_AMetamethodThatIsNoFunctionIsNamedAtTheLineOfItsOperator()
		{
			var script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			script.Options.UseLuaErrorLocations = true;

			foreach (string[] c in new[]
			{
				new[] { "local a = setmetatable({}, {__close = 5})\nlocal x <close> = a", "k:2: attempt to call a number value (metamethod 'close')" },
				new[] { "local a = setmetatable({}, {__close = 5})\nlocal function f() local x <close> = a\n return 2\n end\n return f()", "k:3: attempt to call a number value (metamethod 'close')" },
				new[] { "local a = setmetatable({}, {__add = 5})\n\nreturn a + 1", "k:3: attempt to call a number value (metamethod 'add')" },
				new[] { "local a = setmetatable({}, {__lt = {}})\nreturn 1,\n a < a", "k:3: attempt to call a table value (metamethod 'lt')" },
			})
			{
				script.Globals["code"] = c[0];
				Assert.AreEqual(c[1], script.DoString("return select(2, pcall(load(code, '=k')))").String, c[0]);
			}
		}

		// The same at the end of the chunk that the host runs: the message and the first entry of CallStack had no position.
		[Test]
		public void Lua55_ACloseThatFailsAtTheEndOfTheMainChunkHasItsLine()
		{
			var script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			script.Options.UseLuaErrorLocations = true;

			var e = Assert.Throws<ScriptRuntimeException>(() => script.DoString("print()\nlocal x <close> = setmetatable({}, {__close = 5})", null, "main"));

			Assert.AreEqual("main:2: attempt to call a number value (metamethod 'close')", e.DecoratedMessage);
			Assert.IsNotNull(e.CallStack[0].Location);
			Assert.AreEqual(2, e.CallStack[0].Location.FromLine);
		}

		[Test]
		public void LuaLocations_ADynamicExpressionHasNoSourceOfItsOwn()
		{
			// Looking for its source ended the host with an ArgumentOutOfRangeException.
			LikeLua("false | unexpected symbol near <eof>", "return pcall(dynamic.eval, '1 +')");
		}

		[Test]
		public void LuaLocations_ACFunctionThatACFunctionCalledHasNoPosition()
		{
			LikeLua("false | bad argument #1 to 'sin' (number expected, got string)", "return pcall(function() string.gsub('a', 'a', math.sin) end)");
			LikeLua("false | bad argument #1 to 'sin' (number expected, got table)", "return pcall(function() tostring(setmetatable({}, { __tostring = math.sin })) end)");
			LikeLua("false | bad argument #1 to 'sin' (number expected, got table)", "return pcall(function() pairs(setmetatable({}, { __pairs = math.sin })) end)");
			LikeLua("false | bad argument #1 to 'sin' (number expected, got string)", "package.preload.m = math.sin return pcall(function() require('m') end)");
			LikeLua("false | m", "return pcall(function() table.sort({ 'm', 'm' }, function(a) error(a, 0) end) end)");
			LikeLua("false | c:1: m", "return pcall(function() string.gsub('a', 'a', function() assert(false, 'm') end) end)");

			Assert.AreEqual("false | c:(1,35-55): bad argument #1 to 'sin' (number expected, got string)",
				Run("return pcall(function() string.gsub('a', 'a', math.sin) end)", false));
		}

		[Test]
		public void Require_BadArgumentHasThePositionOfItsCaller()
		{
			LikeLua("false | c:2: bad argument #1 to 'require' (string expected, got table)", "return pcall(function()\n require({}) end)");
			LikeLua("false | bad argument #1 to 'require' (string expected, got table)", "return pcall(require, {})");
			Assert.AreEqual("false | c:(1,31-35): bad argument #1 to 'require' (string expected, got table)", Run("return pcall(function() require({}) end)", false));
		}
		// The messages of Lua 5.2.4 and 5.5.1, which are the same for these chunks. The fork said "unexpected symbol"
		// for most of them, and took a comma before the ')' of a parameter list.
		[EveryLuaVersion]
		// "\n\r" was two line ends.
		[Test]
		public void SyntaxErrors_EveryLineEndIsOne()
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				foreach (string end in new[] { "\n", "\r", "\r\n", "\n\r" })
				{
					foreach (string code in new[] { "x = 1@y = = 1", "x = 1 -- c@y = = 1", "--[[ a@]] y = = 1", "x = [[a@]] y = = 1", "x = 'a\\@' y = = 1", "x = 'a\\z @ b' y = = 1" })
					{
						Script s = new Script(CoreModules.Preset_Complete, version);
						s.Options.UseLuaErrorLocations = true;
						SyntaxErrorException e = Assert.Throws<SyntaxErrorException>(() => s.DoString(code.Replace("@", end), null, "c"));
						Assert.AreEqual("c:2: unexpected symbol near '='", e.DecoratedMessage, code);

						if (code.Contains("\\@"))
							continue; // the second one ends the string

						e = Assert.Throws<SyntaxErrorException>(() => s.DoString(code.Replace("@", end + end + end), null, "c"));
						Assert.AreEqual("c:4: unexpected symbol near '='", e.DecoratedMessage, code);
					}

					Assert.AreEqual("a\nb\n\nc", new Script(CoreModules.Preset_Complete, version).DoString("return [[" + end + "a" + end + "b" + end + end + "c]]").String);
				}
			}
		}

		[Test]
		public void SyntaxErrors_NameWhatIsMissing()
		{
			string[] cases =
			{
				"if x = 1 then end", "'then' expected near '='",
				"while x = 1 do end", "'do' expected near '='",
				"for i = 1 x do end", "',' expected near 'x'",
				"local t = { 1, 2", "'}' expected near <eof>",
				"f(", "unexpected symbol near <eof>",
				"x = = 2", "unexpected symbol near '='",
				"local ... = 1", "<name> expected near '...'",
				"f(1 ...)", "')' expected near '...'",
				"local function f(p)) end", "unexpected symbol near ')'",
				"return function(a, ...)) return a end", "unexpected symbol near ')'",
				"function t:m(p) ) end", "unexpected symbol near ')'",
				"x = .. 1", "unexpected symbol near '..'",
				"for i in x y end", "'do' expected near 'y'",
				"repeat x = 1 untl x", "syntax error near 'x'",
				"local function f() return 1", "'end' expected near <eof>",
				"if x then else elseif y then end", "'end' expected near 'elseif'",
				"x = }", "unexpected symbol near '}'",
				"local 1 = 2", "<name> expected near '1'",
				"goto 1", "<name> expected near '1'",
				"x = function() end end", "<eof> expected near 'end'",
				"a.b:c = 1", "function arguments expected near '='",
				"x = 1 +", "unexpected symbol near <eof>",
				"return return", "unexpected symbol near 'return'",
				"for 1 = 1, 2 do end", "<name> expected near '1'",
				"t = { a = }", "unexpected symbol near '}'",
				"x = (1", "')' expected near <eof>",
				"x = a[1", "']' expected near <eof>",
				"function f(a,) end", "<name> or '...' expected near ')'",
				"if true then\n  return 1\n", "'end' expected (to close 'if' at line 1) near <eof>",
				"while true do\n x = 1\n", "'end' expected (to close 'while' at line 1) near <eof>",
				"for i = 1, 2 do\n x = 1\n", "'end' expected (to close 'for' at line 1) near <eof>",
				"for k in pairs(t) do\n x = 1\n", "'end' expected (to close 'for' at line 1) near <eof>",
				"function f()\n x = 1\n", "'end' expected (to close 'function' at line 1) near <eof>",
				"local function f()\n x = 1\n", "'end' expected (to close 'function' at line 1) near <eof>",
				"local f = function()\n x = 1\n", "'end' expected (to close 'function' at line 1) near <eof>",
				"do\n x = 1\n", "'end' expected (to close 'do' at line 1) near <eof>",
				"repeat\n x = 1\n", "'until' expected (to close 'repeat' at line 1) near <eof>",
				"if x then\n elseif y then\n else\n", "'end' expected (to close 'if' at line 1) near <eof>",
				"x = {\n 1,\n", "unexpected symbol near <eof>",
				"f(\n 1\n", "')' expected (to close '(' at line 1) near <eof>",
				"x = t[\n 1\n", "']' expected near <eof>",
				"if x then end end", "<eof> expected near 'end'",
				"x", "syntax error near <eof>",
				"x.y", "syntax error near <eof>",
				"x, y", "'=' expected near <eof>",
				"x = 1 y", "syntax error near <eof>",
				"::a", "'::' expected near <eof>",
				"for i do end", "'=' or 'in' expected near 'do'",
				"for i, j = 1, 2 do end", "'in' expected near '='",
				"x = function(a b) end", "')' expected near 'b'",
				"f{1, 2", "'}' expected near <eof>",
				"return 1,", "unexpected symbol near <eof>",
				"local function 1() end", "<name> expected near '1'",
				"x = a.", "<name> expected near <eof>",
				"x = a:b", "function arguments expected near <eof>",
				"local t = {a b}", "'}' expected near 'b'",
			};

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				Script script = new Script(version);

				for (int i = 0; i < cases.Length; i += 2)
				{
					SyntaxErrorException e = Assert.Throws<SyntaxErrorException>(() => script.LoadString(cases[i]), cases[i]);
					Assert.AreEqual(cases[i + 1], e.Message, version + ": " + cases[i]);
				}
			}
		}

		// The place that a function returns to is in the code of its caller, here of another chunk. As Lua 5.2.4 and 5.5.1.
		[Test]
		public void Error_LevelsStepOverTailCallsOfAnotherChunk()
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			foreach (bool registers in new[] { false, true })
			{
				Script script = new Script(CoreModules.Preset_Complete, version);
				script.Options.UseLuaErrorLocations = true;
				script.Options.RegisterVm = registers;

				Assert.AreEqual("c:6: x", script.DoString(@"local raise = load('local raise = ...\nlocal function fail(m)\n  return raise(m, 2)\nend\nreturn fail', '=other')(function(m, l) error(m, l) end)
local function helper(m)
  return raise(m)
end
return select(2, pcall(function()
  helper('x')
end))", null, "c").String, version + ", registers " + registers);
			}
		}

		// What Lua 5.2.4 and 5.5.1 print for this chunk. A function that ends in a tail call of a script's function
		// has no frame in Lua, so the levels of error() do not count it; here it kept its frame and got the blame.
		[EveryLuaVersion]
		[Test]
		public void Error_LevelsStepOverTailCalls()
		{
			string code = @"local lines = {}
local function print(...) lines[#lines + 1] = table.concat({ tostring((...)), tostring((select(2, ...))), tostring((select(3, ...))) }, ' ') end
local function raise(msg, level) error(msg, level) end
local function helper(msg, level)
  return raise(msg, level)
end
print(1, pcall(function()
  helper('x', 2)
end))
print(2, pcall(function() return
  helper('y', 2) end))
local function direct(msg, level)
  return error(msg, level)
end
print(3, pcall(function()
  direct('a')
end))
print(4, pcall(function()
  direct('a', 2)
  return 1
end))
local function outer()
  direct('b', 2)
end
print(5, pcall(function()
  outer()
end))
local function notail(msg)
  local r = raise(msg, 2)
  return r
end
print(6, pcall(function()
  notail('c')
end))
local function paren(msg)
  return (raise(msg, 2))
end
print(7, pcall(function()
  paren('d')
end))
local function two(msg)
  return raise(msg, 2), 1
end
print(8, pcall(function()
  two('e')
end))
local function chain3(msg) return helper(msg, 3) end
print(9, pcall(function()
  chain3('f')
end))
local function viapcall(msg)
  return pcall(raise, msg, 2)
end
print(10, (function()
  local a, b = viapcall('g')
  return a, b
end)())
local function inner_pcall(msg)
  return pcall(function() return raise(msg, 2) end)
end
print(11, inner_pcall('h'))
local t = setmetatable({}, { __index = function(_, k) return error('no field ' .. k, 2) end })
print(12, pcall(function()
  return t.x
end))
print(13, pcall(function()
  local v = t.x
  return v
end))
local obj = { check = function(self, v) if not v then return error('bad', 3) end end }
local function api(v)
  obj:check(v)
end
print(14, pcall(function()
  api(false)
end))
local co = coroutine.wrap(function()
  return helper('k', 2)
end)
print(15, pcall(co))
print(16, pcall(function()
  local ok, e = pcall(direct, 'm', 1)
  return e
end))
print(17, pcall(function()
  return select(2, pcall(direct, 'n', 2))
end))
return table.concat(lines, '\n')";

			string[] expected =
			{
				"1 false c:6: x",
				"2 false y",
				"3 false c:11: a",
				"4 false c:17: a",
				"5 false c:21: b",
				"6 false c:27: c",
				"7 false c:34: d",
				"8 false c:40: e",
				"9 false f",
				"10 false g",
				"11 false h",
				"12 false c:62: no field x",
				"13 false c:65: no field x",
				"14 false c:73: bad",
				"15 false k",
				"16 true c:11: m",
				"17 true n",
			};

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				Script script = new Script(CoreModules.Preset_Complete, version);
				script.Options.UseLuaErrorLocations = true;

				// Two lines before the chunk, which the positions do not count.
				string[] lines = script.DoString(code, null, "c").String.Split('\n');
				Assert.AreEqual(expected.Length, lines.Length);

				for (int i = 0; i < expected.Length; i++)
					Assert.AreEqual(expected[i], System.Text.RegularExpressions.Regex.Replace(lines[i], @"c:(\d+):", m => "c:" + (int.Parse(m.Groups[1].Value) - 2) + ":"), version.ToString());
			}
		}

		// The levels of error() across the two engines, with the answers of Lua 5.5.1 and 5.2.4 (the same). A function
		// with a call of 130 arguments stays stack code (S), the others are register code (R) when that engine is on:
		// each raises through a tail call of each, at levels 1 to 3, plainly and in a coroutine; then tail calls of
		// C# functions, which keep their frame, and a tail call after a yield.
		[EveryLuaVersion]
		[Test]
		public void Error_LevelsStepOverTailCallsBetweenRegisterAndStackCode()
		{
			LikeLua("RR1=c:3: x coRR1=c:18: c:3: x RR2=c:15: x coRR2=c:18: c:18: x RR3=x coRR3=c:18: x RS1=c:3: x coRS1=c:18: c:3: x RS2=c:15: x coRS2=c:18: c:18: x RS3=x coRS3=c:18: x"
				+ " SR1=s:1: x coSR1=c:18: s:1: x SR2=c:15: x coSR2=c:18: c:18: x SR3=x coSR3=c:18: x SS1=s:1: x coSS1=c:18: s:1: x SS2=c:15: x coSS2=c:18: c:18: x SS3=x coSS3=c:18: x error=c:25: x pcall=c:26: x select=c:28: x yield=c:32: x", @"-- a function with a call of 130 arguments stays stack code; S = such a function, R = register code
local many = 'if false then select(' .. ('1, '):rep(130) .. '1) end '
local raiseR = function(m, l) error(m, l) end
local raiseS = load('return function(m, l) ' .. many .. 'error(m, l) end', '=s')()
local out = {}
local function try(name, f) local ok, e = pcall(f) out[#out + 1] = name .. '=' .. tostring(e) end
for _, r in ipairs({ { 'R', raiseR }, { 'S', raiseS } }) do
  local raise = r[2]
  local tailR = function(m, l) return raise(m, l) end
  local tailS = load('local raise = ... return function(m, l) ' .. many .. 'return raise(m, l) end', '=s')(raise)
  for _, t in ipairs({ { 'R', tailR }, { 'S', tailS } }) do
    local tail = t[2]
    for level = 1, 3 do
      try(r[1] .. t[1] .. level, function()
        tail('x', level)
      end)
      try('co' .. r[1] .. t[1] .. level, function()
        return coroutine.wrap(function() tail('x', level) end)()
      end)
    end
  end
end
-- into C# functions
try('error', function() local function f() return error('x', 2) end
  f() end)
try('pcall', function() local function f() return pcall(error, 'x', 2) end
  return select(2, f()) end)
try('select', function() local function g() error('x', 2) end local function f() return select(1, g()) end
  f() end)
try('yield', function() local function g() error('x', 2) end
  local co = coroutine.wrap(function() coroutine.yield() return g() end) co()
  co() end)
return table.concat(out, ' ')");
		}

		// A function that ended in 'return f()' has no frame in Lua. debug.getinfo does not count it, as in Lua 5.5.1
		// and 5.2.4, and f says istailcall: the text before each '/' is theirs. debug.traceback starts at the same
		// level and still lists such a function, marked '(tail call)', where Lua writes '(...tail calls...)': the
		// lines with a 't' behind the '/'; without them the text is Lua's. After a plain call, through pcall, in a
		// coroutine, from a metamethod, after five tail calls, without one, through a function of another chunk, and
		// from level 2.
		[EveryLuaVersion]
		[Test]
		public void GetInfoPassesOverAFunctionThatEndedInATailCall_TracebackMarksIt()
		{
			string got = Run(@"local function lvl(from)
  local t = {}
  for i = 1, 6 do
    local d = debug.getinfo(i, 'Slt')
    if not d or d.what == 'main' then break end
    t[#t + 1] = d.what .. d.currentline .. (d.istailcall and 't' or '')
  end
  local tb = debug.traceback('', from or 1):gsub('\n[^\n]*in main chunk.*', ''):gsub('\n\t%[C%][^\n]*', '')
  tb = tb:gsub('\n\t%(...tail calls...%)', ''):gsub('[^\n]*:(%d+): in [^\n(]*', '%1'):gsub('%(tail call%)', 't')
  return table.concat(t, ' ') .. ' /' .. tb:gsub('%s+', ' '):gsub('stack traceback: ', '')
end
local function t1() return lvl() end
local function t2()
  return t1() end
local function t3()
  local r = t2() return r end
local out = { t3() }
out[#out + 1] = select(2, pcall(function() return lvl() end))
out[#out + 1] = coroutine.wrap(function() local function inner() return lvl() end
  local r = inner() coroutine.yield(r) end)()
out[#out + 1] = setmetatable({}, { __index = function(t, k) return lvl() end }).x
local function deep(n) if n == 0 then return lvl() end return deep(n - 1) end
out[#out + 1] = deep(5)
local function plain() local r = lvl() return r end
out[#out + 1] = plain()
-- a function of another chunk between them, and a traceback that starts at level 2
local other = load('local f = ... return function(...)\n return f(...) end', '=o')(lvl)
local function viaOther()
  local r = other() return r end
out[#out + 1] = viaOther()
local function from2() local r = other(2) return r end
out[#out + 1] = from2()
return table.concat(out, ' | ')", true);

			Assert.AreEqual("Lua4t Lua16 / 8 12t 14t 16 | Lua4t C-1 / 8 18t | Lua4t Lua20 / 8 19t 20 | Lua4t / 8 21t"
				+ " | Lua4t / 8 22t 22t 22t 22t 22t 22t | Lua4 Lua24 / 8 24 | Lua4t Lua29 / 8 2t 29 | Lua4t Lua31 / 31", got);
			Assert.AreEqual("Lua4t Lua16 / 8 16 | Lua4t C-1 / 8 | Lua4t Lua20 / 8 20 | Lua4t / 8 | Lua4t / 8 | Lua4 Lua24 / 8 24"
				+ " | Lua4t Lua29 / 8 29 | Lua4t Lua31 / 31", System.Text.RegularExpressions.Regex.Replace(got, " [0-9]+t", ""));
		}

		// The memory for the registers of a function runs out before its first instruction: the error is in that function. It named the next
		// function of the chunk, one that nobody calls.
		[EveryLuaVersion]
		[Test]
		public void Error_AtTheStartOfAFunctionNamesThatFunction()
		{
			int starts = 0;

			for (int room = 400; room < 1400; room += 20)
			{
				Script s = new Script();
				s.Globals["call"] = DynValue.NewCallback((c, a) => c.GetScript().Call(a[0], a[1]));
				DynValue f = s.DoString("local f\nf = function(n)\n local a, b, c, d, e = n, n, n, n, n\n if n == 0 then return 0 end\n"
					+ " return call(f, n - 1) + 1\nend\nlocal function other()\n return 'never called'\nend\nreturn f, other", null, "t").Tuple[0];
				s.MemoryLimit = s.MeasureMemory() + room * 64;
				string message = Assert.Throws<ScriptRuntimeException>(() => s.Call(f, 150)).DecoratedMessage;

				StringAssert.EndsWith("not enough memory", message);
				Assert.IsTrue(message.StartsWith("t:(2,") || message.StartsWith("t:(3,") || message.StartsWith("t:(5,"), message);
				starts += message.StartsWith("t:(5,") ? 0 : 1;
			}

			Assert.Greater(starts, 5);
		}

		// Lua writes the address of a table, a function, a coroutine and a file as "0x" and hexadecimal digits. Tests of
		// libraries look for exactly that ("table: 0x%x+" in the specs of luassert 1.9.0); here the digits came alone.
		[EveryLuaVersion]
		[Test]
		public void ToString_WritesAnAddressAsLuaDoes()
		{
			LikeLua("true | true | true", @"
				local function shaped(v, kind) return tostring(v):match('^' .. kind .. '0x%x+$') ~= nil end
				return shaped({}, 'table: '), shaped(print, 'function: '), shaped(coroutine.create(print), 'thread: ')");
		}
	}
}
