using System;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// A Lua function is an address in the code of its script. One that reaches another script (as the result of
	/// a C# function, here) must be refused there with a script error wherever it would be started.
	/// </summary>
	[TestFixture]
	class ForeignFunctionTests
	{
		static Script Other(out Script owner)
		{
			owner = new Script(CoreModules.Preset_Complete);
			owner.DoString(@"
				function f(...) return 'ran in the owner' end
				t = setmetatable({}, { __index = f, __newindex = f, __call = f, __add = f, __concat = f, __unm = f,
					__len = f, __eq = f, __lt = f, __le = f, __tostring = f, __pairs = f, __ipairs = f })
				u = setmetatable({}, getmetatable(t))");

			DynValue f = owner.Globals.Get("f"), t = owner.Globals.Get("t"), u = owner.Globals.Get("u");

			Script other = new Script(CoreModules.Preset_Complete);
			other.DoString(@"
				ran = 0
				function a() ran = ran + 1 return 'a' end
				function b() ran = ran + 1 return 'b' end
				function c() ran = ran + 1 return 'c' end");
			other.Globals["getf"] = (Func<DynValue>)(() => f);
			other.Globals["gett"] = (Func<DynValue>)(() => t);
			other.Globals["getu"] = (Func<DynValue>)(() => u);
			return other;
		}

		static readonly string[] s_Uses =
		{
			"return f()",
			"local x = f(1, 2) return x",
			"return f(table.unpack({1, 2, 3}))",
			"return select(2, pcall(error, f()))",
			"local ok, m = xpcall(error, f, 'x') assert(ok == false and m ~= 'ran in the owner') error('refused')",
			"for k in f do end",
			"for k in f, nil, nil do end",
			"table.sort({3, 1, 2}, f)",
			"return string.gsub('abc', '%w', f)",
			"return coroutine.create(f)",
			"return coroutine.wrap(f)()",
			"return string.dump(f)",
			"return debug.getinfo(f, 'S').short_src",
			"return assert(load(f))",
			"return t.name",
			"t.name = 1",
			"return t()",
			"return t + 1",
			"return t .. 'x'",
			"return -t",
			"return #t",
			"return t == u",
			"return t < u",
			"return t <= u",
			"return tostring(t)",
			"for k, v in pairs(t) do end",
			"for k, v in ipairs(t) do end",
		};

		[Test]
		public void ForeignFunction_IsAScriptError()
		{
			foreach (string code in s_Uses)
			{
				Script owner;
				Script other = Other(out owner);
				string chunk = "local f, t, u = getf(), gett(), getu() " + code;

				Assert.Throws<ScriptRuntimeException>(() => other.DoString(chunk), code);

				DynValue caught = other.DoString("return pcall(function() " + chunk + " end)");
				Assert.AreEqual(false, caught.Tuple[0].Boolean, "protected: " + code);
				Assert.AreEqual(DataType.String, caught.Tuple[1].Type, "the error is a message: " + code);

				foreach (string call in new[] { "pcall(f)", "pcall(f, 1)", "xpcall(f, tostring)", "pcall(pcall, f)", "pcall(t)" })
				{
					DynValue direct = other.DoString("local f, t = getf(), gett() return " + call);
					Assert.AreEqual(false, direct.Tuple[direct.Tuple.Length - 2].Boolean, call);
					Assert.AreEqual(DataType.String, direct.Tuple[direct.Tuple.Length - 1].Type, call);
				}

				Assert.AreEqual(0.0, other.Globals.Get("ran").Number, "no function of the other script ran in its place: " + code);
				Assert.AreEqual("abc", other.DoString("return a() .. b() .. c()").String, "the other script still works: " + code);
				Assert.AreEqual("ran in the owner", owner.Call(owner.Globals.Get("f")).String, "the owner still works: " + code);
			}
		}

		// The setter looked at the metatable that the table had, not at the one it got.
		[Test]
		public void ForeignMetatable_IsRefusedAsAForeignValueIs()
		{
			Script owner = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			Script other = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			var shared = new Table(null);
			var mine = new Table(owner);
			var foreign = new Table(other);

			Assert.AreEqual(Assert.Throws<ScriptRuntimeException>(() => mine["x"] = foreign).Message, Assert.Throws<ScriptRuntimeException>(() => mine.MetaTable = foreign).Message);
			Assert.AreEqual(Assert.Throws<ScriptRuntimeException>(() => shared["x"] = mine).Message, Assert.Throws<ScriptRuntimeException>(() => shared.MetaTable = mine).Message);

			// A script cannot give a table that it shares a metatable of its own: another script would get its values and functions by it.
			other.Globals["t"] = shared;
			owner.Globals["t"] = shared;
			Assert.AreEqual("false\tAttempt to perform operations with a script private resource on a shared resource.",
				owner.DoString("return pcall(setmetatable, t, { __index = { z = 9007199254740993 } })").ToPrintString());
			Assert.IsNull(shared.MetaTable);

			// One without an owner is fine for both, and none removes it.
			var index = new Table(null);
			index["z"] = 9007199254740993L;
			owner.Globals["mt"] = new Table(null);
			owner.Globals["index"] = index;
			Assert.AreEqual(true, owner.DoString("mt.__index = index return setmetatable(t, mt) == t").Boolean);
			Assert.AreEqual(true, other.DoString("return t.z == 9007199254740992 and t.z + 1 == t.z").Boolean);
			owner.DoString("setmetatable(t, nil)");
			Assert.IsNull(shared.MetaTable);
			mine.MetaTable = new Table(owner);
			mine.MetaTable = new Table(owner);
		}

		[Test]
		public void ForeignFunction_FromTheHost()
		{
			Script owner;
			Script other = Other(out owner);
			DynValue f = owner.Globals.Get("f");

			DynValue run = other.DoString("return function(g) return g() end");

			foreach (Action call in new Action[] { () => other.Call(f), () => other.Call(f, DynValue.True), () => other.Call(f, 1, "x"), () => other.CreateCoroutine(f),
				() => other.Call(run, f), () => other.Call(owner.Globals["f"]), () => other.Globals["g"] = owner.Globals["f"], () => other.Globals.Set("g", f) })
			{
				var error = Assert.Throws<ScriptRuntimeException>(() => call());
				Assert.AreEqual("attempt to use a function owned by another script", error.Message);
				// Raised by a call from C#, it has no place in a script. These were null, and the copy had no text at all.
				Assert.AreEqual(error.Message, error.DecoratedMessage);
				Assert.AreEqual(error.Message, new ScriptRuntimeException(error).Message);
			}

			Assert.AreEqual("ran in the owner", f.Function.Call().String, "a closure calls its own script");
			Assert.AreEqual(0.0, other.Globals.Get("ran").Number);
		}

		// A coroutine runs on the stacks of the Script that made it. One handed to another Script was resumed
		// there: its function ran inside the other script's call, and its errors and yields went through both.
		[Test]
		public void ForeignCoroutine_IsRefusedWhereAScriptResumesIt()
		{
			Script owner = new Script(CoreModules.Preset_Complete);
			owner.DoString(@"
				ran = 0
				co = coroutine.create(function() ran = ran + 1 coroutine.yield('from the owner') ran = ran + 1 end)
				wrapped = coroutine.wrap(function() ran = ran + 1 coroutine.yield('from the owner') ran = ran + 1 end)");

			Script other = new Script(CoreModules.Preset_Complete);
			// A table of the other script refuses the values; a C# function returns what it likes.
			DynValue co = owner.Globals.Get("co"), wrapped = owner.Globals.Get("wrapped");
			other.Globals["getco"] = (Func<DynValue>)(() => co);
			other.Globals["getwrapped"] = (Func<DynValue>)(() => wrapped);

			DynValue r = other.DoString(@"
				local co, wrapped = getco(), getwrapped()
				local ok1, m1 = coroutine.resume(co)
				local ok2, m2 = pcall(wrapped)
				return ok1, m1, ok2, m2, coroutine.status(co)");

			Assert.AreEqual(false, r.Tuple[0].Boolean);
			StringAssert.Contains("attempt to resume a coroutine owned by another script", r.Tuple[1].String);
			Assert.AreEqual(false, r.Tuple[2].Boolean);
			StringAssert.Contains("attempt to resume a coroutine owned by another script", r.Tuple[3].String);
			Assert.AreEqual("suspended", r.Tuple[4].String);
			Assert.AreEqual(0.0, owner.Globals.Get("ran").Number);

			// Its own script and the host resume it as before.
			Assert.AreEqual("from the owner", owner.DoString("return select(2, coroutine.resume(co))").String);
			Assert.AreEqual("from the owner", owner.DoString("return wrapped()").String);
			owner.Globals.Get("co").Coroutine.Resume();
			Assert.AreEqual(3.0, owner.Globals.Get("ran").Number);
		}

		// debug.setupvalue and debug.upvaluejoin change a function. One of another Script got a value of this
		// script as its upvalue, or shared an upvalue with a function here.
		[Test]
		public void ForeignFunction_UpvaluesAreNotChangedByAnotherScript()
		{
			Script owner = new Script(CoreModules.Preset_Complete);
			owner.DoString("local secret = 'of the owner' function get() return secret end");

			Script other = new Script(CoreModules.Preset_Complete);
			DynValue get = owner.Globals.Get("get");
			other.Globals["foreign"] = (Func<DynValue>)(() => get);

			DynValue r = other.DoString(@"
				local f = foreign()
				local mine = {}
				local function own() return mine end
				local ok1, m1 = pcall(debug.setupvalue, f, 1, mine)
				local ok2, m2 = pcall(debug.upvaluejoin, f, 1, own, 1)
				local ok3, m3 = pcall(debug.upvaluejoin, own, 1, f, 1)
				-- its own functions as before
				local n = 1
				while debug.getupvalue(own, n) ~= 'mine' do n = n + 1 end
				local name = debug.setupvalue(own, n, 'changed')
				return ok1, m1, ok2, m2, ok3, m3, name, own()");

			const string Refused = "attempt to change an upvalue of a function owned by another script";

			for (int i = 0; i < 6; i += 2)
			{
				Assert.AreEqual(false, r.Tuple[i].Boolean, "call " + (i / 2 + 1));
				StringAssert.Contains(Refused, r.Tuple[i + 1].String);
			}

			Assert.AreEqual("mine", r.Tuple[6].String);
			Assert.AreEqual("changed", r.Tuple[7].String);
			Assert.AreEqual("of the owner", owner.Call(get).String);
		}
	}
}
