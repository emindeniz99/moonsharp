using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// A number that does not fit the integer a library function wants must mean the same on every runtime.
	/// The plain C# cast does not: x64 gave int.MinValue up to .NET 8, .NET 9 and later saturate, as ARM64
	/// always did. These values are the ones x64 gave, which the Lua 5.2 differential cases record.
	/// </summary>
	[TestFixture]
	public class OutOfRangeIntegerTests
	{
		static DynValue Run(string code)
		{
			return new Script().DoString(code);
		}

		[Test]
		public void OutOfRange_SelectRefusesAnIndexPastTheRange()
		{
			foreach (string n in new[] { "2^31", "3e9", "2^53", "2^63", "1e300", "1/0" })
				Assert.AreEqual(false, Run("return (pcall(select, " + n + ", 1, 2, 3))").Boolean, n);
		}

		[Test]
		public void OutOfRange_StringCharGivesTheSameCharacter()
		{
			foreach (string n in new[] { "2^31", "3e9", "2^32+65", "2^63", "1e300", "1/0" })
				Assert.AreEqual(0, Run("return string.byte(string.char(" + n + "))").Number, n);
		}

		[Test]
		public void OutOfRange_TableUnpackCountsTheSameValues()
		{
			foreach (string n in new[] { "2^63", "2^64", "1e300", "1/0" })
				Assert.AreEqual(4, Run("return select('#', table.unpack({10, 20, 30, 40, 50}, " + n + ", 3))").Number, n);
		}

		[Test]
		public void OutOfRange_TableConcatReadsTheSameRange()
		{
			foreach (string n in new[] { "2^31", "3e9", "2^63", "1e300", "1/0" })
			{
				Assert.AreEqual(false, Run("return (pcall(table.concat, {10, 20, 30}, ',', " + n + ", 3))").Boolean, "start " + n);
				Assert.AreEqual("", Run("return table.concat({10, 20, 30}, ',', 3, " + n + ")").String, "end " + n);
			}
		}

		[Test]
		public void OutOfRange_CallbackArgumentsGiveTheLowestInteger()
		{
			Script script = new Script();
			script.Globals["asint"] = DynValue.NewCallback((ctx, args) => DynValue.NewBoolean(args.AsInt(0, "asint") == int.MinValue));
			script.Globals["aslong"] = DynValue.NewCallback((ctx, args) => DynValue.NewBoolean(args.AsLong(0, "aslong") == long.MinValue));

			foreach (string n in new[] { "2^31", "1e300", "1/0", "-1/0", "0/0" })
				Assert.AreEqual(true, script.DoString("return asint(" + n + ")").Boolean, "AsInt " + n);

			foreach (string n in new[] { "2^63", "1e300", "1/0", "-1/0", "0/0" })
				Assert.AreEqual(true, script.DoString("return aslong(" + n + ")").Boolean, "AsLong " + n);
		}
	}
}
