using System;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Table.ReadOnly and Script.MakeLibrariesReadOnly: a script cannot replace string.format for the scripts
	/// that run after it. There is one test for every way to write to a table; those the VM serves from a
	/// cache write to a writable table first, so the cache is warm when the read-only table comes.
	/// </summary>
	[TestFixture]
	public class ReadOnlyTableTests
	{
		const string Message = "attempt to modify a read-only table";

		// t and w have the same fields; t is read-only and has the metatable mt.
		static Script WithReadOnlyTable()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.DoString(@"
				mt = { __index = { inherited = 1 } }
				function new() return setmetatable({ x = 1, [1] = 10, [2] = 30, [3] = 20, [2.5] = 1, [true] = 1 }, mt) end
				t = new()
				plain = setmetatable(new(), nil)
				function dump(t)
					local r = {}
					for k, v in pairs(t) do r[#r + 1] = tostring(k) .. '=' .. tostring(v) end
					return table.concat(r, ' ')
				end");
			s.Globals.Get("t").Table.ReadOnly = true;
			s.Globals.Get("plain").Table.ReadOnly = true;
			return s;
		}

		static void AssertRefused(Script s, string call)
		{
			string before = s.DoString("return dump(t) .. '|' .. dump(plain)").String;

			DynValue r = s.DoString("return pcall(function() " + call + " end)");
			Assert.IsFalse(r.Tuple[0].Boolean, call + " did not fail");
			StringAssert.EndsWith(Message, r.Tuple[1].String, call);

			Assert.AreEqual(before, s.DoString("return dump(t) .. '|' .. dump(plain)").String, call + " wrote to the table");
			Assert.AreEqual(1, s.DoString("return getmetatable(t) == mt and getmetatable(plain) == nil and 1 or 0").Number, call + " changed the metatable");
		}

		// The function writes to writable tables first, then to t and to plain.
		static void AssertWriteRefused(string write)
		{
			Script s = WithReadOnlyTable();
			s.DoString("function f(t, k, v) " + write + " end for i = 1, 5 do f(new(), 1, 9) f(setmetatable(new(), nil), 1, 9) end");

			AssertRefused(s, "f(t, 1, 9)");
			AssertRefused(s, "f(plain, 1, 9)");
		}

		[Test]
		public void ReadOnly_FieldWithAValue()
		{
			AssertWriteRefused("t.x = v");
			AssertWriteRefused("t.x = nil");
			AssertWriteRefused("t['x'] = v");
			AssertWriteRefused("local k = 'x' t[k] = v");
			AssertWriteRefused("local a a, t.x = 1, v");
			AssertWriteRefused("local a t.x, a = v, 1");
		}

		[Test]
		public void ReadOnly_NewField()
		{
			AssertWriteRefused("t.y = v");
			AssertWriteRefused("t.inherited = v");
			AssertWriteRefused("t.y = nil");
			AssertWriteRefused("function t.y() end");
			AssertWriteRefused("function t:y() end");
		}

		[Test]
		public void ReadOnly_ArrayElement()
		{
			AssertWriteRefused("t[1] = v");
			AssertWriteRefused("t[k] = v");
			AssertWriteRefused("t[k] = nil");
			AssertWriteRefused("t[#t + 1] = v");
			AssertWriteRefused("t[100000] = v");
		}

		[Test]
		public void ReadOnly_OtherKeys()
		{
			AssertWriteRefused("t[2.5] = v");
			AssertWriteRefused("t[3.5] = v");
			AssertWriteRefused("t[true] = v");
			AssertWriteRefused("t[false] = v");
			AssertWriteRefused("t[mt] = v");
		}

		[Test]
		public void ReadOnly_GlobalOfAnEnvironment()
		{
			AssertWriteRefused("local _ENV = t x = 2");
			AssertWriteRefused("local _ENV = t y = 2");
			AssertWriteRefused("local _ENV = t function y() end");
		}

		[Test]
		public void ReadOnly_LibraryFunctions()
		{
			AssertWriteRefused("rawset(t, 'x', v)");
			AssertWriteRefused("rawset(t, 'y', v)");
			AssertWriteRefused("rawset(t, 1, v)");
			AssertWriteRefused("rawset(t, true, v)");
			AssertWriteRefused("table.insert(t, v)"); // without a call frame when t has no metatable
			AssertWriteRefused("local insert = table.insert pcall(insert, t, v) insert(t, v)");
			AssertWriteRefused("table.insert(t, 1, v)");
			AssertWriteRefused("table.remove(t)");
			AssertWriteRefused("table.remove(t, 1)");
			AssertWriteRefused("table.sort(t)");
			AssertWriteRefused("table.sort(t, function(a, b) return a > b end)");
			AssertWriteRefused("setmetatable(t, {})");
			AssertWriteRefused("setmetatable(t, nil)");
			AssertWriteRefused("debug.setmetatable(t, {})");
		}

		[Test]
		public void ReadOnly_SortFailsForASortedTableToo()
		{
			Script s = WithReadOnlyTable();
			s.DoString("sorted = { 1, 2, 3 }");
			s.Globals.Get("sorted").Table.ReadOnly = true;
			AssertRefused(s, "table.sort(sorted)");
		}

		[Test]
		public void ReadOnly_NewIndexStillRuns()
		{
			// As in Luau: the write to a missing key goes to __newindex, a write to t itself does not.
			Script s = new Script();
			s.DoString("log = {} t = setmetatable({ x = 1 }, { __newindex = log })");
			s.Globals.Get("t").Table.ReadOnly = true;

			Assert.AreEqual(2, s.DoString("t.y = 2 return log.y").Number);
			Assert.Throws<ScriptRuntimeException>(() => s.DoString("t.x = 2"));
			Assert.IsTrue(s.DoString("return t.y").IsNil());
		}

		[Test]
		public void ReadOnly_ReadsAreUnchanged()
		{
			Script s = WithReadOnlyTable();
			Assert.AreEqual("1 10 3 1", s.DoString("return t.x .. ' ' .. t[1] .. ' ' .. #t .. ' ' .. t.inherited").String);
			Assert.AreEqual("10,30,20", s.DoString("return table.concat({ table.unpack(t) }, ',')").String);
			Assert.AreEqual("1=10 2=30 3=20", s.DoString("local r = {} for i, v in ipairs(t) do r[i] = i .. '=' .. v end return table.concat(r, ' ')").String);
		}

		[Test]
		public void ReadOnly_TablesInsideStayWritable()
		{
			Script s = new Script();
			s.DoString("t = { inner = {} }");
			s.Globals.Get("t").Table.ReadOnly = true;
			Assert.AreEqual(1, s.DoString("t.inner.x = 1 return t.inner.x").Number);
		}

		static void AssertHostWriteRefused(Action<Table> write)
		{
			Table t = new Script().DoString("return { x = 1, 10 }").Table;
			t.ReadOnly = true;

			ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => write(t));
			Assert.AreEqual(Message, ex.Message);
			Assert.AreEqual(1, t.Get("x").Number);
			Assert.AreEqual(10, t.Get(1).Number);
			Assert.AreEqual(1, t.Length);

			// The host unlocks the table to write to it.
			t.ReadOnly = false;
			write(t);
		}

		[Test]
		public void ReadOnly_HostWritesFailUntilItIsUnlocked()
		{
			DynValue v = DynValue.NewNumber(5);

			AssertHostWriteRefused(t => t.Set("x", v));
			AssertHostWriteRefused(t => t.Set("y", v));
			AssertHostWriteRefused(t => t.Set(1, v));
			AssertHostWriteRefused(t => t.Set(DynValue.NewNumber(2.5), v));
			AssertHostWriteRefused(t => t.Set(DynValue.True, v));
			AssertHostWriteRefused(t => t.Set((object)"x", v));
			AssertHostWriteRefused(t => t.Set(new object[] { "x" }, v));
			AssertHostWriteRefused(t => t["x"] = 5);
			AssertHostWriteRefused(t => t.Append(v));
			AssertHostWriteRefused(t => t.Remove("x"));
			AssertHostWriteRefused(t => t.Remove(1));
			AssertHostWriteRefused(t => t.Remove(DynValue.True));
			AssertHostWriteRefused(t => t.Remove((object)"x"));
			AssertHostWriteRefused(t => t.Clear());
			AssertHostWriteRefused(t => t.MetaTable = null);
		}

		[Test]
		public void ReadOnly_CSharpFunctionsWritesFailToo()
		{
			Script s = WithReadOnlyTable();
			s.Globals["write"] = (Action<Table>)(t => t["x"] = 2);
			AssertRefused(s, "write(t)");
		}

		static Script WithReadOnlyLibraries(CoreModules modules = CoreModules.Preset_Complete | CoreModules.Int64)
		{
			Script s = new Script(modules);
			s.MakeLibrariesReadOnly();
			return s;
		}

		[Test]
		public void MakeLibrariesReadOnly_TheBit32OfALua55ScriptToo()
		{
			Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			s.MakeLibrariesReadOnly();
			Assert.AreEqual(Message, Assert.Throws<ScriptRuntimeException>(() => s.DoString("package.loaded.bit32.band = print")).Message);
			Assert.AreEqual(1, s.DoString("package.loaded.mine = 1 return package.loaded.mine").Number);
		}

		[Test]
		[Lua52]
		public void MakeLibrariesReadOnly_LibraryFunctionsCannotBeReplaced()
		{
			Script s = WithReadOnlyLibraries();

			foreach (string write in new[] {
				"string.format = print",
				"function string.trim(s) end",
				"rawset(string, 'format', print)",
				"setmetatable(string, {})",
				"getmetatable('').__index = {}",
				"getmetatable('').__index.format = print",
				"getmetatable('').__add = print",
				"rawset(getmetatable(''), '__index', {})",
				"debug.setmetatable('', { __index = {} })",
				"math.floor = print",
				"table.insert(table, 1)",
				"coroutine.wrap = nil",
				"package.path = '?'",
				"_G.math.pi = 3",
				"(io and getmetatable(io) or string).__index = print",
				"getmetatable(int64).__call = print",
			})
			{
				ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => s.DoString(write), write);
				Assert.AreEqual(Message, ex.Message, write);
			}

			Assert.AreEqual("1 ab", s.DoString("return string.format('%d', 1) .. (' %s'):format('ab')").String);
		}

		[Test]
		public void MakeLibrariesReadOnly_ScriptsKeepWorking()
		{
			Script s = WithReadOnlyLibraries();
			s.Globals["package", "preload", "m"] = DynValue.NewCallback((ctx, args) => DynValue.NewNumber(7));

			Assert.AreEqual(8, s.DoString(@"
				x = 1
				function f() return x end
				local t = { 3, 1, 2 }
				table.sort(t)
				table.insert(t, 4)
				math.randomseed(1)
				if io then io.write('') end
				return f() + require('m')").Number);
		}

		[Test]
		public void MakeLibrariesReadOnly_IsPerScript()
		{
			WithReadOnlyLibraries();
			Assert.AreEqual(1, new Script().DoString("string.format = 1 return string.format").Number);
		}

		// The recipe of docs/hosting.md, "Read-only libraries": each chunk gets globals of its own.
		static Table NewGlobals(Script script)
		{
			Table meta = new Table(script);
			meta["__index"] = script.Globals;
			Table globals = new Table(script) { MetaTable = meta };
			globals["_G"] = globals;
			return globals;
		}

		[Test]
		public void MakeLibrariesReadOnly_OwnGlobalsPerChunk()
		{
			Script script = new Script(CoreModules.Preset_SoftSandbox);
			script.MakeLibrariesReadOnly();
			script.Globals.ReadOnly = true;

			script.DoString("string = {} print = nil function tostring() return 'evil' end _G.type = 1 x = 1", NewGlobals(script));

			Assert.AreEqual("1 string nil", script.DoString("return string.format('%s %s %s', tostring(1), type(''), x)", NewGlobals(script)).String);

			foreach (string write in new[] { "getmetatable(_G).__index.print = 1", "getmetatable(_G).__index._G.print = 1", "rawset(getmetatable(_G).__index, 'print', 1)" })
				Assert.Throws<ScriptRuntimeException>(() => script.DoString(write, NewGlobals(script)), write);
		}

		[Test]
		public void MakeLibrariesReadOnly_LoadWithOwnGlobals()
		{
			Script script = new Script();
			script.MakeLibrariesReadOnly();
			script.Globals.ReadOnly = true;

			Table globals = NewGlobals(script);
			Assert.Throws<ScriptRuntimeException>(() => script.DoString("load('x = 1')()", globals));

			globals["load"] = script.Globals["loadsafe"];
			Assert.AreEqual(1, script.DoString("load('x = 1')() return x", globals).Number);
		}
	}
}
