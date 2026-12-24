using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Differences that random calls of the standard library showed between MoonSharp and Lua 5.2.4
	/// (src/DevTools/Research/Lua52/programs/library.py), each cut down. Every expected value is what lua5.2 gives
	/// for the same script, unless a comment says otherwise.
	/// </summary>
	[TestFixture]
	public class Lua52LibraryTests
	{
		// put(...) writes its arguments, numbers with every digit; fail(f, ...) writes the message of an error.
		static void Check(string expected, string code)
		{
			Assert.AreEqual(expected, new Script(CoreModules.Preset_Complete).DoString(@"
				local out = {}
				local function put(...)
					local t = table.pack(...)
					for i = 1, t.n do t[i] = type(t[i]) == 'number' and string.format('%.17g', t[i]) or tostring(t[i]) end
					out[#out + 1] = table.concat(t, ' ')
				end
				local function fail(...) out[#out + 1] = select(2, pcall(...)) end
				" + code + "\nreturn table.concat(out, '|')").String);
		}

		// The level went into the stack trace as a fraction: pcall(error, 'm', 5e-324) ended the host with an
		// IndexOutOfRangeException. Lua cuts the fraction, and level 0 adds no position and leaves a number as it is.
		[Test]
		public void Error_CutsTheFractionOfItsLevel()
		{
			Check("m|m|m|m number number", @"
				fail(error, 'm', 5e-324)
				fail(error, 'm', 0.5)
				fail(function() error('m', 0.9) end)
				put('m', type(select(2, pcall(error, 5, 0.5))), type(select(2, pcall(error, 5, 1/0))))");
		}

		// .NET and Mono read a numeral as 0 or infinity when its exponent is beyond 1000, whatever its digits are.
		[Test]
		public void Numerals_WithALongExponent()
		{
			Check("3.3333333333333336e-291|0.14999999999999999 1.5000000000000001e+299|1|-1|1|0.14999999999999999|0 0|inf|1 1", @"
				put(tonumber(string.rep('3', 760) .. 'e-1050'))
				put(tonumber('0.' .. string.rep('0', 1100) .. '15e1100'), tonumber('.' .. string.rep('0', 9990) .. '15e+10290'))
				put(tonumber('1' .. string.rep('0', 2000) .. 'e-2000'))
				put(tonumber(' -1' .. string.rep('0', 9990) .. '.0e-9990 '))
				put(('1' .. string.rep('0', 150000) .. 'e-150000') + 0)
				put(load('return .' .. string.rep('0', 20000) .. '15e20000')())
				put(tonumber('0e99999999999'), tonumber('1e-99999999999'))
				put(tonumber('1e99999999999'))
				put(tonumber('0x1' .. string.rep('0', 30000) .. 'p-120000'), tonumber('0x.' .. string.rep('0', 30000) .. '1p120004'))");
		}

		// A result below 2^-1022 was rounded twice, first to 53 bits and then to the bits that are left there.
		[Test]
		public void HexadecimalNumerals_RoundOnceBelowTheNormalNumbers()
		{
			Check("1.7268207497225584e-308|1.9762625833649862e-323|2.2250738585072014e-308|4.9406564584124654e-324|0|4.9406564584124654e-324", @"
				put(0x.C6AcbfEe77C0CAfEeb9Ap-1022)
				put(0x3.8000000000000001p-1074)
				put(0x3ffffffffffffep-1076)
				put(0x4000000000000001p-1137)
				put(0x4000000000000000p-1137)
				put(0x.8000000000000001p-1074)");
		}

		// The base-n form took Unicode spaces, such as the no-break space, for spaces around the digits.
		[Test]
		public void ToNumber_WithABase_SkipsOnlyLuaSpaces()
		{
			Check("nil nil 7 10", @"put(tonumber('\1607', 10), tonumber('7\133', 10), tonumber(' \t\n\v\f\r7 \n', 10), tonumber('A\v', 16))");
		}

		// The spaces after \z were skipped twice, and the second time an escape such as \n did not end them.
		[Test]
		public void EscapeZ_SkipsOnlyTheSpacesInTheSource()
		{
			Check("A\n b|\t x|a", @"
				put('\065\z   \n \z   b')
				put('\z
					\t x')
				put('\z  \z  a')");
		}

		// A long string or comment ended at a NUL character with 'unfinished long string'.
		[Test]
		public void LongStringsAndComments_HoldNulCharacters()
		{
			Check("a\0b 3|2", @"
				local s = load('return [[a\0b]]')()
				put(s, #s)
				put(load('return --[==[ \0 ]==] 2')())");
		}
	}
}
