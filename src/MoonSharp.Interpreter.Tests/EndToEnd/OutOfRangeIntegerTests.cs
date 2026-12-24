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

		[Lua52]
		[Test]
		public void OutOfRange_SelectRefusesAnIndexPastTheRange()
		{
			foreach (string n in new[] { "2^31", "3e9", "2^53", "2^63", "1e300", "1/0" })
				Assert.AreEqual(false, Run("return (pcall(select, " + n + ", 1, 2, 3))").Boolean, n);
		}

		[Lua52]
		[Test]
		public void OutOfRange_StringCharGivesTheSameCharacter()
		{
			foreach (string n in new[] { "2^31", "3e9", "2^32+65", "2^63", "1e300", "1/0" })
				Assert.AreEqual(0, Run("return string.byte(string.char(" + n + "))").Number, n);
		}

		[Lua52]
		[Test]
		public void OutOfRange_TableUnpackCountsTheSameValues()
		{
			foreach (string n in new[] { "2^63", "2^64", "1e300", "1/0" })
				Assert.AreEqual(4, Run("return select('#', table.unpack({10, 20, 30, 40, 50}, " + n + ", 3))").Number, n);
		}

		[Lua52]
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
		[Lua52]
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

		[Test]
		public void OutOfRange_TheIteratorOfIpairsGoesOnAtTheSameIndex()
		{
			// The lowest integer plus one: where x64 went on. A script can call the iterator with any number,
			// and so can a for loop with an initial value of its own.
			const string setup = "local t = { 10, 20 } t[-2147483647] = 'low' local f = ipairs(t) ";

			foreach (string n in new[] { "2^31", "3e9", "2^53", "2^63", "1e300", "1/0", "-1/0", "0/0", "-2^40" })
			{
				Assert.AreEqual("low", Run(setup + "return (select(2, f(t, " + n + ")))").String, "call " + n);
				Assert.AreEqual("low", Run(setup + "for i, v in f, t, " + n + " do return v end").String, "for " + n);
				Assert.AreEqual("low", Run(setup + "local function g() for i, v in ipairs(t), t, " + n + " do return v end end return g()").String, "ipairs " + n);
			}
		}

		[System.Flags]
		public enum WideFlags : ulong { Low = 1, High = 0x8000000000000000 }

		[System.Flags]
		public enum SignedWideFlags : long { Low = 1, Top = 0x4000000000000000, Sign = long.MinValue }

		[Test]
		public void OutOfRange_EnumFlagsReadANumberTheSameWay()
		{
			UserData.RegisterType<WideFlags>();
			UserData.RegisterType<SignedWideFlags>();

			try
			{
				Script script = new Script();
				script.Globals["U"] = typeof(WideFlags);
				script.Globals["S"] = typeof(SignedWideFlags);

				// A negative number is its bits (-1 is every flag); 2^64 and above, and nan, are no flag.
				string[][] unsigned =
				{
					new[] { "-1", "true", "true" }, new[] { "-2", "false", "true" }, new[] { "-1e300", "false", "true" },
					new[] { "-1/0", "false", "true" }, new[] { "2^63", "false", "true" }, new[] { "2^63 + 2^62", "false", "true" },
					new[] { "2^64", "false", "false" }, new[] { "1e300", "false", "false" }, new[] { "1/0", "false", "false" },
					new[] { "0/0", "false", "false" },
				};

				foreach (string[] c in unsigned)
				{
					Assert.AreEqual(c[1], script.DoString("return tostring(U.hasAll(" + c[0] + ", U.Low))").String, "low bit of " + c[0]);
					Assert.AreEqual(c[2], script.DoString("return tostring(U.hasAll(" + c[0] + ", U.High))").String, "high bit of " + c[0]);
				}

				// Past the range of a long, and nan: the lowest long, which is the sign bit alone.
				foreach (string n in new[] { "2^63", "1e300", "1/0", "-1/0", "-1e300", "0/0" })
				{
					Assert.AreEqual("true", script.DoString("return tostring(S.hasAll(" + n + ", S.Sign))").String, "sign bit of " + n);
					Assert.AreEqual("false", script.DoString("return tostring(S.hasAny(" + n + ", S.Top))").String, "top bit of " + n);
					Assert.AreEqual("false", script.DoString("return tostring(S.hasAny(" + n + ", S.Low))").String, "low bit of " + n);
				}
			}
			finally
			{
				UserData.UnregisterType<WideFlags>();
				UserData.UnregisterType<SignedWideFlags>();
			}
		}

		[Test]
		public void OutOfRange_ArrayIndexIsRefused()
		{
			Script script = new Script();
			script.Globals["a"] = UserData.Create(new int[] { 10, 20 }, new Interop.StandardUserDataDescriptor(typeof(int[]), InteropAccessMode.Reflection));

			// The plain cast gives 0 for NaN on .NET 9 and ARM64, which is an element.
			foreach (string n in new[] { "2^31", "2^32", "1e300", "1/0", "-1/0", "0/0" })
			{
				string expected = "array index out of range (" + int.MinValue + ")";
				Assert.AreEqual(expected, script.DoString("return select(2, pcall(function() return a[" + n + "] end)):match(': (.*)')").String, "read " + n);
				Assert.AreEqual(expected, script.DoString("return select(2, pcall(function() a[" + n + "] = 1 end)):match(': (.*)')").String, "write " + n);
			}
		}
	}
}
