using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MoonSharp.Generated;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Which overload a number picks, in every binding mode and in both versions of the language. A Lua 5.5 script says
	/// whether it means an integer: that takes the smallest integral type that holds it, and a float takes double.
	/// </summary>
	[TestFixture]
	public class NumberOverloadTests
	{
		static string Text(string type, object x)
		{
			return type + " " + Convert.ToString(x, CultureInfo.InvariantCulture);
		}

		public enum Color { Red, Green }

		[MoonSharpUserData]
		public class Overloads
		{
			public string All(int x) { return Text("int", x); } public string All(uint x) { return Text("uint", x); } public string All(long x) { return Text("long", x); }
			public string All(ulong x) { return Text("ulong", x); } public string All(float x) { return Text("float", x); } public string All(double x) { return Text("double", x); }
			public string All(decimal x) { return Text("decimal", x); } public string All(object x) { return Text("object", x); } public string All(string x) { return Text("string", x); }

			public string IntDouble(int x) { return Text("int", x); } public string IntDouble(double x) { return Text("double", x); }
			public string LongDouble(long x) { return Text("long", x); } public string LongDouble(double x) { return Text("double", x); }
			public string IntLong(int x) { return Text("int", x); } public string IntLong(long x) { return Text("long", x); }
			public string ByteInt(byte x) { return Text("byte", x); } public string ByteInt(int x) { return Text("int", x); }
			public string IntFloat(int x) { return Text("int", x); } public string IntFloat(float x) { return Text("float", x); }
			public string FloatDouble(float x) { return Text("float", x); } public string FloatDouble(double x) { return Text("double", x); }
			public string DecimalDouble(decimal x) { return Text("decimal", x); } public string DecimalDouble(double x) { return Text("double", x); }
			public string LongObject(long x) { return Text("long", x); } public string LongObject(object x) { return Text("object", x); }
			public string DoubleObject(double x) { return Text("double", x); } public string DoubleObject(object x) { return Text("object", x); }
			public string LongString(long x) { return Text("long", x); } public string LongString(string x) { return Text("string", x); }
			public string EnumInt(Color x) { return Text("Color", x); } public string EnumInt(int x) { return Text("int", x); }
			public string Two(int x, int y) { return Text("int", x) + Text(" int", y); } public string Two(double x, double y) { return Text("double", x) + Text(" double", y); }
			public string All2(int x) { return Text("int", x); } public string All2(params object[] x) { return Text("object[]", x.Length); }
			public string Texts(string x) { return Text("string", x); } public string Texts(params object[] x) { return Text("object[]", x.Length); }
			public string Rest(double x) { return Text("double", x); } public string Rest(double x, params int[] y) { return Text("double", x) + Text(" int[]", y.Length); }
			public string Colors(string x) { return Text("string", x); } public string Colors(string x, params Color[] y) { return Text("string", x) + Text(" Color[]", y.Length); }
			public string Actions(string x) { return Text("string", x); } public string Actions(string x, params Action[] y) { return Text("string", x) + Text(" Action[]", y.Length); }
			public string Raw(int x) { return Text("int", x); } public string Raw(CallbackArguments x) { return Text("arguments", x.Count); }
			public string Fewer(int x) { return Text("int", x); } public string Fewer(int x, int y) { return Text("int", x) + Text(" int", y); }
			public string Nullable(int? x) { return Text("int?", x); } public string Nullable(double? x) { return Text("double?", x); }
			public string Params(params long[] x) { return Text("long[]", x[0]); } public string Params(params double[] x) { return Text("double[]", x[0]); }
		}

		// A call, what a Lua 5.2 script gets, and a Lua 5.5 script where that is something else.
		static readonly string[][] s_Calls =
		{
			new[] { "All(1)", "double 1", "int 1" },
			new[] { "All(-1)", "double -1", "int -1" },
			new[] { "All(3000000000)", "double 3000000000", "uint 3000000000" },
			new[] { "All(2^40)", "double 1099511627776" },
			new[] { "All(1099511627776)", "double 1099511627776", "long 1099511627776" },
			new[] { "All(1.5)", "double 1.5" },
			new[] { "All('1')", "object 1" }, // object takes everything as it is, and is before string in the order
			new[] { "IntDouble(1)", "double 1", "int 1" },
			new[] { "IntDouble(1.0)", "double 1" },
			new[] { "IntDouble(1.5)", "double 1.5" },
			new[] { "IntDouble(1099511627776)", "double 1099511627776" },
			new[] { "LongDouble(1)", "double 1", "long 1" },
			new[] { "LongDouble(9007199254740993)", "double", "long 9007199254740993" },
			new[] { "LongDouble(1.0)", "double 1" },
			new[] { "IntLong(1)", "int 1" },
			new[] { "IntLong(1099511627776)", "cannot convert a number to a clr type System.Int32", "long 1099511627776" },
			new[] { "IntLong(1.0)", "int 1" },
			new[] { "IntLong(1.5)", "int 2", "bad argument #1 'x' to 'IntLong' (number 1.5 has no integer representation: use // or math.floor)" },
			new[] { "ByteInt(5)", "byte 5" },
			new[] { "ByteInt(300)", "cannot convert a number to a clr type System.Byte", "int 300" },
			new[] { "ByteInt(-5)", "cannot convert a number to a clr type System.Byte", "int -5" },
			new[] { "ByteInt(3000000000)", "cannot convert a number to a clr type System.Byte", "integer 3000000000 is out of range for Byte" },
			new[] { "IntFloat(1)", "int 1" },
			new[] { "IntFloat(1.0)", "int 1", "float 1" },
			new[] { "IntFloat(1.5)", "float 1.5" },
			new[] { "FloatDouble(1)", "double 1" },
			new[] { "FloatDouble(1.5)", "double 1.5" },
			new[] { "DecimalDouble(1)", "double 1" },
			new[] { "DecimalDouble(9007199254740993)", "double" },
			new[] { "LongObject(1)", "object 1", "long 1" },
			new[] { "LongObject(1.5)", "object 1.5" },
			new[] { "DoubleObject(1)", "double 1" },
			new[] { "DoubleObject(9007199254740993)", "double" }, // by the type, not by the size of the number
			new[] { "IntDouble(9007199254740993)", "double" },
			new[] { "LongString(1)", "long 1" },
			new[] { "LongString(1.5)", "long 2", "bad argument #1 'x' to 'LongString' (number 1.5 has no integer representation: use // or math.floor)" },
			new[] { "EnumInt(1)", "int 1" },
			new[] { "Two(1, 2)", "double 1 double 2", "int 1 int 2" },
			new[] { "Two(1, 2.0)", "double 1 double 2" },
			new[] { "Two(1, 2.5)", "double 1 double 2.5" },
			new[] { "All2(1)", "object[] 1", "int 1" },
			new[] { "All2(1, 2)", "object[] 2" }, // and not F(int), which would lose the 2
			new[] { "Texts('a')", "object[] 1" }, // both take it: the order decides
			new[] { "Texts('a', 'b')", "object[] 2" },
			new[] { "Texts('a', nil)", "object[] 2" },
			new[] { "Rest(1.0)", "double 1" },
			new[] { "Rest(1.0, 2, 3)", "double 1 int[] 2" },
			new[] { "Rest(1.0, 2, 3.0)", "double 1 int[] 2" },
			new[] { "Rest(1.0, 2.5)", "double 1 int[] 1", "number 2.5 has no integer representation: use // or math.floor" },
			new[] { "Rest(1.0, {})", "double 1" }, // no overload takes the table
			new[] { "Colors('a', 1, 0)", "string a Color[] 2" },
			new[] { "Actions('a', print)", "string a" },
			new[] { "Actions('a', function() end)", "string a Action[] 1" },
			new[] { "Raw(1, 2)", "arguments 2" },
			new[] { "Fewer(1, 2, 3)", "int 1 int 2" }, // both drop: as few as possible
			new[] { "Nullable(1)", "double? 1", "int? 1" },
			new[] { "Nullable(1.5)", "double? 1.5" },
			new[] { "Params(1)", "double[] 1", "long[] 1" },
			new[] { "Params(1, 2.5)", "double[] 1" },
		};

		static void Check(Action<Type> register)
		{
			using (new RegistrySnapshot(new[] { typeof(Overloads) }))
			{
				register(typeof(Overloads));
				var wrong = new List<string>();

				// Both versions share the descriptor, and what it remembers of earlier calls: one after the other, twice.
				var scripts = new[] { new Script(CoreModules.Preset_Complete, LuaVersion.Lua52), new Script(CoreModules.Preset_Complete, LuaVersion.Lua55), new Script(CoreModules.Preset_Complete, LuaVersion.Lua52), new Script(CoreModules.Preset_Complete, LuaVersion.Lua55) };

				foreach (Script script in scripts)
				{
					script.Globals["o"] = UserData.Create(new Overloads());

					foreach (string[] call in s_Calls)
					{
						bool lua55 = script.Options.LanguageVersion == LuaVersion.Lua55;
						string expected = lua55 ? call[call.Length - 1] : call[1], got;

						try { got = script.DoString("return o:" + call[0]).String; }
						catch (ScriptRuntimeException ex) { got = ex.Message; }

						if (got != expected && !(expected == "double" && got.StartsWith("double ")) && !(expected.Contains("cannot") || expected.Contains("integer") ? got.Contains(expected) : false))
							wrong.Add(string.Format("{0}: {1} gives {2}, not {3}", script.Options.LanguageVersion, call[0], got, expected));
					}
				}

				Assert.IsTrue(wrong.Count == 0, wrong.Count + " wrong: " + string.Join("; ", wrong.Take(12).ToArray()));
			}
		}

		[Test]
		public void NumberOverloads_Reflection()
		{
			Check(t => UserData.RegisterType(t, InteropAccessMode.Reflection));
		}

		[Test]
		public void NumberOverloads_LazyOptimized()
		{
			Check(t => UserData.RegisterType(t, InteropAccessMode.LazyOptimized));
		}

		[Test]
		public void NumberOverloads_Preoptimized()
		{
			Check(t => UserData.RegisterType(t, InteropAccessMode.Preoptimized));
		}

		[Test]
		public void NumberOverloads_Generated()
		{
			Check(t => UserData.RegisterType(GeneratedUserData.CreateDescriptor(t)));
		}
	}
}
