using System;
using System.IO;
using MoonSharp.Interpreter.CoreLib;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// error with any value (docs/research/lua52-conformance.md, entry 7) and the rest of xpcall (entry 11). The
	/// scripts of the RunsAs tests were run on Lua 5.2.4 built from lua.org's source; their expected values are its
	/// output, with positions written MoonSharp's way.
	/// </summary>
	[TestFixture]
	public class ErrorObjectTests
	{
		// Shows the values it gets with their types: "false" and "nil" the values differ from the strings.
		const string Show = @"
			local function show(...)
				local r = {}
				for i = 1, select('#', ...) do
					local v = (select(i, ...))
					r[i] = type(v) == 'string' and '""' .. v .. '""' or type(v) == 'table' and 'table' or tostring(v)
				end
				return table.concat(r, ' ')
			end
			local t = {}
			local function raise(v) return function() error(v) end end
			";

		static Script NewScript()
		{
			var s = new Script(CoreModules.Preset_Complete);

			// The library's functions under names the VM's fast paths do not know.
			s.Globals["lib_pcall"] = DynValue.NewCallback(ErrorHandlingModule.pcall, "pcall");
			s.Globals["lib_xpcall"] = DynValue.NewCallback(ErrorHandlingModule.xpcall, "xpcall");
			return s;
		}

		/// <summary>Runs the script from source and from dumped bytecode, with the VM's and the library's pcall.</summary>
		static void RunsAs(string expected, string code)
		{
			foreach (string prefix in new[] { "", "local pcall, xpcall = lib_pcall, lib_xpcall " })
			{
				Script s = NewScript();
				DynValue chunk = s.LoadString(prefix + Show + code, null, "chunk");
				Assert.AreEqual(expected, s.Call(chunk).String, prefix + "from source");

				using (var ms = new MemoryStream())
				{
					s.Dump(chunk, ms);
					ms.Seek(0, SeekOrigin.Begin);
					Script loaded = NewScript();
					Assert.AreEqual(expected, loaded.Call(loaded.LoadStream(ms, null, "chunk")).String, prefix + "from bytecode");
				}
			}
		}

		[Test]
		public void Pcall_ReturnsTheErrorObject()
		{
			RunsAs("true true true true true", @"
				local _, a = pcall(raise(t))
				local _, b = pcall(error, t)
				local _, c = pcall(pcall, raise(t))
				local _, d, e = pcall(pcall, error, t)
				return show(rawequal(a, t), rawequal(b, t), c == false, d == false, rawequal(e, t))");
		}

		[Lua52]
		[Test]
		public void Pcall_ReturnsNilFalseAndFunctions()
		{
			RunsAs("false nil|false nil|false nil|false false|false false|true|true", @"
				local _, f = pcall(raise(print))
				local _, g = pcall(error, print)
				return show(pcall(raise(nil))) .. '|' .. show(pcall(error)) .. '|' .. show(pcall(function() error() end)) .. '|' ..
					show(pcall(raise(false))) .. '|' .. show(pcall(error, false)) .. '|' .. show(f == print) .. '|' .. show(g == print)");
		}

		// luaB_error adds the position to what lua_isstring accepts, numbers included, when the level is above 0:
		// the number becomes a string. At level 0 it stays a number.
		[Lua52]
		[Test]
		public void Error_WithANumber()
		{
			RunsAs("false \"42\"|false 42|false 42|true", @"
				local _, m = pcall(raise(42))
				return show(pcall(error, 42)) .. '|' .. show(pcall(error, 42, 0)) .. '|' .. show(pcall(function() error(42, 0) end)) .. '|' ..
					show(type(m) == 'string' and m:find('^chunk:.*: 42$') ~= nil)");
		}

		[Test]
		public void Error_LevelIsIgnoredForObjects()
		{
			RunsAs("true true", @"
				local _, a = pcall(function() error(t, 0) end)
				local _, b = pcall(function() error(t, 2) end)
				return show(a == t, b == t)");
		}

		[Test]
		public void Error_RethrowKeepsTheObject()
		{
			RunsAs("true true", @"
				local _, a = pcall(function() local _, e = pcall(raise(t)) error(e) end)
				local _, b = pcall(function() local _, e = pcall(error, t) error(e, 0) end)
				return show(a == t, b == t)");
		}

		[Lua52]
		[Test]
		public void Xpcall_HandlerGetsAndGivesAnyValue()
		{
			RunsAs("true true true|true true true|false nil|false nil|false 1|false table|false \"nil\"", @"
				local seen
				local function h(m) seen = m return m end
				local ok1, a = xpcall(raise(t), h)
				local seen1 = seen
				seen = nil
				local ok2, b = xpcall(error, h, t)
				return show(not ok1, a == t, seen1 == t) .. '|' .. show(not ok2, b == t, seen == t) .. '|' ..
					show(xpcall(raise('x'), function() end)) .. '|' .. show(xpcall(raise('x'), function() return nil end)) .. '|' ..
					show(xpcall(raise('x'), function() return 1, 2 end)) .. '|' .. show(xpcall(raise('x'), function() return {} end)) .. '|' ..
					show(xpcall(raise(nil), type))");
		}

		// tostring as the handler hands back a tail call to __tostring; the VM must finish it.
		[Test]
		public void Xpcall_LibraryFunctionsAsHandlers()
		{
			RunsAs("false \"T\"|false \"T\"|true", @"
				local o = setmetatable({}, { __tostring = function() return 'T' end })
				local _, m = xpcall(raise(t), debug.traceback)
				return show(xpcall(raise(o), tostring)) .. '|' .. show(xpcall(error, tostring, o)) .. '|' .. show(m == t)");
		}

		// The inner handler's result is what its xpcall returns; an error that passes no xpcall on its way out
		// is not touched.
		[Test]
		public void Xpcall_Nested()
		{
			RunsAs("false \"outer\" true", @"
				local got
				local ok, m = xpcall(function()
					local _, e = xpcall(raise(t), function(m) return { m } end)
					error(e)
				end, function(m) got = m return 'outer' end)
				return show(ok, m, got[1] == t)");
		}

		[Test]
		public void Xpcall_TakesAnyHandler()
		{
			RunsAs("false \"error in error handling\"|false \"error in error handling\"|true 1|false \"error in error handling\"", @"
				return show(xpcall(raise('x'), 5)) .. '|' .. show(xpcall(error, 'h', 'x')) .. '|' .. show(xpcall(function() return 1 end, {})) .. '|' ..
					show(xpcall(raise('x'), setmetatable({}, { __call = function() return 'called' end })))");
		}

		// lua5.2 finds the function's name in package.loaded and says '_G.xpcall'; MoonSharp has no such search.
		[Test]
		public void Xpcall_WithoutAHandlerArgument()
		{
			RunsAs("false \"bad argument #2 to 'xpcall' (value expected)\"|false \"bad argument #2 to 'xpcall' (value expected)\"",
				"return show(pcall(xpcall)) .. '|' .. show(pcall(xpcall, print))");
		}

		[Test]
		public void Xpcall_OfANonFunctionCallsTheHandler()
		{
			RunsAs("false \"h:attempt to call a nil value\"", "return show(xpcall(nil, function(m) return 'h:' .. m end))");
		}

		[Lua52]
		[Test]
		public void Coroutines_PassTheErrorObjectOn()
		{
			RunsAs("true true dead|false nil|true|true|true", @"
				local co = coroutine.create(function() coroutine.yield() error(t) end)
				coroutine.resume(co)
				local ok, a = coroutine.resume(co)
				local w = coroutine.wrap(raise(t))
				local _, b = pcall(w)
				local w2 = coroutine.wrap(raise(t))
				local _, c = pcall(function() return w2() end)
				local w3 = coroutine.wrap(function() coroutine.wrap(raise(t))() end)
				local _, d = pcall(w3)
				return show(not ok, a == t) .. ' ' .. coroutine.status(co) .. '|' .. show(coroutine.resume(coroutine.create(error), nil)) .. '|' ..
					show(b == t) .. '|' .. show(c == t) .. '|' .. show(d == t)");
		}

		[Test]
		public void CallbacksOfLibraryFunctionsPassTheErrorObjectOn()
		{
			RunsAs("true true true true", @"
				local _, a = pcall(string.gsub, 'a', 'a', raise(t))
				local _, b = pcall(table.sort, { 2, 1 }, raise(t))
				local _, c = load(raise(t))
				local _, d = pcall(function() return setmetatable({}, { __index = raise(t) }).x end)
				return show(a == t, b == t, c == t, d == t)");
		}

		static ScriptRuntimeException Fails(Script s, string code)
		{
			return Assert.Throws<ScriptRuntimeException>(() => s.DoString(code, null, "chunk"));
		}

		[Lua52]
		[Test]
		public void Host_ReadsTheErrorValue()
		{
			Script s = NewScript();

			var ex = Fails(s, "\nerr = { code = 7 }\nerror(err)");
			Assert.AreSame(s.Globals.Get("err").Table, ex.ErrorValue.Table);
			Assert.AreEqual("(error object is a table value)", ex.Message);
			Assert.AreEqual("(error object is a table value)", ex.DecoratedMessage);
			Assert.AreEqual(3, ex.CallStack[0].Location.FromLine);

			ex = Fails(s, "error()");
			Assert.AreEqual(DataType.Nil, ex.ErrorValue.Type);
			Assert.AreEqual("(error object is a nil value)", ex.Message);

			ex = Fails(s, "error(42, 0)");
			Assert.AreEqual(42, ex.ErrorValue.Number);
			Assert.AreEqual("42", ex.Message);

			// The string pcall would return.
			ex = Fails(s, "error('boom')");
			Assert.AreEqual("boom", ex.Message);
			Assert.AreEqual(ex.DecoratedMessage, ex.ErrorValue.String);
			StringAssert.StartsWith("chunk:(1,", ex.ErrorValue.String);
		}

		[Test]
		public void Host_MessageIsWhatToStringGives()
		{
			Script s = NewScript();
			s.DoString(@"
				calls = 0
				function object(f) return setmetatable({}, { __tostring = function(self) calls = calls + 1 return f(self) end }) end");

			var ex = Fails(s, "error(object(function() return 'custom' end))");
			Assert.AreEqual("custom", ex.Message);
			Assert.AreEqual("custom", ex.DecoratedMessage);
			Assert.AreEqual(DataType.Table, ex.ErrorValue.Type);
			Assert.AreEqual(1, s.Globals.Get("calls").Number);

			// lua.c shows a number too; other results do not describe the error.
			Assert.AreEqual("5", Fails(s, "error(object(function() return 5 end))").Message);
			Assert.AreEqual("(error object is a table value)", Fails(s, "error(object(function() end))").Message);

			ex = Fails(s, "error(object(function() error('in') end))");
			Assert.AreEqual("error in error handling", ex.Message);
			Assert.AreEqual(DataType.Table, ex.ErrorValue.Type);

			// A coroutine the host resumes.
			DynValue co = s.CreateCoroutine(s.DoString("return function() error(object(function() return 'co' end)) end"));
			Assert.AreEqual("co", Assert.Throws<ScriptRuntimeException>(() => co.Coroutine.Resume()).Message);

			// The Script still works.
			Assert.AreEqual(3, s.DoString("return 1 + 2").Number);
		}

		// Lua runs no __tostring for an error that pcall catches, not even when the error crosses C# code.
		[Test]
		public void ToStringDoesNotRunForACaughtError()
		{
			Assert.AreEqual(0, NewScript().DoString(@"
				local calls = 0
				local o = setmetatable({}, { __tostring = function() calls = calls + 1 return 'x' end })
				pcall(error, o)
				pcall(function() error(o) end)
				pcall(string.gsub, 'a', 'a', function() error(o) end)
				coroutine.resume(coroutine.create(function() error(o) end))
				xpcall(function() error(o) end, function(m) return m end)
				return calls").Number);
		}

		[Test]
		public void Host_CallbackSeesAndPassesOnTheErrorValue()
		{
			Script s = NewScript();
			DynValue seen = null;

			s.Globals["guard"] = DynValue.NewCallback((ctx, args) =>
			{
				try
				{
					return ctx.Call(args[0]);
				}
				catch (ScriptRuntimeException ex)
				{
					seen = ex.ErrorValue;
					throw new ScriptRuntimeException(ex);
				}
			});

			DynValue result = s.DoString("local t = {} local _, e = pcall(guard, function() error(t) end) return { t = t, same = rawequal(e, t) }");
			Assert.IsTrue(result.Table.Get("same").Boolean);
			Assert.AreSame(result.Table.Get("t").Table, seen.Table);
		}

		[Test]
		public void Host_CallsTheLibraryFunctionsDirectly()
		{
			Script s = NewScript();
			DynValue t = DynValue.NewTable(s);

			DynValue r = s.Call(s.Globals.Get("pcall"), s.Globals.Get("error"), t);
			Assert.AreSame(t.Table, r.Tuple[1].Table);

			Assert.AreSame(t.Table, Assert.Throws<ScriptRuntimeException>(() => s.Call(s.Globals.Get("error"), t)).ErrorValue.Table);
		}

		// A __tostring that never returns is stopped by the host's interrupt handler like any other code.
		[Test]
		public void Host_InterruptsAnEndlessToString()
		{
			Script s = NewScript();
			s.Options.InterruptHandler = executed => executed > 100000;
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("error(setmetatable({}, { __tostring = function() while true do end end }))"));
		}
	}
}
