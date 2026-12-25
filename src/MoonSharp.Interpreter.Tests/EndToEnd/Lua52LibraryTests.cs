using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Differences that random calls of the standard library showed between MoonSharp and Lua 5.2.4
	/// (src/DevTools/Research/Lua52/programs/library.py), each cut down. Every expected value is what lua5.2 gives
	/// for the same script, unless a comment says otherwise.
	/// </summary>
	[TestFixture]
	[Lua52]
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

		// Math.Pow of Unity's Mono and IL2CPP gives nan or 0 here. The names keep the compiler from computing it.
		[Test]
		public void Power_OfNanInfinityAndMinusZeroIsThatOfC()
		{
			Check("1 1 1 1 1|-inf -inf inf -inf|1 1 1 -inf|nan nan inf 0", @"
				local nan, inf, one, zero = 0/0, 1/0, 1, -0.0
				local function s(x) return x ~= x and 'nan' or x end
				put(one ^ nan, nan ^ 0, nan ^ zero, (-one) ^ inf, (-one) ^ -inf)
				put(1 / zero ^ 1, 1 / zero ^ 3, 1 / zero ^ 2, 1 / (-inf) ^ -3)
				put(math.pow and math.pow(one, nan) or 1, math.pow and math.pow(nan, 0) or 1, 1 ^ nan, 1 / zero ^ one)
				put(s(nan ^ 1), s((-one) ^ 0.5), zero ^ -2, (-inf) ^ -2)");
		}

		// x ^ 2 is x * x, as in real Lua since 5.4: the exact square rounded once, and no call of pow.
		[Test]
		public void Power_OfTwoIsTheProduct()
		{
			Check("true|inf inf inf 0", @"
				local same, two, minus = true, 2, -1
				for i = 1, 2000 do
					local x = i * 0.1234567 - 100 / 3
					same = same and x ^ 2 == x * x and x ^ two == x * x
				end
				put(same)
				put((minus / 0) ^ 2, 1e200 ^ two, 1 / (minus * 0.0) ^ 2, 1e-200 ^ two)");
		}

		// The exponent was rounded, not cut; 2^exponent was computed first, so 0 * 2^1731 was nan and
		// 2^1000 * 2^-1080 was 0.
		[Test]
		public void Ldexp_CutsTheExponentAndScalesInSteps()
		{
			Check("4 7|0 -0 inf|8.2718061255302767e-25|8.9884656743115795e+307 inf|4.9406564584124654e-324 0|-1 3 3|1.7268207497225579e-308", @"
				put(math.ldexp(1, 2.9), math.ldexp(7, -0.9))
				put(math.ldexp(0, 1731), math.ldexp(-0, 2^31 - 1), math.ldexp(1/0, -5000))
				put(math.ldexp(2^1000, -1080))
				put(math.ldexp(5e-324, 2097), math.ldexp(5e-324, 2200))
				put(math.ldexp(1, -1074), math.ldexp(1, -1075))
				put(math.ldexp(-1, 1/0), math.ldexp(3, 0/0), math.ldexp(3, 2^32))
				put(math.ldexp(0x.C6AcbfEe77C0Cp0, -1022))");
		}

		// Positions beyond 32 bits: concat cast them as C# does, which depends on the processor.
		[Test]
		public void TablePositions_KeepTheirLow32Bits()
		{
			Check("1,2||invalid value (nil) at index 0 in table for 'concat'|invalid value (nil) at index 0 in table for 'concat'|2 2|0", @"
				local function L(n) return setmetatable({ 1, 2, 3 }, { __len = function() return n end }) end
				put(table.concat(L(2^32 + 2), ','))
				put(table.concat({ 1, 2 }, ',', 1e16))
				fail(table.concat, { 1 }, ',', 0/0)
				fail(table.concat, { 1 }, ',', 1/0, 1)
				put(table.remove(L(2^32 + 2)), select('#', table.unpack(L(2^32 + 2))))
				put(select('#', table.unpack(L(1/0))))");
		}

		// With two arguments insert does not check the position, which only a __len below 0 can make wrong.
		[Test]
		public void TableInsert_AppendsForANegativeLength()
		{
			Check("nil x|bad argument #2 to 'table.insert' (position out of bounds)", @"
				local t = setmetatable({ 1 }, { __len = function() return -3 end })
				table.insert(t, 'x')
				put(t[2], t[-2])
				fail(table.insert, t, -2, 'y')");
		}

		// A count beyond 2^63 became the most negative integer, and gsub replaced nothing.
		[Test]
		public void Gsub_ReplacesEverythingForAHugeCount()
		{
			Check("bbb 3|bbb 3|bbb 3|aaa 0", @"
				put(('aaa'):gsub('a', 'b', math.huge))
				put(('aaa'):gsub('a', 'b', 1e30))
				put(('aaa'):gsub('a', 'b', '1e30'))
				put(('aaa'):gsub('a', 'b', 0))");
		}

		// A missing argument was taken for nil.
		[Test]
		public void RawFunctions_NeedTheirArguments()
		{
			Check("bad argument #1 to 'rawequal' (value expected)|bad argument #2 to 'rawequal' (value expected)|" +
				"bad argument #2 to 'rawget' (value expected)|bad argument #2 to 'rawset' (value expected)|" +
				"bad argument #3 to 'rawset' (value expected)|bad argument #2 to 'setmetatable' (nil or table expected)|" +
				"bad argument #2 to 'setmetatable' (nil or table expected)|bad argument #1 to 'getmetatable' (value expected)|true nil nil", @"
				fail(rawequal)
				fail(rawequal, 1)
				fail(rawget, {})
				fail(rawset, {})
				fail(rawset, {}, 1)
				fail(setmetatable, {})
				fail(setmetatable, setmetatable({}, { __metatable = 1 }), 1)
				fail(getmetatable)
				put(rawequal(nil, nil), rawget({}, nil), getmetatable(setmetatable({}, nil)))");
		}
	}
}
