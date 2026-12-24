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
		// A number, its shortest text that reads back (DynValue.ToString, JSON), and its text in a Lua 5.2 script:
		// "%.14g" as Lua 5.2.4 prints it, but a whole number with all its digits up to 2^53.
		static readonly object[][] Cases =
		{
			new object[] { 9007199254740992.0, "9007199254740992", "9007199254740992" },
			new object[] { 9007199254740994.0, "9007199254740994", "9.007199254741e+15" },
			new object[] { -9007199254740994.0, "-9007199254740994", "-9.007199254741e+15" },
			new object[] { 0.1 + 0.2, "0.30000000000000004", "0.3" },
			new object[] { 100 * 1.1, "110.00000000000001", "110" },
			new object[] { 1e15, "1000000000000000", "1000000000000000" },
			new object[] { 1e16, "10000000000000000", "1e+16" },
			new object[] { 1e17, "1e+17", "1e+17" },
			new object[] { 75987868744874290.0, "75987868744874290", "7.5987868744874e+16" },
			new object[] { 1e-4, "0.0001", "0.0001" },
			new object[] { 1e-5, "1e-05", "1e-05" },
			new object[] { 2.5e-5, "2.5e-05", "2.5e-05" },
			new object[] { -0.0, "-0", "-0" },
			new object[] { 123456789012345680.0, "1.2345678901234568e+17", "1.2345678901235e+17" },
			new object[] { 1234567890123456.0, "1234567890123456", "1234567890123456" },
			new object[] { 123456789012345.0, "123456789012345", "123456789012345" },
			// A tie at the fourteenth digit goes to the even digit, as in C.
			new object[] { 12345678901234.5, "12345678901234.5", "12345678901234" },
			new object[] { 12345678901235.5, "12345678901235.5", "12345678901236" },
			new object[] { 4.9406564584124654E-324, "5e-324", "4.9406564584125e-324" },
			new object[] { double.MaxValue, "1.7976931348623157e+308", "1.7976931348623e+308" },
			new object[] { 1.0 / 3, "0.3333333333333333", "0.33333333333333" },
			new object[] { 0.1, "0.1", "0.1" },
			new object[] { 0.5, "0.5", "0.5" },
			new object[] { -1.5, "-1.5", "-1.5" },
			new object[] { 100.0, "100", "100" },
			new object[] { double.PositiveInfinity, "inf", "inf" },
			new object[] { double.NegativeInfinity, "-inf", "-inf" },
			new object[] { double.NaN, "nan", "nan" },
			new object[] { -double.NaN, "nan", "nan" },
		};

		[Lua52]
		[Test]
		public void Number_PrintsTheSameTextOnEveryRuntime()
		{
			string printed = null;
			Script s = new Script();
			s.Options.DebugPrint = text => printed = text;
			s.Globals["take"] = (Func<string, string>)(text => text);

			foreach (object[] c in Cases)
			{
				double x = (double)c[0];
				s.Globals["x"] = x;
				string shortest = (string)c[1], lua52 = (string)c[2];

				Assert.AreEqual(lua52, s.DoString("return tostring(x)").String, "tostring");
				Assert.AreEqual(lua52, s.DoString("return x .. ''").String, "concatenation");
				Assert.AreEqual("<" + lua52, s.DoString("return '<' .. x").String, "concatenation from the left");
				Assert.AreEqual(lua52, s.DoString("return string.format('%s', x)").String, "%s");
				Assert.AreEqual(lua52 + "," + lua52, s.DoString("return table.concat({ x, x }, ',')").String, "table.concat");
				Assert.AreEqual(lua52, s.DoString("return take(x)").String, "a string parameter of C#");
				s.DoString("print(x)");
				Assert.AreEqual(lua52, printed, "print");
				Assert.AreEqual(lua52, DynValue.NewNumber(x).CastToString(s), "CastToString");

				// What C# and JSON read keeps every digit.
				Assert.AreEqual(shortest, DynValue.NewNumber(x).ToString(), "DynValue.ToString");

				if (!double.IsNaN(x) && !double.IsInfinity(x))
					Assert.AreEqual("[" + shortest + "]", s.DoString("return json.serialize({ x })").String, "JSON");
			}
		}

		// Numbers whose digits the formatter and the parser of Mono get wrong: a tie at the seventeenth digit, which
		// it rounds away from zero; numbers below 2.2e-308, which it misreads; and numbers just below a power of ten.
		// Their shortest text, their text in Lua 5.2.4 and in Lua 5.5.1.
		static readonly object[][] HardCases =
		{
			new object[] { -1207630610.6445312, "-1207630610.6445312", "-1207630610.6445", "-1207630610.6445312" },
			new object[] { 1450923348986973.2, "1450923348986973.2", "1.450923348987e+15", "1450923348986973.2" },
			new object[] { -5.0000000171117e-315, "-5.000000017e-315", "-5.0000000171117e-315", "-5.0000000171117e-315" },
			new object[] { 4.999999987e-315, "4.999999987e-315", "4.9999999874678e-315", "4.99999998746776e-315" },
			new object[] { 7.4550379608848e-309, "7.4550379608848e-309", "7.4550379608848e-309", "7.4550379608848e-309" },
			new object[] { 5.0000000000000016e+103, "5.0000000000000016e+103", "5e+103", "5.0000000000000016e+103" },
			new object[] { 9.9999999999999978e-206, "9.999999999999998e-206", "1e-205", "9.9999999999999978e-206" },
			new object[] { 9.9999999999996e-206, "9.9999999999996e-206", "9.9999999999996e-206", "9.9999999999996e-206" },
			new object[] { 99999999999999.6, "99999999999999.6", "1e+14", "99999999999999.6" },
			new object[] { 0.000099999999999996, "9.9999999999996e-05", "9.9999999999996e-05", "9.9999999999996e-05" },
		};

		[Test]
		public void Number_DigitsNeedNoFormatterOfTheRuntime()
		{
			Script lua52 = new Script(CoreModules.Preset_Default, LuaVersion.Lua52), lua55 = new Script(CoreModules.Preset_Default, LuaVersion.Lua55);

			foreach (object[] c in HardCases)
			{
				double x = (double)c[0];
				lua52.Globals["x"] = x;
				lua55.Globals["x"] = x;

				Assert.AreEqual((string)c[1], DynValue.NewNumber(x).ToString(), "DynValue.ToString");
				Assert.AreEqual("[" + c[1] + "]", lua52.DoString("return json.serialize({ x })").String, "JSON");
				Assert.AreEqual((string)c[2], lua52.DoString("return tostring(x)").String, "Lua 5.2");
				Assert.AreEqual("<" + c[2], lua52.DoString("return '<' .. x").String, "Lua 5.2, ..");
				Assert.AreEqual((string)c[3], lua55.DoString("return tostring(x)").String, "Lua 5.5");
				Assert.AreEqual("<" + c[3], lua55.DoString("return '<' .. x").String, "Lua 5.5, ..");
			}
		}

		[Test]
		public void Number_JoinedWithATextIsItsTextAndTheText()
		{
			// ".." writes a text and a number into one buffer when the text is short, and a small whole number is a
			// text that is kept: every way gives what tostring and a join of two strings give.
			const string code = @"
				local numbers = { 0, 7, 1023, 1024, -1, 1234567, -1234567, 4294967295, 4294967296, 2^53, -2^53, 2^53 + 2,
					0.1, -0.0, 1 / 3, -1e300, 1e15, 5e-324, 100 * 1.1, math.huge, -math.huge, EXTRA }
				local bad = {}
				for _, length in ipairs { 0, 1, 199, 200, 201, 5000 } do
					local text = string.rep('t', length)
					for _, x in ipairs(numbers) do
						local s = tostring(x)
						if text .. x ~= text .. s or x .. text ~= s .. text or x .. x ~= s .. s then bad[#bad + 1] = length .. ':' .. s end
					end
				end
				return table.concat(bad, ' ')";

			Assert.AreEqual("", new Script(CoreModules.Preset_Default, LuaVersion.Lua52).DoString(code.Replace("EXTRA", "2^63")).String);
			Assert.AreEqual("", new Script(CoreModules.Preset_Default, LuaVersion.Lua55).DoString(
				code.Replace("EXTRA", "math.mininteger, math.maxinteger, 7 // 1, 2^31, -2^31, 10^10 // 1, 3.0")).String);
			Assert.AreEqual("-9223372036854775808|9223372036854775807|a1023|1024b|-2147483648|2147483648.0",
				new Script(CoreModules.Preset_Default, LuaVersion.Lua55).DoString(
					"return math.mininteger .. '|' .. math.maxinteger .. '|' .. 'a' .. 1023 .. '|' .. 1024 .. 'b' .. '|' .. (-2^31 // 1 | 0) .. '|' .. 2^31").String);
		}

		[Test]
		public void Format_FixedDecimalsAsC()
		{
			// The line of lua5.2 5.2.4 for the same call.
			Assert.AreEqual("2.|    0|1.000   |-0.1|-0003.14|0.10000000000000000555|0.000|10000000000000000000000.0|0.333333| 7.00",
				new Script().DoString("return string.format('%#.0f|%5.0f|%-8.3f|%+.1f|%08.2f|%.20f|%.3f|%.1f|%f|% .2f', 2.5, 0.5, 1.0005, -0.05, -3.14159, 0.1, 1e-5, 1e22, 1/3, 7)").String);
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
		public void Number_TextMatchesDotNetCoreOnRandomDoubles()
		{
			// .NET Core 3.0+ prints the shortest round-trip text, and its "E13" is the exact value rounded half to
			// even, as C's "%.13e"; older runtimes are what the fix is for, so they cannot serve as the reference.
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

				string bits = "bits " + BitConverter.DoubleToInt64Bits(d).ToString("X16");
				s.Globals["x"] = d;
				Assert.AreEqual(d.ToString("R", CultureInfo.InvariantCulture).Replace('E', 'e'), DynValue.NewNumber(d).ToString(), bits);
				Assert.AreEqual(General14(d), s.DoString("return tostring(x)").String, bits);
			}
		}

		// C's "%.14g" from .NET Core's "E13": 1.2345678901234E+005 is 123456.78901234. A whole number up to 2^53 has
		// all its digits.
		static string General14(double d)
		{
			if (Math.Abs(d) <= 9007199254740992.0 && Math.Floor(d) == d && d != 0)
				return ((long)d).ToString(CultureInfo.InvariantCulture);

			string e13 = d.ToString("E13", CultureInfo.InvariantCulture);
			int at = e13.IndexOf('E'), start = e13[0] == '-' ? 1 : 0;
			int exponent = int.Parse(e13.Substring(at + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
			string digits = e13.Substring(start, at - start).Replace(".", "");
			string text;

			if (exponent < -4 || exponent >= 14)
				text = (digits[0] + "." + digits.Substring(1)).TrimEnd('0').TrimEnd('.') + (exponent < 0 ? "e-" : "e+") + Math.Abs(exponent).ToString("00", CultureInfo.InvariantCulture);
			else if (exponent < 0)
				text = ("0." + new string('0', -exponent - 1) + digits).TrimEnd('0');
			else
				text = (digits.Substring(0, exponent + 1) + "." + digits.Substring(exponent + 1)).TrimEnd('0').TrimEnd('.');

			return (start == 1 ? "-" : "") + text;
		}
	}
}
