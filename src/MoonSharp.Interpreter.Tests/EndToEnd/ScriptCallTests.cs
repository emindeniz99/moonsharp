using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// <see cref="Script.Call{T1}(DynValue, T1)"/> and its arities take the calls that went to
	/// <c>Call(DynValue, params object[])</c> before: the function must get the same arguments. A test compares with an
	/// explicit <c>object[]</c>, which is also what a host compiled against an older version calls.
	/// </summary>
	[TestFixture]
	public class ScriptCallTests
	{
		const string DESCRIBE = "return function(...) local t = {} for i = 1, select('#', ...) do local v = select(i, ...) "
			+ "t[i] = type(v) .. ':' .. (type(v) == 'table' and table.concat(v, '+') or tostring(v)) end return #t .. ' ' .. table.concat(t, ',') end";

		static string List(params object[] args)
		{
			Script s = new Script();
			return s.Call(s.DoString(DESCRIBE), args).String;
		}

		[Test]
		public void ScriptCall_EveryArity_PassesWhatAnObjectArrayPasses()
		{
			Script s = new Script();
			DynValue f = s.DoString(DESCRIBE);
			object o = f.Function;
			int? none = null;

			Assert.AreEqual(List(1.5f), s.Call(f, 1.5f).String);
			Assert.AreEqual(List("a", 2), s.Call(f, "a", 2).String);
			Assert.AreEqual(List(true, 3L, 'c'), s.Call(f, true, 3L, 'c').String);
			Assert.AreEqual(List((byte)1, 2m, none, "d"), s.Call(f, (byte)1, 2m, none, "d").String);
			Assert.AreEqual(List(1, 2, 3, 4, 5), s.Call(f, 1, 2, 3, 4, 5).String);

			Assert.AreEqual(List(1.5f), s.Call(o, 1.5f).String);
			Assert.AreEqual(List("a", 2), s.Call(o, "a", 2).String);
			Assert.AreEqual(List(true, 3L, 'c'), s.Call(o, true, 3L, 'c').String);
			Assert.AreEqual(List((byte)1, 2m, none, "d"), s.Call(o, (byte)1, 2m, none, "d").String);
			Assert.AreEqual(List(1, 2, 3, 4, 5), s.Call(o, 1, 2, 3, 4, 5).String);
		}

		[Lua52]
		[Test]
		public void ScriptCall_AnArrayOfStrings_IsTheListOnlyWhenItIsAlone()
		{
			Script s = new Script();
			DynValue f = s.DoString(DESCRIBE);
			object o = f.Function;
			string[] a = { "x", "y" };

			// Another test may have registered a base type of arrays, which then arrive as userdata.
			using (new RegistrySnapshot(RegistrySnapshot.UserTypes()))
			{
				// C# takes a string[] as the object[] of the parameters.
				Assert.AreEqual("2 string:x,string:y", s.Call(f, a).String);
				Assert.AreEqual("2 string:x,string:y", s.Call(o, a).String);
				Assert.AreEqual("0 ", s.Call(f, new string[0]).String);

				Assert.AreEqual("2 table:x+y,number:1", s.Call(f, a, 1).String);
				Assert.AreEqual("2 table:x+y,number:1", s.Call(o, a, 1).String);
				Assert.AreEqual("3 number:1,table:x+y,number:2", s.Call(f, 1, a, 2).String);
				Assert.AreEqual("3 number:1,table:x+y,number:2", s.Call(o, 1, a, 2).String);
				Assert.AreEqual("4 number:1,number:2,number:3,table:x+y", s.Call(f, 1, 2, 3, a).String);
				Assert.AreEqual("4 number:1,number:2,number:3,table:x+y", s.Call(o, 1, 2, 3, a).String);

				// These are one argument: C# does not convert them to an object[].
				Assert.AreEqual("1 table:1+2", s.Call(f, new[] { 1, 2 }).String);
				Assert.AreEqual("1 table:x+y", s.Call(f, (IEnumerable<string>)a).String);
				Assert.AreEqual("1 table:x+y", s.Call(f, (object)a).String);
				Assert.AreEqual("1 table:x+y", s.Call(f, new List<string>(a)).String);
				Assert.Throws<NullReferenceException>(() => s.Call(f, (string[])null));
			}
		}

		[Lua52]
		[Test]
		public void ScriptCall_NullDynValueArrayAndClosureArguments()
		{
			Script s = new Script();
			DynValue f = s.DoString(DESCRIBE);
			Closure closure = f.Function;
			DynValue tuple = DynValue.NewTuple(DynValue.NewNumber(1), DynValue.NewNumber(2));
			string name = null;

			Assert.AreEqual("1 nil:nil", s.Call(f, name).String);
			Assert.AreEqual("2 number:1,nil:nil", s.Call(f, 1, null).String);
			Assert.AreEqual("2 nil:nil,nil:nil", s.Call(closure, null, null).String);
			Assert.AreEqual("0 ", s.Call(f).String);
			Assert.AreEqual("0 ", s.Call(f, new object[0]).String);
			Assert.AreEqual("2 number:1,string:b", s.Call(f, new object[] { 1, "b" }).String);
			Assert.AreEqual("2 number:1,string:b", s.Call(closure, new object[] { 1, "b" }).String);
			Assert.AreEqual("1 number:7", s.Call(f, DynValue.NewNumber(7)).String);
			Assert.AreEqual("2 number:7,number:8", s.Call(f, DynValue.NewNumber(7), DynValue.NewNumber(8)).String);
			Assert.AreEqual("2 number:7,number:8", s.Call(f, new[] { DynValue.NewNumber(7), DynValue.NewNumber(8) }).String);
			Assert.AreEqual("2 number:7,number:8", s.Call(f, DynValue.NewNumber(7), 8).String);
			Assert.AreEqual("3 number:0,number:1,number:2", s.Call(f, 0, tuple).String);
			Assert.AreEqual("2 number:1,number:0", s.Call(f, tuple, 0).String);
			Assert.AreEqual(DataType.Function, s.Call(s.DoString("return function(g) return g end"), closure).Type);
			Assert.AreEqual(3, s.Call(s.DoString("return function(g, t) return g(t.x) end"), s.DoString("return function(x) return x + 1 end"), s.DoString("return { x = 2 }").Table).Number);
		}

		[Test]
		public void ScriptCall_WhatIsNotALuaFunctionAndNoResult()
		{
			Script s = new Script();
			s.Globals["host"] = (Func<int, int, int>)((a, b) => a * 10 + b);

			Assert.AreEqual(12, s.Call(s.Globals.Get("host"), 1, 2).Number);
			Assert.AreEqual(12, s.Call(s.Globals["host"], 1, 2).Number);
			Assert.AreEqual(6, s.Call(s.DoString("return setmetatable({}, { __call = function(self, x) return x + 1 end })"), 5).Number);
			Assert.AreEqual(DataType.Void, s.Call(s.DoString("return function() end"), 1).Type);
			Assert.AreEqual(2, s.Call(s.DoString("return function(x) return x, x end"), 1).Tuple.Length);
			Assert.Throws<ArgumentException>(() => s.Call(DynValue.NewNumber(1), 2));
			Assert.Throws<ArgumentException>(() => s.Call("no function", 2));
			Assert.Throws<ArgumentException>(() => s.Call((object)null, 2));
		}

		[Test]
		public void ScriptCall_RefusesWhatBelongsToAnotherScript()
		{
			Script s = new Script(), other = new Script();
			DynValue f = s.DoString(DESCRIBE);

			Assert.Throws<ScriptRuntimeException>(() => other.Call(f, 1));
			Assert.Throws<ScriptRuntimeException>(() => other.Call((object)f.Function, 1));
			Assert.Throws<ScriptRuntimeException>(() => s.Call(f, new Table(other)));
			Assert.Throws<ScriptRuntimeException>(() => s.Call(f, 1, 2, 3, other.DoString("return {}")));

			// Conversion checks the owner for the generic overloads, not for params: CallClosure asks for each argument.
			for (int i = 0; i < 4; i++)
			{
				object[] args = { 1, 2, 3, 4 };
				args[i] = new Table(other);
				Assert.Throws<ScriptRuntimeException>(() => s.Call(f, args), "argument " + (i + 1));
			}
		}

		[Lua52]
		[Test]
		public void ScriptCall_CustomConverters()
		{
			Script s = new Script();
			DynValue f = s.DoString(DESCRIBE);

			try
			{
				Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion<float>((script, x) => DynValue.NewString("f" + (int)x));
				Assert.AreEqual("2 string:f1,number:2", s.Call(f, 1f, 2).String);
				Assert.AreEqual(List(1f, 2), s.Call(f, 1f, 2).String);
			}
			finally
			{
				Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion<float>((Func<Script, float, DynValue>)null);
			}
		}

		[Test]
		public void AllocationBudget_ScriptCall()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();
			Script s = new Script();
			DynValue f = s.DoString("return function(a, b, c, d) x = a end");
			Closure closure = f.Function;
			Table self = new Table(s);

			AllocationBudgetTests.AssertBudget("script.Call", n =>
			{
				for (long i = 0; i < n; i++)
				{
					s.Call(f, 0.5f);
					s.Call(f, self, 0.5f);
					s.Call(f, self, 0.5f, "a");
					s.Call(f, self, 0.5f, "a", true);
					s.Call(closure, 0.5f);
					s.Call(closure, self, 0.5f);
					s.Call(closure, self, 0.5f, "a");
					s.Call(closure, self, 0.5f, "a", true);
				}
			}, 1000, 0);
		}
	}
}
