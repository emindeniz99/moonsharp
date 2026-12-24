using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// The short paths of the instruction loop for a Lua 5.5 chunk give what the long ones give.
	/// </summary>
	[TestFixture]
	public class Lua55ShortPathTests
	{
		static string Run(string code)
		{
			Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			return script.DoString(code).String;
		}

		[Test]
		public void Lua55_ArithmeticOnTwoValuesOfTheStack()
		{
			// Fields, so that neither operand is a local or a constant.
			string got = Run(@"
				local t = { max = math.maxinteger, min = math.mininteger, one = 1, three = 3, half = 2.5, text = '10',
					meta = setmetatable({}, { __add = function() return 'add' end, __sub = function() return 'sub' end,
						__mul = function() return 'mul' end }) }
				local function two() return 5, 6 end
				local r = {}
				local function put(v) r[#r + 1] = math.type(v) and math.type(v) .. ':' .. tostring(v) or tostring(v) end

				put(t.one + t.three) put(t.one - t.three) put(t.three * t.three)
				put(t.max + t.one == t.min) put(t.min - t.one == t.max) put(t.max * t.max) put(t.min * t.min)
				put(t.one + t.half) put(t.half - t.one) put(t.three * t.half) put(t.half + t.half)
				put(t.text + t.one) put(t.one - t.text) put(t.text * t.text)
				put(t.meta + t.one) put(t.one - t.meta) put(t.meta * t.meta)
				put(t.one + two()) put(two() - t.one) put(two() * two())
				put(pcall(function() return t.one + t.none end)) put(pcall(function() return t.text * t.meta.x end))
				return table.concat(r, ' ')");

			Assert.AreEqual("integer:4 integer:-2 integer:9 true true integer:1 integer:0 "
				+ "float:3.5 float:1.5 float:7.5 float:5.0 integer:11 integer:-9 integer:100 "
				+ "add sub mul integer:6 integer:4 integer:25 false false", got);
		}
	}
}
