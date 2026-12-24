using System;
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

		[Test]
		public void Lua55_DefaultIsLua52()
		{
			Script script = new Script();

			Assert.AreEqual(LuaVersion.Lua52, Script.DefaultOptions.LanguageVersion);
			Assert.AreEqual(LuaVersion.Lua52, script.Options.LanguageVersion);
			// What a Lua 5.2 script has and a Lua 5.5 one has not, and the reverse.
			Assert.AreEqual("function nil nil", script.DoString("return type(bit32.band) .. ' ' .. tostring(math.type) .. ' ' .. tostring(math.maxinteger)").String);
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
			Script script = new Script();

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
			Script script = new Script();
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
	}
}
