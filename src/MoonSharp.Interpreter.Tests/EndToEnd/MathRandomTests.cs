using System;
using System.Reflection;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// math.random gives the same sequence for the same seed on every runtime. The expected numbers do not come
	/// from this implementation: the generator's are those of its authors' C code, the sequences those of Lua 5.4,
	/// which uses the same generator. src/Hosting/fixtures/numbers.suite.json checks sequences on every host.
	/// </summary>
	[TestFixture]
	public class MathRandomTests
	{
		static string Run(string source)
		{
			return new Script().DoString(source).CastToString();
		}

		// Prints whole numbers with every digit.
		const string Show = "local function show(...) local t = { ... } for i = 1, #t do t[i] = string.format('%.0f', t[i]) end return table.concat(t, ' ') end\n";

		// The first ten outputs of xoshiro256starstar.c for the state { 1, 2, 3, 4 }, as rand_xoshiro and other
		// ports publish them.
		[Test]
		public void MathRandom_GeneratorMatchesReferenceImplementation()
		{
			const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
			Type type = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.CoreLib.Xoshiro256", true);
			object generator = Activator.CreateInstance(type, true);

			for (int i = 0; i < 4; i++)
				type.GetField("m_S" + i, flags).SetValue(generator, (ulong)(i + 1));

			ulong[] expected =
			{
				11520, 0, 1509978240, 1215971899390074240, 1216172134540287360, 607988272756665600,
				16172922978634559625, 8476171486693032832, 10595114339597558777, 2904607092377533576,
			};

			foreach (ulong e in expected)
				Assert.AreEqual(e, (ulong)type.GetMethod("Next", flags).Invoke(generator, null));
		}

		static void AssertSequence(string seed, string expected)
		{
			Assert.AreEqual(expected, Run(Show + "math.randomseed(" + seed + @")
				local r = math.random
				return show(r() * 2^53, r() * 2^53, r(6), r(6), r(6), r(6), r(6), r(6), r(6), r(6),
					r(1, 100), r(1, 100), r(1, 100), r(1, 100), r(1, 100),
					r(-10, 10), r(7, 7), r(-2^31, 2^31 - 1), r(3 * 2^50), r(0, 2^53))"), seed);
		}

		// Lua 5.4.0 and 5.4.8 print the same (there the seeds and bounds must be integers). randomseed(42) followed
		// by random() is 0.93079..., the first number times 2^53.
		[Test]
		public void MathRandom_SequencesAreThoseOfLua54()
		{
			AssertSequence("0", "2223984158897798 2115154101562300 4 6 5 1 1 1 6 3 35 72 32 36 4 -5 7 1436983431 66098321807600 598504266623044");
			AssertSequence("1", "7346161964372849 8886300180701736 2 5 6 1 4 6 5 3 5 77 83 87 55 8 7 1241970440 2734092832329077 7432988412801014");
			AssertSequence("42", "8384010756341838 4069307601612554 4 6 6 2 1 3 1 1 63 97 10 45 38 -2 7 1276575898 2299093914893254 841699356570796");
			AssertSequence("-1", "5817642212979808 8422952789727053 4 1 6 5 6 4 6 5 21 7 42 99 70 1 7 1895765311 1631098421317683 3193630653278382");
			AssertSequence("1766361600", "4195326588558363 3456843453046266 6 2 4 5 2 5 4 4 65 57 54 57 46 10 7 703246069 320071062420498 858135308448913");
			AssertSequence("2^53", "1550317171087786 7263603432259436 4 5 5 4 2 1 5 6 68 71 31 7 14 1 7 1592605146 1302604063168922 5238593162718920");
			AssertSequence("-2^63", "2459013461043664 2428706057004518 5 3 4 2 6 4 3 5 46 13 28 96 61 -3 7 -1304255578 2033741599705623 5246288772510019");
		}

		// Lua 5.4 refuses these seeds. Their sequences are fixed here so that no runtime's cast from double decides
		// them: before, 0.5 and 0 were one seed, and so were nan, the infinities and everything past 2^31 on x64.
		[Lua52]
		[Test]
		public void MathRandom_SeedsThatAreNoIntegerAreDefined()
		{
			Assert.AreEqual("3999011049963788 40554719629592 1783289193087339 5317643343080835 5451057922389 1243454569748765 6292215613549102 4307853940616284 4307853940616284", Run(Show + @"
				local t = {}
				for i, seed in ipairs { 0.5, -0.5, 1.5, 1e300, 2^63, 1/0, -1/0, 0/0, -(0/0) } do
					math.randomseed(seed)
					t[i] = show(math.random(2^53))
				end
				return table.concat(t, ' ')"));

			// Zero has one sequence, whatever its sign, and a numeric string counts as its number.
			Assert.AreEqual("true true", Run(Show + @"
				local function first(seed) math.randomseed(seed) return math.random() end
				return tostring(first(0) == first(-0.0)) .. ' ' .. tostring(first('42') == first(42))"));
		}

		[Lua52]
		[Test]
		public void MathRandom_RangeResultsIncludeBothBoundsAndNothingElse()
		{
			Assert.AreEqual("1 2 3 4 5 6|-2 -1 0 1|1 2 3|1.5 2.5 3.5|0.5|1", Run(@"
				math.randomseed(1)
				local function values(...)
					local seen, list = {}, {}
					for i = 1, 500 do local r = math.random(...) if not seen[r] then seen[r] = true list[#list + 1] = r end end
					table.sort(list)
					return table.concat(list, ' ')
				end
				return table.concat({ values(6), values(-2, 1), values(3.9), values(1.5, 3.9), values(0.5, 1.4), values(1) }, '|')"));
		}

		// Bounds went through a cast to int: random(1, 2^40) and random(2^53, 2^54) returned negative numbers.
		[Lua52]
		[Test]
		public void MathRandom_WideRangesStayInside()
		{
			Assert.AreEqual("ok", Run(@"
				math.randomseed(1)
				local max = 1.7976931348623157e308
				for _, p in ipairs { { 1, 2^40 }, { 0, 2^53 }, { -2^53, 2^53 }, { 2^53, 2^54 }, { -2^63, 2^63 }, { 0, 1e300 }, { -max, max },
						{ max, max }, { 5e-324, max }, { 0, 5e-324 }, { 1 - 2^53, 0.9 }, { 0.1, 0.7 + 2^52 },
						{ 1, 1/0 }, { -1/0, 1 }, { -1/0, 1/0 }, { 1/0, 1/0 } } do
					local lower, upper, low, high = p[1], p[2], 0, 0
					for i = 1, 200 do
						local r = math.random(lower, upper)
						if not (r >= lower and r <= upper) then return ('%g..%g: %.17g'):format(lower, upper, r) end
						if r / 2 < lower / 4 + upper / 4 then low = low + 1 else high = high + 1 end
					end
					-- Both halves come up.
					if upper - lower >= 2^40 and lower >= -max and upper <= max and (low < 50 or high < 50) then return ('%g..%g: %d, %d'):format(lower, upper, low, high) end
				end
				return 'ok'"));
		}

		[Lua52]
		[Test]
		public void MathRandom_ArgumentsAndResultsAreThoseOfLua52()
		{
			Assert.AreEqual("bad argument #1 to 'math.random' (interval is empty)|bad argument #1 to 'math.random' (interval is empty)"
				+ "|bad argument #2 to 'math.random' (interval is empty)|bad argument #2 to 'math.random' (interval is empty)"
				+ "|bad argument #2 to 'math.random' (interval is empty)|wrong number of arguments|0"
				+ "|bad argument #1 to 'math.random' (number expected, got nil)|bad argument #1 to 'math.random' (number expected, got nil)"
				+ "|bad argument #2 to 'math.random' (number expected, got nil)", Run(@"
				local function err(...) return (select(2, pcall(math.random, ...))) end
				return table.concat({ err(0), err(0/0), err(2, 1), err(0/0, 1), err(1, 0/0), err(1, 2, 3), select('#', math.randomseed(1)),
					err(nil), err(nil, 5), err(5, nil) }, '|')"));
		}

		[Test]
		public void MathRandom_UnseededScriptsDiffer()
		{
			const string draw = "return math.random()";
			Assert.AreNotEqual(new Script().DoString(draw).Number, new Script().DoString(draw).Number);
		}
	}
}
