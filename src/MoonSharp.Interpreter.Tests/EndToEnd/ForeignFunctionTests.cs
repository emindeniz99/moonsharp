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

		[Test]
		public void ForeignFunction_FromTheHost()
		{
			Script owner;
			Script other = Other(out owner);
			DynValue f = owner.Globals.Get("f");

			foreach (Action call in new Action[] { () => other.Call(f), () => other.Call(f, DynValue.True), () => other.Call(f, 1, "x"), () => other.CreateCoroutine(f) })
				Assert.AreEqual("Attempt to perform operations with resources owned by different scripts.", Assert.Throws<ScriptRuntimeException>(() => call()).Message);

			Assert.AreEqual("ran in the owner", f.Function.Call().String, "a closure calls its own script");
			Assert.AreEqual(0.0, other.Globals.Get("ran").Number);
		}
	}
}
