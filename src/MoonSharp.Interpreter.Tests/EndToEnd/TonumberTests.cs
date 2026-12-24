using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Fork tests for tonumber(e, base). The upstream implementation delegated to
	/// Convert.ToUInt32, which let raw CLR FormatException/OverflowException escape the
	/// interpreter on unparseable or oversized input instead of returning nil per Lua
	/// semantics — a host-crash primitive when tonumber is fed untrusted strings.
	/// </summary>
	[TestFixture]
	public class TonumberTests
	{
		private static DynValue Run(string code) { return Script.RunString(code); }
		private static double Num(string code) { return Run(code).Number; }
		private static bool IsNil(string code) { return Run(code).IsNil(); }

		[Lua52]
		[Test]
		public void Numerals_LiteralTonumberAndArithmeticAgreeOnEveryRuntime()
		{
			CheckNumeral("1e999", double.PositiveInfinity); // Mono: "malformed number", and nil from tonumber
			CheckNumeral("1.7976931348623157e308", double.MaxValue);
			CheckNumeral("1e-999", 0.0);
			CheckNumeral("0x1ffffffffffffffff", 36893488147419103232.0); // was malformed above 64 bits
			CheckNumeral("0x1p99999999999", double.PositiveInfinity); // threw an OverflowException through load
			CheckNumeral("0x0p99999999999", 0.0);
			CheckNumeral("0x10p-1078", double.Epsilon);
			CheckNumeral("0x20000000000001", 9007199254740992.0); // halfway between two doubles: the even one
			CheckNumeral("0x2000000000000100001", 9007199254740994.0 * 1048576); // just above halfway
		}

		private static void CheckNumeral(string numeral, double expected)
		{
			DynValue r = Run("return " + numeral + ", tonumber('" + numeral + "'), '" + numeral + "' + 0, tonumber('-" + numeral + "')");

			Assert.AreEqual(expected, r.Tuple[0].Number, numeral + " as a literal");
			Assert.AreEqual(expected, r.Tuple[1].Number, numeral + " with tonumber");
			Assert.AreEqual(expected, r.Tuple[2].Number, numeral + " in arithmetic");
			Assert.AreEqual(1 / -expected, 1 / r.Tuple[3].Number, "-" + numeral); // tells -0 from 0
		}

		[Test]
		public void Tonumber_WithBase_NullBackedStringReturnsNilNotCrash()
		{
			// A host can hand the interpreter a string DynValue wrapping a null
			// (DynValue.NewString(null)). Feeding it to tonumber(x, base) must yield nil,
			// not a raw NullReferenceException escaping into the host.
			Script s = new Script();
			s.Globals.Set("x", DynValue.NewString((string)null));
			DynValue r = s.DoString("return tonumber(x, 16)");
			Assert.IsTrue(r.IsNil());
		}

		[Test]
		public void Tonumber_WithBase_ParsesValidNumerals()
		{
			Assert.AreEqual(255.0, Num("return tonumber('ff', 16)"));
			Assert.AreEqual(255.0, Num("return tonumber('FF', 16)"));
			Assert.AreEqual(2.0, Num("return tonumber('10', 2)"));
			Assert.AreEqual(511.0, Num("return tonumber('777', 8)"));
			Assert.AreEqual(123.0, Num("return tonumber('123', 10)"));
			Assert.AreEqual(15.0, Num("return tonumber('120', 3)"));
			Assert.AreEqual(71.0, Num("return tonumber('78', 9)"));
		}

		[Test]
		public void Tonumber_WithBase_SupportsBasesUpTo36()
		{
			Assert.AreEqual(35.0, Num("return tonumber('z', 36)"));
			Assert.AreEqual(1295.0, Num("return tonumber('zz', 36)"));
			Assert.AreEqual(19.0, Num("return tonumber('j', 20)"));
		}

		[Test]
		public void Tonumber_WithBase_HandlesSignAndWhitespace()
		{
			Assert.AreEqual(-255.0, Num("return tonumber('-ff', 16)"));
			Assert.AreEqual(16.0, Num("return tonumber('+10', 16)"));
			Assert.AreEqual(16.0, Num("return tonumber('  10  ', 16)"));
			Assert.AreEqual(-5.0, Num("return tonumber(' -101 ', 2)"));
			Assert.AreEqual(5.0, Num("return tonumber(' +101 ', 2)"));
		}

		[Lua52]
		[Test]
		public void Tonumber_WithBase_CoercesNumberFirstArgument()
		{
			Assert.AreEqual(5.0, Num("return tonumber(101, 2)"));
		}

		[Test]
		public void Tonumber_WithBase_ReturnsNilOnUnparseableInput()
		{
			// These previously escaped as a raw .NET FormatException.
			Assert.IsTrue(IsNil("return tonumber('zz', 16)"));
			Assert.IsTrue(IsNil("return tonumber('not hex!', 16)"));
			Assert.IsTrue(IsNil("return tonumber('0x10', 16)")); // '0x' prefix is not a hex digit in Lua
			Assert.IsTrue(IsNil("return tonumber('12.5', 10)"));
			Assert.IsTrue(IsNil("return tonumber('1 2', 16)"));
			Assert.IsTrue(IsNil("return tonumber('', 16)"));
			Assert.IsTrue(IsNil("return tonumber('   ', 16)"));
			Assert.IsTrue(IsNil("return tonumber('-', 16)"));
			Assert.IsTrue(IsNil("return tonumber('+', 16)")); // a bare sign is not a numeral
		}

		[Test]
		public void Tonumber_WithBase_ReturnsNilOnDigitOutOfBase()
		{
			// Previously raised ScriptRuntimeException 'invalid character' for bases 3-9.
			Assert.IsTrue(IsNil("return tonumber('2', 2)"));
			Assert.IsTrue(IsNil("return tonumber('9', 8)"));
			Assert.IsTrue(IsNil("return tonumber('17', 6)"));
			Assert.IsTrue(IsNil("return tonumber('ff', 10)"));
		}

		[Lua52]
		[Test]
		public void Tonumber_WithBase_LargeValuesDoNotThrow()
		{
			// Previously escaped as a raw .NET OverflowException (> uint.MaxValue).
			DynValue v = Run("return tonumber(string.rep('f', 20), 16)");
			Assert.AreEqual(DataType.Number, v.Type);
			Assert.Greater(v.Number, 1e23);
		}

		[Test]
		public void Tonumber_WithBase_OutOfRangeBaseStillRaises()
		{
			Assert.Throws<ScriptRuntimeException>(() => Run("return tonumber('10', 1)"));
			Assert.Throws<ScriptRuntimeException>(() => Run("return tonumber('10', 37)"));
			Assert.Throws<ScriptRuntimeException>(() => Run("return tonumber('10', 200)"));
		}

		[Test]
		public void Tonumber_WithBase_BadInputReturnsNilNotCrash()
		{
			// A script must be able to branch on bad input (nil) rather than have the
			// call escape as a CLR exception into the embedding host.
			DynValue v = Run(@"
				local ok = tonumber('deadbeef', 16)
				local bad = tonumber('DEAD BEEF QUOTE', 16)
				return ok ~= nil and bad == nil
			");
			Assert.IsTrue(v.Boolean);
		}

		// DynValue.NewString(null) made a string value without a string: a key of a constructor, t[k], rawset,
		// # and others ended with a NullReferenceException in the host. It is the empty string now.
		[Test]
		public void NullBackedString_IsTheEmptyString()
		{
			DynValue k = DynValue.NewString((string)null);
			Assert.AreEqual("", k.String);

			Script s = new Script(CoreModules.Preset_Complete);

			DynValue r = s.Call(s.LoadString(@"
				local k = ...
				local c = {[k] = 1, x = 2}
				local t = {}
				t[k] = 3
				local u = {}
				rawset(u, k, 4)
				return c[''], t[k], next(u), #k, k == '', k .. 'a', type(k), tostring(k), string.len(k), k < 'a'"), k);

			Assert.AreEqual("1|3||0|true|a|string||0|true",
				string.Join("|", System.Linq.Enumerable.Select(r.Tuple, v => v.ToPrintString())));
		}
	}
}
