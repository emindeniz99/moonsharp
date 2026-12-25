using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Runtime errors name the variable they blame with the text of Lua 5.2.4 (ldebug.c, luaG_typeerror). The
	/// expected messages are the output of lua 5.2.4; Lua52Differential/cases/varnames.lua holds more cases.
	/// </summary>
	[TestFixture]
	public class VariableNameTests
	{
		static readonly string[,] Cases =
		{
			// calls
			{ "foo()", "attempt to call global 'foo' (a nil value)" },
			{ "foo(1, {1, 2}, function() return 1 end, ...)", "attempt to call global 'foo' (a nil value)" },
			{ "return (function(_ENV) foo() end)({})", "attempt to call global 'foo' (a nil value)" },
			{ "local x x()", "attempt to call local 'x' (a nil value)" },
			{ "local x (x)()", "attempt to call local 'x' (a nil value)" },
			{ "local u local function f() return function() u() end end f()()", "attempt to call upvalue 'u' (a nil value)" },
			{ "local t = {a = {}} t.a.x()", "attempt to call field 'x' (a nil value)" },
			{ "local t = {} t['x y']()", "attempt to call field 'x y' (a nil value)" },
			{ "local t, k = {}, 'x' t[k]()", "attempt to call field '?' (a nil value)" },
			{ "local t = {} t[print]()", "attempt to call field '?' (a nil value)" },
			{ "local t = {} t[('x')]()", "attempt to call field 'x' (a nil value)" },
			{ "local t = {} t['{0}']()", "attempt to call field '{0}' (a nil value)" },
			{ "local t = {} t:x(1, t.y, function() return 1 end)", "attempt to call method 'x' (a nil value)" },
			{ "('s'):x()", "attempt to call method 'x' (a nil value)" },
			{ "('x')()", "attempt to call constant 'x' (a string value)" },
			{ "local t = {x = true} return t.x()", "attempt to call field 'x' (a boolean value)" },

			// index and assignment
			{ "return foo.x", "attempt to index global 'foo' (a nil value)" },
			{ "foo.x = 1", "attempt to index global 'foo' (a nil value)" },
			{ "local a, k = nil, 'x' a[k] = 1", "attempt to index local 'a' (a nil value)" },
			{ "local u return (function() return u.x end)()", "attempt to index upvalue 'u' (a nil value)" },
			{ "local t = {a = {b = {}}} return t.a.b.c.d", "attempt to index field 'c' (a nil value)" },
			{ "local t = {} return t[1].b", "attempt to index field '?' (a nil value)" },
			{ "local t = {} t.a:foo()", "attempt to index field 'a' (a nil value)" },
			{ "local t, u = {} t.x, u.y = 1, 2", "attempt to index local 'u' (a nil value)" },
			{ "local t, a = {} t.x.y, a = 1, 2", "attempt to index field 'x' (a nil value)" },
			{ "foo = {} function foo.bar.baz() end", "attempt to index field 'bar' (a nil value)" },
			{ "_ENV = nil return x", "attempt to index upvalue '_ENV' (a nil value)" },
			{ "local _ENV = nil return x", "attempt to index local '_ENV' (a nil value)" },

			// arithmetic, on operand pairs that fuse into one instruction and on others
			{ "local a return a + 1", "attempt to perform arithmetic on local 'a' (a nil value)" },
			{ "local a return 1 + a", "attempt to perform arithmetic on local 'a' (a nil value)" },
			{ "local a, b = 1 return a + b", "attempt to perform arithmetic on local 'b' (a nil value)" },
			{ "local a, b return a + b", "attempt to perform arithmetic on local 'a' (a nil value)" },
			{ "local a a = a + 1", "attempt to perform arithmetic on local 'a' (a nil value)" },
			{ "local s, t = 'abc', {} return s + t", "attempt to perform arithmetic on local 's' (a string value)" },
			{ "local t = {} return 1 - t.x", "attempt to perform arithmetic on field 'x' (a nil value)" },
			{ "return foo * 2", "attempt to perform arithmetic on global 'foo' (a nil value)" },
			{ "local a, b, x = true, 1 return x + (a and b)", "attempt to perform arithmetic on local 'x' (a nil value)" },
			{ "local t = {} return -t.x", "attempt to perform arithmetic on field 'x' (a nil value)" },
			{ "return -'abc'", "attempt to perform arithmetic on constant 'abc' (a string value)" },

			// concatenation and length
			{ "local a = {} return 'x' .. a .. 'y'", "attempt to concatenate local 'a' (a table value)" },
			{ "local t = {} return t.y .. 1", "attempt to concatenate field 'y' (a nil value)" },
			{ "return #foo", "attempt to get length of global 'foo' (a nil value)" },

			// values without a name
			{ "return (foo or bar)()", "attempt to call a nil value" },
			{ "local a = 1 return (a and foo).x", "attempt to index a nil value" },
			{ "local q, t = 1, {} (q and (q and t).x)()", "attempt to call a nil value" },
			{ "local function f() end return f() + 1", "attempt to perform arithmetic on a nil value" },
			{ "(function(...) (...)() end)()", "attempt to call a nil value" },
			{ "return 'abc' + 1", "attempt to perform arithmetic on a string value" },
			{ "return setmetatable({}, {__index = 5}).x", "attempt to index a number value" },
			{ "local x return select(2, pcall(x))", null },
			{ "local a, b return a < b", "attempt to compare two nil values" },
		};

		static string MessageOf(Script script, DynValue chunk)
		{
			try
			{
				DynValue result = script.Call(chunk);
				return result.Type == DataType.String ? null : "no error";
			}
			catch (ScriptRuntimeException ex)
			{
				return ex.Message;
			}
		}

		[Lua52]
		[Test]
		public void VariableNames_AsInLua524()
		{
			for (int k = 0; k < Cases.GetLength(0); k++)
			{
				Script script = new Script();
				Assert.AreEqual(Cases[k, 1], MessageOf(script, script.LoadString(Cases[k, 0])), Cases[k, 0]);
			}
		}

		// Dumps keep the symbols, with and without source locations.
		// The iterator of a generic loop has no name in 5.2. Register code said "global 'print'": the value that the same
		// register had held before. Lua 5.2.4 names nothing either.
		[Lua52]
		[Test]
		public void VariableNames_AnIteratorHasNone()
		{
			foreach (string code in new[] { "for k in nil do end", "G = {a = nil, b = {c = print}} for k in nil do end", "local t = {f = {}} for k in t.f.x do end" })
			{
				Script script = new Script();
				Assert.AreEqual("attempt to call a nil value near 'for..in'", MessageOf(script, script.LoadString(code)), code);
			}
		}

		// Register code names an operand by its register, as Lua does, so the code of the other operand does not
		// matter. Stack code walks back over the instructions and gives up at a comparison or a jump: it has no name
		// here. The messages are the output of lua 5.2.4.
		[Lua52]
		[Test]
		public void VariableNames_BesideAComparison_FromRegisterCode()
		{
			string[,] cases =
			{
				{ "local t, x; t[1] = (x == nil)", "attempt to index local 't' (a nil value)" },
				{ "local a, c; return a + ((c == nil) and 1 or 2)", "attempt to perform arithmetic on local 'a' (a nil value)" },
				{ "local u; local function f() u.k[1] = not (u == 1) end f()", "attempt to index upvalue 'u' (a nil value)" },
				{ "local a, b = {}; a.x.y = (b ~= 1)", "attempt to index field 'x' (a nil value)" },
				{ "g1 = nil; return g1 .. ((g1 == nil) and 'a' or 'b')", "attempt to concatenate global 'g1' (a nil value)" },
				{ "local s = {}; return #s.n + ((s == nil) and 1 or 2)", "attempt to get length of field 'n' (a nil value)" },
				{ "local n, a, b; n[1], a, b = 1, 2, 3, tostring(1)", "attempt to index local 'n' (a nil value)" }, // a call without a result
				{ "local a, n; n[1], a = 1, tostring(1)", "attempt to index local 'n' (a nil value)" }, // one with its result below
			};

			if (!Script.DefaultOptions.RegisterVm)
				return;

			for (int k = 0; k < cases.GetLength(0); k++)
			{
				Script script = new Script();
				Assert.AreEqual(cases[k, 1], MessageOf(script, script.LoadString(cases[k, 0])), cases[k, 0]);
			}
		}

		[Lua52]
		[Test]
		public void VariableNames_FromBytecode()
		{
			for (int k = 0; k < Cases.GetLength(0); k++)
			{
				foreach (bool locations in new[] { true, false })
				{
					Script script = new Script();

					using (MemoryStream ms = new MemoryStream())
					{
						script.Dump(script.LoadString(Cases[k, 0]), ms, locations);
						ms.Seek(0, SeekOrigin.Begin);

						// Loaded after other code, so that no address equals the one in the dump.
						script = new Script();
						script.DoString("return 1");
						Assert.AreEqual(Cases[k, 1], MessageOf(script, script.LoadStream(ms)), Cases[k, 0]);
					}
				}
			}
		}

		// The field accesses run with a warm inline cache before the value they read goes away.
		[Lua52]
		[Test]
		public void VariableNames_AfterCachedAccesses()
		{
			DynValue r = Script.RunString(@"
				local t = { a = { b = 1, f = function() return 1 end } }
				local function get() return t.a.b end
				local function call() return t.a.f() end
				local function method() return t:m() end
				function t:m() return 1 end
				for i = 1, 10 do get() call() method() end
				t.a.f = nil
				t.m = nil
				local function message(f) return (select(2, pcall(f)):gsub('^.-: ', '')) end
				local s = message(call) .. '|' .. message(method)
				t.a = nil
				return s .. '|' .. message(get)");

			Assert.AreEqual("attempt to call field 'f' (a nil value)|attempt to call method 'm' (a nil value)|attempt to index field 'a' (a nil value)", r.String);
		}

		// Past the tail call threshold a tail call replaces the caller's frame, which a call that fails must not lose.
		[Lua52]
		[Test]
		public void VariableNames_PastTheTailCallThreshold()
		{
			Script script = new Script();
			script.Options.TailCallOptimizationThreshold = 1;

			DynValue r = script.DoString(@"
				local t = {}
				local function f() return t.x() end
				local function g() local r = f() return r end
				return select(2, pcall(g))");

			Assert.AreEqual("chunk_1:(3,23-35): attempt to call field 'x' (a nil value)", r.String);
		}

		[Lua52]
		[Test]
		public void VariableNames_InsideACoroutine()
		{
			DynValue r = Script.RunString(@"
				local x
				local ok, e = coroutine.resume(coroutine.create(function(a) return a.b.c end), {})
				return (e:gsub('^.-: ', ''))");

			Assert.AreEqual("attempt to index field 'b' (a nil value)", r.String);
		}

		// A call of what a call returned takes its first value.
		[Test]
		public void CallOfACallResult_TakesTheFirstValue()
		{
			DynValue r = Script.RunString(@"
				local function two() return function(x, y) return x + y end, 'second' end
				local function none() end
				local function message(f) return (select(2, pcall(f)):gsub('^.-: ', '')) end
				return two()(1, 2) .. '|' .. message(function() none()() end)");

			Assert.AreEqual("3|attempt to call a nil value", r.String);
		}
	}
}
