using System;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// The table of docs/safe-scripts.md, one test for each attack. A script that tries to hang or fill its host ends
	/// with the error that the table names, and that Script and another one work afterwards.
	/// </summary>
	[TestFixture]
	[EveryLuaVersion]
	public class HostileScriptTests
	{
		const long Limit = 4 * 1024 * 1024;

		// The settings of docs/safe-scripts.md. The time limit there reads the clock each time the handler is called;
		// this one counts the calls, so that a slow machine gives the same result.
		static Script Safe(long memoryLimit = Limit)
		{
			Script s = new Script(CoreModules.Preset_SoftSandbox | CoreModules.LoadMethods);
			int calls = 0;
			s.Options.BinaryChunks = BinaryChunks.Refused;
			s.Options.InterruptHandler = n => ++calls % 500 == 0;
			s.MakeLibrariesReadOnly();
			s.MemoryLimit = memoryLimit;
			return s;
		}

		static void AssertWorks(Script s, string code)
		{
			s.Globals["held"] = DynValue.Nil;
			Assert.AreEqual("3 a", s.DoString("return string.format('%d %s', 1 + 2, 'a')").String, code);
			Assert.AreEqual(1, new Script().DoString("return 1").Number, code);
		}

		// The script sees an error that pcall catches, the host the same one as a ScriptRuntimeException.
		static void AssertFails(string message, string code, long memoryLimit = Limit)
		{
			Script s = Safe(memoryLimit);
			DynValue r = s.DoString("return pcall(function() " + code + " end)");
			Assert.IsFalse(r.Tuple[0].Boolean, code + " did not fail");
			StringAssert.EndsWith(message, r.Tuple[1].String, code);
			AssertWorks(s, code);

			s = Safe(memoryLimit);
			ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => s.DoString(code), code);
			Assert.AreEqual(message, ex.Message, code);
			AssertWorks(s, code);
		}

		// The script sees nothing, also inside pcall; the host sees a ScriptInterruptedException.
		static void AssertInterrupted(string code, long memoryLimit = Limit)
		{
			Script s = Safe(memoryLimit);
			s.Globals["reached"] = false;
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("pcall(function() " + code + " end) reached = true"), code);
			Assert.IsFalse(s.Globals.Get("reached").Boolean, code);
			AssertWorks(s, code);
		}

		[Test]
		public void Hostile_EndlessLoop()
		{
			AssertInterrupted("while true do end");
			AssertInterrupted("for i = 1, math.huge do end");
			AssertInterrupted("::again:: goto again");
			AssertInterrupted("for w in ('x'):rep(10):gmatch('') do for w in function() return 1 end do end end");
		}

		[Test]
		public void Hostile_EndlessRecursion()
		{
			AssertFails("stack overflow", "local function f() return 1 + f() end f()", 0);
			AssertFails("not enough memory", "local function f() return 1 + f() end f()");
			// A tail call takes a frame until there are 65,536 of them.
			AssertInterrupted("local function f() return f() end f()", 0);
			AssertFails("not enough memory", "local function f() return f() end f()");

			// Through C# code, which has a stack of its own.
			AssertFails("C stack overflow", "local function f(s) return (s:gsub('.', f)) end f('x')");
			AssertFails("C stack overflow", "local function f() table.sort({ 1, 2 }, f) end f()");
		}

		[Test]
		public void Hostile_GrowingTable()
		{
			AssertFails("not enough memory", "held = {} while true do held[#held + 1] = {} end");
			AssertFails("not enough memory", "held = {} for i = 1, math.huge do held[i + 0.5] = i end");
			AssertFails("not enough memory", "local t while true do t = { t } end");
		}

		[Test]
		public void Hostile_GrowingString()
		{
			AssertFails("not enough memory", "local s = 'x' while true do s = s .. s end");
			AssertFails("not enough memory", "local t, s = {}, ('x'):rep(1e5) for i = 1, 1000 do t[i] = s end return table.concat(t)");
			AssertFails("not enough memory", "local s = ('x'):rep(1e4) return (s:gsub('x', s))");
			AssertFails("not enough memory", "local t = { 1 } for i = 1, 60 do t = { t, t } end return json.serialize(t)");
		}

		[Test]
		public void Hostile_StringRep()
		{
			AssertFails("not enough memory", "return ('x'):rep(1e8)");
			AssertFails("not enough memory", "return ('x'):rep(1e6, ('y'):rep(1000))");
			AssertInterrupted("while true do local s = ('x'):rep(1e6) end");
		}

		[Test]
		public void Hostile_DeepNesting()
		{
			// load returns the error of the compiler, as it does for every other one.
			Script s = Safe();
			DynValue r = s.DoString("return load('return ' .. ('('):rep(1e5) .. '1' .. (')'):rep(1e5))");
			Assert.IsTrue(r.Tuple[0].IsNil());
			StringAssert.Contains("chunk has too many syntax levels", r.Tuple[1].String);
			Assert.Throws<SyntaxErrorException>(() => s.DoString("return " + new string('{', 100000)));
			AssertWorks(s, "nested source");

			AssertFails("json nesting exceeds 200 levels", "local t = {} for i = 1, 1000 do t = { t } end return json.serialize(t)");
			s = Safe();
			r = s.DoString("return pcall(json.parse, ('[ '):rep(1e5))");
			StringAssert.Contains("json nesting exceeds 200 levels", r.Tuple[1].String);
			AssertWorks(s, "nested JSON");
		}

		[Test]
		public void Hostile_PatternBacktracking()
		{
			AssertInterrupted("return ('a'):rep(40):find(('a?'):rep(40) .. ('a'):rep(40) .. 'b')");
			AssertInterrupted("return ('a'):rep(3000):find(('.-'):rep(5) .. 'b')");
			AssertInterrupted("return ('a'):rep(3000):gsub(('a*'):rep(5) .. 'b', '')");
		}

		[Test]
		public void Hostile_CoroutineFlood()
		{
			AssertFails("not enough memory", "held = {} while true do held[#held + 1] = coroutine.create(function() end) end");
			AssertFails("not enough memory", "held = {} while true do local co = coroutine.wrap(coroutine.yield) co() held[#held + 1] = co end");
			AssertInterrupted("while true do coroutine.wrap(coroutine.yield)() end");
			AssertFails("C stack overflow", "local function f() return coroutine.wrap(f)() end f()");
		}

		[Test]
		public void Hostile_CatchingTheLimitError()
		{
			AssertInterrupted("held = {} local function f() held[#held + 1] = {} end while true do pcall(f) end");
			AssertInterrupted("while true do pcall(string.rep, 'x', 1e8) end");
			AssertInterrupted("while true do pcall(function() while true do end end) end");
			AssertInterrupted("local function f() return xpcall(f, f) end while true do f() end");
			AssertInterrupted("while true do coroutine.resume(coroutine.create(function() while true do end end)) end");
		}

		[Test]
		public void Hostile_OverwritingLibraryFunctions()
		{
			foreach (string code in new[] {
				"string.format = nil", "rawset(string, 'format', print)", "getmetatable('').__index = {}", "table.insert(math, 1)", "setmetatable(string, {})",
				"load('string.format = nil')()", "_G.string.format = nil" })
				AssertFails("attempt to modify a read-only table", code);
		}

		[Test]
		public void Hostile_OverwritingGlobals()
		{
			// Each chunk with globals of its own, as docs/hosting.md, "Read-only libraries", shows.
			Script s = Safe();
			s.Globals.ReadOnly = true;
			Assert.AreEqual(1, s.DoString("print = 1 string = nil return print", OwnGlobals(s)).Number);
			Assert.AreEqual("function", s.DoString("return type(print)", OwnGlobals(s)).String);
			Assert.AreEqual("1", s.DoString("return string.format('%d', 1)", OwnGlobals(s)).String);
		}

		static Table OwnGlobals(Script s)
		{
			Table meta = new Table(s);
			meta["__index"] = s.Globals;
			Table globals = new Table(s) { MetaTable = meta };
			globals["_G"] = globals;
			return globals;
		}

		[Test]
		public void Hostile_FilesAndProcesses()
		{
			Script s = new Script(CoreModules.Preset_SoftSandbox);

			foreach (string name in new[] { "io", "debug", "require", "dofile", "loadfile", "load", "loadstring",
				"os.execute", "os.remove", "os.rename", "os.tmpname", "os.getenv", "os.exit" })
				Assert.IsTrue(s.DoString("return " + name).IsNil(), name);
		}

		[Test]
		public void Hostile_LongLoad()
		{
			AssertFails("not enough memory", "return load(('x = 1 '):rep(3e5))");
			AssertFails("not enough memory", "local s = ('x'):rep(1000) return load(function() return s end)");

			// Many short ones. A Script keeps the code of every chunk, so this one is lost; the host has to make a new one.
			Script s = Safe();
			for (int i = 0; i < 2; i++)
				Assert.AreEqual("not enough memory", Assert.Throws<ScriptRuntimeException>(() => s.DoString("while true do load('return 1') end")).Message);

			// A dump is not checked, so it is refused.
			Assert.IsTrue(Safe().DoString("return (load(string.dump(function() end)))").IsNil());
		}

		[Test]
		public void Hostile_MetamethodLoops()
		{
			AssertFails("C stack overflow", "local t = setmetatable({}, { __index = function(t, k) return t[k] end }) return t.x");
			AssertFails("C stack overflow", "local t = setmetatable({}, { __newindex = function(t, k, v) t[k] = v end }) t.x = 1");
			AssertFails("C stack overflow", "local t = setmetatable({}, { __eq = function(a, b) return a == b end }) return t == setmetatable({}, getmetatable(t))");
			AssertFails("C stack overflow", "return tostring(setmetatable({}, { __tostring = tostring }))");
			AssertFails("C stack overflow", "local t = setmetatable({}, { __len = function(t) return #t end }) return #t");
			AssertFails("C stack overflow", "local t = setmetatable({}, { __concat = function(a, b) return a .. b end }) return t .. 'x'");
			AssertFails("not enough memory", "local t = setmetatable({}, {}) getmetatable(t).__call = function(f) return f() end t()");
			AssertInterrupted("return setmetatable({}, { __index = function() while true do end end }).x");
			// A table that is its own __index and __newindex.
			AssertFails("loop in gettable", "local t = {} setmetatable(t, t).__index = t return t.x");
			AssertFails("loop in settable", "local t = {} t.__newindex = t setmetatable(t, t).x = 1");
		}
	}
}
