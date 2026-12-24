using System;
using System.Globalization;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Numbers must print the same text on every host: the server (.NET), browsers (.NET WebAssembly) and
	/// Unity (Mono, IL2CPP). Before, Mono printed 2^53 as 9.00719925474099E+15 where .NET printed
	/// 9007199254740992, and concatenation followed the process culture (1,5 under tr-TR).
	/// </summary>
	[TestFixture]
	public class NumberFormattingTests
	{
		static readonly object[][] Cases =
		{
			new object[] { 9007199254740992.0, "9007199254740992" },
			new object[] { 0.1 + 0.2, "0.30000000000000004" },
			new object[] { 1e15, "1000000000000000" },
			new object[] { 1e16, "10000000000000000" },
			new object[] { 1e17, "1e+17" },
			new object[] { 75987868744874290.0, "75987868744874290" },
			new object[] { 1e-4, "0.0001" },
			new object[] { 1e-5, "1e-05" },
			new object[] { -0.0, "-0" },
			new object[] { 123456789012345680.0, "1.2345678901234568e+17" },
			new object[] { 1234567890123456.0, "1234567890123456" },
			new object[] { 123456789012345.0, "123456789012345" },
			new object[] { 4.9406564584124654E-324, "5e-324" },
			new object[] { double.MaxValue, "1.7976931348623157e+308" },
			new object[] { 1.0 / 3, "0.3333333333333333" },
			new object[] { 0.1, "0.1" },
			new object[] { -1.5, "-1.5" },
			new object[] { 100.0, "100" },
			new object[] { double.PositiveInfinity, "inf" },
			new object[] { double.NegativeInfinity, "-inf" },
			new object[] { double.NaN, "nan" },
			new object[] { -double.NaN, "nan" },
		};

		[Lua52]
		[Test]
		public void Number_PrintsTheSameTextOnEveryRuntime()
		{
			Script s = new Script();

			foreach (object[] c in Cases)
			{
				s.Globals["x"] = (double)c[0];
				string expected = (string)c[1];

				Assert.AreEqual(expected, s.DoString("return tostring(x)").String, "tostring");
				Assert.AreEqual(expected, s.DoString("return x .. ''").String, "concatenation");
				Assert.AreEqual(expected, DynValue.NewNumber((double)c[0]).ToString(), "DynValue.ToString");
			}
		}

		// Lua writes a small e. .NET's text has a large one, so every way from a number to text is here.
		[Test]
		public void Number_ExponentIsWrittenAsLuaDoesOnEveryWay()
		{
			foreach (string culture in new[] { "", "tr-TR", "ar-SA" })
			{
				Utils.WithCulture(culture, () =>
				{
					string printed = null;
					Script s = new Script();
					s.Options.DebugPrint = text => printed = text;
					s.Globals["take"] = (Func<string, string>)(text => text);

					Assert.AreEqual("1e+21,-2.5e-07,1e+21,1e+21!,!-2.5e-07,1e+21,-2.5e-07", s.DoString(@"
						local big, small = 1e21, -2.5e-7
						print(big, small)
						return table.concat({ tostring(big), tostring(small), string.format('%s', big), big .. '!', '!' .. small, take(big), small }, ',')").String);
					Assert.AreEqual("1e+21\t-2.5e-07", printed);
					Assert.AreEqual("[1e+21,-2.5e-07]", s.DoString("return json.serialize({ 1e21, -2.5e-7 })").String);
					Table prime = new Table(null);
					prime.Set(DynValue.NewNumber(1e21), DynValue.NewNumber(-2.5e-7));
					StringAssert.Contains("-2.5e-07", MoonSharp.Interpreter.Serialization.SerializationExtensions.Serialize(prime, true));
					Assert.AreEqual("1e+21", DynValue.NewNumber(1e21).ToObject<string>());
					Assert.AreEqual("1e+21", DynValue.NewNumber(1e21).ToPrintString());
					Assert.AreEqual("1e+21", DynValue.NewNumber(1e21).CastToString());

					InterpreterException e = Assert.Throws<ScriptRuntimeException>(() => s.DoString("error(1e21, 0)"));
					Assert.AreEqual("1e+21", e.ErrorValue.CastToString());
					e = Assert.Throws<ScriptRuntimeException>(() => s.DoString("error('at ' .. 1e21, 0)"));
					Assert.AreEqual("at 1e+21", e.Message);
					return true;
				});
			}
		}

		// Scripts test for infinity with x == math.huge and start a minimum search from it.
		[Test]
		public void MathHuge_IsInfinity()
		{
			DynValue res = new Script().DoString(@"
				return math.huge == 1/0, -math.huge == -1/0, math.huge > 1.7976931348623157e308, tostring(math.huge)");

			Assert.IsTrue(res.Tuple[0].Boolean, "math.huge == 1/0");
			Assert.IsTrue(res.Tuple[1].Boolean, "-math.huge == -1/0");
			Assert.IsTrue(res.Tuple[2].Boolean, "above the largest finite number");
			Assert.AreEqual("inf", res.Tuple[3].String);
		}

		// "inf" and "nan" are neither Lua numerals nor JSON: the serializers need text that reads back.
		[Test]
		public void Serializers_WriteInfinityAndNanAsValidText()
		{
			Table t = new Table(null);
			t.Append(DynValue.NewNumber(double.PositiveInfinity));
			t.Append(DynValue.NewNumber(double.NegativeInfinity));
			t.Append(DynValue.NewNumber(double.NaN));

			DynValue back = new Script().DoString(MoonSharp.Interpreter.Serialization.SerializationExtensions.Serialize(t, true));

			Assert.AreEqual(double.PositiveInfinity, back.Table.Get(1).Number);
			Assert.AreEqual(double.NegativeInfinity, back.Table.Get(2).Number);
			Assert.IsTrue(double.IsNaN(back.Table.Get(3).Number));

			Assert.AreEqual("[null,null,null]", MoonSharp.Interpreter.Serialization.Json.JsonTableConverter.TableToJson(t));
		}

		[Test]
		public void Number_ConcatenationIgnoresTheProcessCulture()
		{
			string res = Utils.WithCulture("tr-TR", () => new Script().DoString("return 1.5 .. ' ' .. string.format('%s', 2.25)").String);

			Assert.AreEqual("1.5 2.25", res);
		}

		[Lua52]
		[Test]
		public void Number_ShortestTextMatchesDotNetCoreOnRandomDoubles()
		{
			// .NET Core 3.0+ prints the shortest round-trip text; older runtimes are what the fix is for,
			// so they cannot serve as the reference.
			if (Environment.Version.Major < 5)
				return;

			Script s = new Script();
			s.Globals["x"] = 0.0;
			Random rnd = new Random(12345);
			byte[] bytes = new byte[8];

			for (int i = 0; i < 20000; i++)
			{
				rnd.NextBytes(bytes);
				double d = i % 2 == 0 ? BitConverter.ToDouble(bytes, 0) : (rnd.NextDouble() - 0.5) * Math.Pow(10, rnd.Next(-20, 21));

				if (double.IsNaN(d) || double.IsInfinity(d))
					continue;

				s.Globals["x"] = d;
				Assert.AreEqual(d.ToString("R", CultureInfo.InvariantCulture).Replace('E', 'e'), s.DoString("return tostring(x)").String, "bits " + BitConverter.DoubleToInt64Bits(d).ToString("X16"));
			}
		}
	}
}
