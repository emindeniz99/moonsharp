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

				-- A comparison whose result is a value, and a negation.
				local lt = setmetatable({}, { __lt = function() return 'yes' end, __unm = function() return 'unm' end })
				local function less(a, b) return a < b end
				local function more(a, b) return a > b end
				local function neg(a) return -a end
				put(less(t.one, t.three)) put(less(t.three, t.one)) put(more(t.three, t.one)) put(less(t.min, t.max))
				put(less(t.one, t.half)) put(less(t.half, t.one)) put(less(t.max, 2^63)) put(less('a', 'b')) put(less(lt, lt))
				put(pcall(less, t.one, t.text)) put((less(two(), t.three)))
				put(neg(t.one)) put(neg(t.min) == t.min) put(neg(t.half)) put(neg(t.text)) put(neg(lt)) put(pcall(neg, {}))
				return table.concat(r, ' ')");

			Assert.AreEqual("integer:4 integer:-2 integer:9 true true integer:1 integer:0 "
				+ "float:3.5 float:1.5 float:7.5 float:5.0 integer:11 integer:-9 integer:100 "
				+ "add sub mul integer:6 integer:4 integer:25 false false "
				+ "true false true true true false true true true false false "
				+ "integer:-1 true float:-2.5 integer:-10 unm false", got);
		}

		[Test]
		public void Lua55_FusedArithmeticOnAnIntegerAndAFloat()
		{
			// Locals and constants, which the fused instructions read where they are.
			string got = Run(@"
				local r = {}
				local function put(v) r[#r + 1] = math.type(v) and math.type(v) .. ':' .. tostring(v) or tostring(v) end
				local i, j, f, g, big, s = 7, -2, 0.5, 4.0, math.maxinteger, '3'
				local m = setmetatable({}, { __add = function() return 'add' end, __pow = function() return 'pow' end,
					__lt = function() return true end })

				put(i + f) put(f + i) put(i - 0.25) put(0.25 - i) put(i * 1.5) put(f * j) put(i / f) put(f / 2) put(i / j)
				put(i % 2.5) put(-7.5 % i) put(f % j) put(j % i) put(i % j) put(j % -5)
				put(i ^ 2) put(2 ^ j) put(i ^ f) put(g ^ 2) put(f ^ g) put(2 ^ 0.5 == math.sqrt(2))
				put(f + g) put(g - f) put(g * g) put(g / f) put(g % 3)
				put(big + 1.0) put(big + 1 == math.mininteger) put(big * 2.0)
				put(i < f) put(f < i) put(i <= 7.0) put(7.0 <= i) put(f <= g) put(g < f)
				put(big < big + 0.0) put(big + 0.0 <= big) put(big <= 2^63) put(2^63 <= big) put(math.mininteger <= -2^63)
				put(i == 7.0) put(g == 4) put(f == 0)
				local e53, f53, nan = 1 << 53, 2^53, 0/0
				put(e53 + 1 < f53) put(e53 + 1 <= f53) put(f53 < e53 + 1) put(e53 < f53) put(e53 <= f53) put(e53 - 1 < f53)
				put(-e53 - 1 < -f53) put(-f53 < -e53 + 1) put(i < nan) put(nan <= i) put(i < math.huge) put(-math.huge < big)
				put(big < math.huge) put(f < 1) put(1 <= f) put(0 < f) put(f < 9007199254740993) put(9007199254740993 <= f53)
				put(s + i) put(i * s) put(s ^ 2) put(s + f)
				put(m + i) put(i + m) put(m ^ 2) put(m < m)
				put(pcall(function() return i + nil end)) put(pcall(function() return {} ^ 2 end))
				put(pcall(function() return i < s end)) put(pcall(function() return i % 0 end)) put(i % 0.0 ~= i % 0.0)
				return table.concat(r, ' ')");

			Assert.AreEqual("float:7.5 float:7.5 float:6.75 float:-6.75 float:10.5 float:-1.0 float:14.0 float:0.25 float:-3.5 "
				+ "float:2.0 float:6.5 float:-1.5 integer:5 integer:-1 integer:-2 "
				+ "float:49.0 float:0.25 float:2.6457513110645907 float:16.0 float:0.0625 true "
				+ "float:4.5 float:3.5 float:16.0 float:8.0 float:1.0 "
				+ "float:9.2233720368547758e+18 true float:1.8446744073709552e+19 "
				+ "false true true true true false "
				+ "true false true false true "
				+ "true true false "
				+ "false false true false true true true true false false true true "
				+ "true true false true true false "
				+ "integer:10 integer:21 float:9.0 float:3.5 "
				+ "add add pow true "
				+ "false false false false true", got);
		}

		[Test]
		public void Lua55_IntegerKeysOfATable()
		{
			string got = Run(@"
				local r = {}
				local function put(v) r[#r + 1] = tostring(v) end

				local t = {}
				for j = 1, 5 do t[#t + 1] = j * 10 end
				put(table.concat(t, ',')) put(#t)

				-- A metatable still sees each new key, and only those.
				local log = {}
				local p = setmetatable({}, { __newindex = function(t, k, v) log[#log + 1] = math.type(k) .. ':' .. k rawset(t, k, v) end })
				p[1] = 'a' p[1] = 'b' p[2] = 'c' p[#p + 1] = 'd'
				put(table.concat(log, ',')) put(p[1] .. p[2] .. p[3])

				-- Keys outside the array part and outside what an int or a float holds.
				local b = {}
				local k53, k31 = 1 << 53, 1 << 31
				b[math.maxinteger] = 1 b[k53] = 2 b[k53 + 1] = 3 b[0] = 4 b[-1] = 5 b[k31] = 6 b[3] = 7 b[-k31 - 1] = 8
				put(b[math.maxinteger]) put(b[k53]) put(b[2^53]) put(b[k53 + 1]) put(b[0]) put(b[-1]) put(b[k31])
				put(b[2147483648.0]) put(b[3.0]) put(b[-2147483649.0]) put(b[math.mininteger]) put(b[2^63]) put(#b)
				b[3] = nil b[k31] = nil
				put(b[3]) put(b[k31]) put(rawlen(b))

				local g = { { 1, 2, 3 }, { 4, 5, 6 } }
				local y = 2
				put(g[y][3]) put(g[y][4]) put(g[1][y])
				return table.concat(r, ' ')");

			Assert.AreEqual("10,20,30,40,50 5 integer:1,integer:2,integer:3 bcd "
				+ "1 2 2 3 4 5 6 6 7 8 nil nil 0 nil nil 0 6 nil 2", got);
		}
	}
}
