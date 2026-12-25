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

		[Test]
		public void Lua55_AFusedInstructionThatMetFloatsStillKnowsIntegers()
		{
			// One instruction each, fed integers, floats, both, strings and tables in turn, and again.
			string got = Run(@"
				local r = {}
				local function put(v) r[#r + 1] = math.type(v) and math.type(v) .. ':' .. tostring(v) or tostring(v) end
				local function add(a, b) local c = a + b return c end
				local function sub(a, b) local c = a - b return c end
				local function mul(a, b) local c = a * b return c end
				local function div(a, b) local c = a / b return c end
				local function pow(a, b) local c = a ^ b return c end
				local function mod(a, b) local c = a % b return c end
				local function lt(a, b) if a < b then return 'lt' end return 'ge' end
				local function le(a, b) if a <= b then return 'le' end return 'gt' end
				local m = setmetatable({}, { __add = function() return 'add' end, __lt = function() return true end,
					__le = function() return false end })
				local big = math.maxinteger

				for round = 1, 3 do
					put(add(1, 2)) put(add(1.5, 2.5)) put(add(1.5, 2.5)) put(add(1, 2)) put(add(1, 2.5)) put(add(big, 1) == math.mininteger)
					put(add('1', 2)) put(add(m, 1)) put(add(0.5, 0.25)) put(add(3, 4))
					put(sub(5, 7)) put(sub(5.5, 7)) put(sub(5.5, 0.5)) put(sub(5, 7))
					put(mul(3, 4)) put(mul(0.5, 4.0)) put(mul(big, 2)) put(mul(0.5, 3))
					put(div(7, 2)) put(div(7.0, 2.0)) put(div(8, 2)) put(pow(2, 10)) put(pow(2.0, 0.5) == math.sqrt(2)) put(pow(2, 3))
					put(mod(7, 3)) put(mod(7.5, 2.0)) put(mod(-7.5, 2.0)) put(mod(-7, 3)) put(mod(5.0, math.huge)) put(mod(-5.0, math.huge))
					put(lt(1, 2)) put(lt(1.5, 0.5)) put(lt(2, 1)) put(lt(big, 2^63)) put(lt(2^63, big)) put(lt('a', 'b')) put(lt(m, m))
					put(lt(0.5, 1.5)) put(lt(3, 3))
					put(le(1, 1)) put(le(1.5, 1.5)) put(le(big, big + 0.0)) put(le(big + 0.0, big)) put(le('b', 'a')) put(le(m, m)) put(le(2, 1))
					put(pcall(add, 1, {})) put(pcall(lt, 1, 'x'))
				end

				return table.concat(r, ' ')");

			string round = "integer:3 float:4.0 float:4.0 integer:3 float:3.5 true integer:3 add float:0.75 integer:7 "
				+ "integer:-2 float:-1.5 float:5.0 integer:-2 "
				+ "integer:12 float:2.0 integer:-2 float:1.5 "
				+ "float:3.5 float:3.5 float:4.0 float:1024.0 true float:8.0 "
				+ "integer:1 float:1.5 float:0.5 integer:2 float:5.0 float:inf "
				+ "lt ge ge lt ge lt lt lt ge "
				+ "le le le gt gt gt gt "
				+ "false false";

			Assert.AreEqual(round + " " + round + " " + round, got);
		}

		[Test]
		public void Lua55_LibraryFunctionsOnTheirShortWay()
		{
			string got = Run(@"
				local r = {}
				local function put(...)
					local p = table.pack(...)
					for k = 1, p.n do p[k] = math.type(p[k]) and math.type(p[k]) .. ':' .. tostring(p[k]) or tostring(p[k]) end
					r[#r + 1] = table.concat(p, ',')
				end
				local function list(t) return table.concat(t, ',') end

				-- A plain table, and one whose metatable sees what the function does.
				local t = { 1, 2, 3 }
				table.insert(t, 4) table.insert(t, 1, 0) table.insert(t, 6, 5) table.insert(t, 3, 9)
				put(list(t)) put(table.remove(t)) put(table.remove(t, 1)) put(list(t)) put(table.unpack(t))
				put(table.unpack(t, 2)) put(table.unpack(t, 2, 3)) put(table.unpack({})) put(table.remove({})) put(#t)
				put(pcall(table.insert, t, 0, 1)) put(pcall(table.insert, t, 7, 1)) put(pcall(table.insert, t, 1.5, 1))
				put(pcall(table.insert, t, '2', 7)) put(list(t)) put(pcall(table.insert, t)) put(pcall(table.insert, 1, 2))
				table.insert(t, 2.0, 8) put(list(t))

				local log = {}
				local p = setmetatable({}, { __index = function(_, k) log[#log + 1] = 'get' .. k return nil end,
					__newindex = function(s, k, v) log[#log + 1] = 'set' .. k rawset(s, k, v) end,
					__len = function(s) return rawlen(s) end })
				table.insert(p, 'a') table.insert(p, 1, 'b') put(table.remove(p)) put(table.unpack(p)) put(list(log))

				put(('ab'):rep(3)) put(('ab'):rep(2, '-')) put(('ab'):rep(0)) put(('ab'):rep(-1)) put(('x'):rep(3.0))
				put(pcall(string.rep, 'x', 1.5)) put(('x'):rep('2')) put(pcall(string.rep, 'x'))
				put(('hello'):byte(1, 4)) put(('hello'):byte(2)) put(('hello'):byte(-2, -1)) put(('hello'):byte(4, 2))
				put(('hello'):byte(10)) put(select('#', ('hello'):byte(1, -1)))
				put(pcall(function() local a, b, c = ('xyz'):byte(1, 3) return a + b + c end))
				local function two() return 'p', 'q' end
				put(select(1, 'a', 'b')) put(select(2, 'a', 'b')) put(select(3, 'a', 'b')) put(select(-1, 'a', 'b'))
				put(select(2, 'a', two())) put(select(2.0, 'a', 'b')) put(select('2', 'a', 'b')) put((select(2, 'a', 'b', 'c')))
				put(pcall(select, 0, 'a')) put(pcall(select, 1.5, 'a')) put(pcall(select, -3, 'a')) put(select('#', 'a', nil))
				put(string.format('%5.1f|%-5d|%05d|%+d|% d|%x|%5s|%.2s|%g', 3.14159, 3, 3, 3, 3, 255, 'a', 'abc', 0.5))
				put(pcall(string.format, '%05s', 'a')) put(pcall(string.format, '%#d', 1)) put(pcall(string.format, '%123d', 1))
				put(pcall(string.format, '%.123f', 1)) put(pcall(string.format, '%+x', 1)) put(pcall(string.format, '%z', 1))
				put(0.25, 1.5, -1234.5, 999999999.999999, 100 / 2, 3.0, -0.5, 1e-4, 123456.789, 0.000125, 1e9 + 0.5)
				put('v' .. 2.75, 'v' .. -0.125, 'v' .. 1e15, 'v' .. 2^53, 'v' .. 1 / 3, 'v' .. 0.1 + 0.2, 'v' .. 1e-5)
				return table.concat(r, ' ')");

			Assert.AreEqual("0,1,9,2,3,4,5 integer:5 integer:0 1,9,2,3,4 integer:1,integer:9,integer:2,integer:3,integer:4 "
				+ "integer:9,integer:2,integer:3,integer:4 integer:9,integer:2  nil integer:5 false,bad argument #2 to "
				+ "'table.insert' (position out of bounds) false,bad argument #2 to 'table.insert' (position out of bounds) "
				+ "false,bad argument #2 to 'table.insert' (number has no integer representation) true 1,7,9,2,3,4 "
				+ "false,wrong number of arguments to 'insert' false,bad argument #1 to 'table.insert' (table expected, got "
				+ "number) 1,8,7,9,2,3,4 a b set1,set2 ababab ab-ab   xxx false,bad argument #2 to 'string.rep' (number has no "
				+ "integer representation) xx false,bad argument #2 to 'string.rep' (number expected, got no value) "
				+ "integer:104,integer:101,integer:108,integer:108 integer:101 integer:108,integer:111   integer:5 "
				+ "true,integer:363 a,b b  b p,q b b b false,bad argument #1 to 'select' (index out of range) false,bad "
				+ "argument #1 to 'select' (number has no integer representation) false,bad argument #1 to 'select' "
				+ "(index out of range) integer:2   3.1|3    |00003|+3| 3|ff|    a|ab|0.5 false,invalid conversion "
				+ "specification: '%05s' false,invalid conversion specification: '%#d' false,invalid conversion "
				+ "specification: '%123d' false,invalid conversion specification: '%.123f' false,invalid conversion "
				+ "specification: '%+x' false,invalid conversion '%z' to 'format' "
				+ "float:0.25,float:1.5,float:-1234.5,float:999999999.999999,float:50.0,float:3.0,float:-0.5,float:0.0001,float:123456.789,float:0.000125,float:1000000000.5 "
				+ "v2.75,v-0.125,v1e+15,v9007199254740992.0,v0.33333333333333331,v0.30000000000000004,v1e-05", got);
		}

		// The first of several results of a call is the operand of a fused integer instruction; the others go.
		[Test]
		public void Lua55_SeveralResultsIntoAFusedInstruction()
		{
			string code = @"
				local function two(a) return a, 'x' end
				local function none() end
				local out = {}
				local function put(...) local t = {...} for i = 1, #t do t[i] = tostring(t[i]) end out[#out + 1] = table.concat(t, ',') end
				local k = 3
				put(two(4) + 1, two(4) - k, two(4) * 2, two(7) // 2, two(7) % 4, two(2) ^ 3, two(7) / 2)
				put(math.type(two(4) + 1), math.type(two(4.5) + 1), math.type(two(4) + 1.5))
				put(two(4) < 5, two(5) <= k, two(3) == k, two(3) ~= 3)
				local n = 0
				for i = 1, 10 do local x = two(i) + 1 if two(x) < 6 then n = n + 1 end end
				put(n)
				put(pcall(function() return none() + 1 end))
				put(pcall(function() return two('a') < 1 end))
				put(select('#', two(1) + 1))
				return table.concat(out, ' ')";

			Assert.AreEqual("5,1,8,3,3,8.0,3.5 integer,float,float true,false,true,false 4"
				+ " false,chunk_1:(13,25-42): attempt to perform arithmetic on a nil value"
				+ " false,chunk_1:(14,25-44): attempt to compare string with number 1",
				new Script(CoreModules.Preset_Complete, LuaVersion.Lua55).DoString(code).String);
		}

		// Arithmetic on two literals, which the compiler computes, against the same on two values that it
		// cannot know, from source and through a dump: the value, its subtype and the error.
		[Test]
		public void Lua55_ArithmeticOnLiteralsIsWhatTheVirtualMachineComputes()
		{
			string code = @"
				local env = { id = function(x) return x end, math = math }
				local literals = { '0', '1', '3', '7', '0x7fffffffffffffff', '9007199254740993', '2.5', '0.0', '1e308',
					'(-1)', '(-7)', '(-0x7fffffffffffffff - 1)', '(-2.5)' }
				local function describe(ok, r)
					if not ok then return 'error: ' .. tostring(r):gsub('^.-:%(1,[%d%-]+%): ', '') end
					return math.type(r) .. ' ' .. string.format(math.type(r) == 'integer' and '%d' or '%.17g', r)
				end
				local mismatches, checked = {}, 0
				for _, a in ipairs(literals) do
					for _, b in ipairs(literals) do
						for _, op in ipairs({ '+', '-', '*', '/', '//' }) do
							local expected = describe(pcall(load('return id(' .. a .. ')' .. op .. 'id(' .. b .. ')', '=c', 't', env)))
							local f = assert(load('return ' .. a .. op .. b, '=c', 't', env))
							for _, g in ipairs({ f, load(string.dump(f), '=c', 'b', env) }) do
								checked = checked + 1
								local got = describe(pcall(g))
								if got ~= expected then mismatches[#mismatches + 1] = a .. op .. b .. ': ' .. expected .. ' / ' .. got end
							end
						end
					end
				end
				return checked, table.concat(mismatches, '\n'), describe(pcall(load('return 3 // 0'))), math.type(60 * 60 * 24),
					0x7fffffffffffffff + 1 == math.mininteger, 7 // -2, 1 / 0";

			DynValue r = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55).AllowingDumps().DoString(code);
			Assert.AreEqual("", r.Tuple[1].String);
			Assert.AreEqual(13 * 13 * 5 * 2, r.Tuple[0].Number);
			Assert.AreEqual("error: attempt to divide by zero", r.Tuple[2].String);
			Assert.AreEqual("integer", r.Tuple[3].String);
			Assert.AreEqual(true, r.Tuple[4].Boolean);
			Assert.AreEqual(-4, r.Tuple[5].Number);
			Assert.AreEqual(double.PositiveInfinity, r.Tuple[6].Number);
		}

		// A dump holds the instructions as the compiler wrote them: the integer instructions, the one that
		// became a float instruction while it ran and the folded literals are not in it, so the number
		// of the format (0x162, 0x161) stays. The dump of a function is the same bytes before and after it ran with floats.
		[Test]
		public void Lua55_ADumpDoesNotHoldWhatAnInstructionBecame()
		{
			string code = @"
				local function f(a, b, t) local x = a + 1 if a < 2 then x = x * 2 end return x ^ 2, a + b * a, t[1] - t[2] < a end
				local before = string.dump(f)
				local r = {}
				for _, v in ipairs({ { 1, 2 }, { 1.5, 2.5 }, { 1, 2.5 }, { 3, 4 } }) do
					local p, q, c = f(v[1], v[2], v)
					r[#r + 1] = math.type(p) .. ':' .. p .. ',' .. math.type(q) .. ':' .. q .. ',' .. tostring(c)
				end
				local g = load(before, 'dump', 'b')
				local p, q, c = g(3, 4, { 3, 4 })
				return before == string.dump(f), table.concat(r, ' '), math.type(q) .. ':' .. q";

			DynValue r = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55).AllowingDumps().DoString(code);
			Assert.AreEqual(true, r.Tuple[0].Boolean);
			Assert.AreEqual("float:16.0,integer:3,true float:25.0,float:5.25,true float:16.0,float:3.5,true float:16.0,integer:15,true", r.Tuple[1].String);
			Assert.AreEqual("integer:15", r.Tuple[2].String);
		}

		// The built-ins that the instruction loop calls itself: floor and ceil give an integer when a long holds
		// it, and type and table.insert, which are the same in every version. The text is what Lua 5.5.1 prints.
		[Test]
		public void Lua55_BuiltinsCalledByTheLoop()
		{
			string code = @"
				local floor, ceil, abs, out = math.floor, math.ceil, math.abs, {}
				for _, v in ipairs({ 2.5, -2.5, -0.5, 0.5, 2^53 + 2, 2^62, 2^63, -2^63, -2^63 - 2048, 1e308, -1e308, 1/0, -1/0, 3, math.mininteger, -0.0 }) do
				  local a, b, c = floor(v), ceil(v), abs(v)
				  out[#out + 1] = math.type(a) .. ':' .. string.format('%.17g', a) .. ',' .. math.type(b) .. ':' .. string.format('%.17g', b) .. ',' .. math.type(c) .. ':' .. string.format('%.17g', c)
				end
				local n = floor(0/0)
				out[#out + 1] = math.type(n) .. ':' .. tostring(n ~= n) .. ' ' .. type(3) .. ' ' .. type('x')
				local t = {} table.insert(t, 5) table.insert(t, 6) out[#out + 1] = #t
				return table.concat(out, ' ')";

			Assert.AreEqual("integer:2,integer:3,float:2.5 integer:-3,integer:-2,float:2.5 integer:-1,integer:0,float:0.5 "
				+ "integer:0,integer:1,float:0.5 "
				+ "integer:9007199254740994,integer:9007199254740994,float:9007199254740994 "
				+ "integer:4.6116860184273879e+18,integer:4.6116860184273879e+18,float:4.6116860184273879e+18 "
				+ "float:9.2233720368547758e+18,float:9.2233720368547758e+18,float:9.2233720368547758e+18 "
				+ "integer:-9.2233720368547758e+18,integer:-9.2233720368547758e+18,float:9.2233720368547758e+18 "
				+ "float:-9.2233720368547779e+18,float:-9.2233720368547779e+18,float:9.2233720368547779e+18 "
				+ "float:1e+308,float:1e+308,float:1e+308 float:-1e+308,float:-1e+308,float:1e+308 "
				+ "float:inf,float:inf,float:inf float:-inf,float:-inf,float:inf integer:3,integer:3,integer:3 "
				+ "integer:-9.2233720368547758e+18,integer:-9.2233720368547758e+18,integer:-9.2233720368547758e+18 "
				+ "integer:0,integer:0,float:0 float:true number string 2",
				new Script(CoreModules.Preset_Complete, LuaVersion.Lua55).DoString(code).String);
		}

		// string.format looks at the usual shape of a conversion in one pass and at every other shape as before:
		// a conversion, its argument, and whether it formats and to what. The same text as before the fast pass.
		[Test]
		public void Lua55_FormatChecksEveryShapeOfAConversion()
		{
			string[,] cases =
			{
				{ "%5.2f", "2.5", "true [ 2.50]" },
				{ "%-5d", "42", "true [42   ]" },
				{ "%05d", "42", "true [00042]" },
				{ "%+ d", "42", "true [+42]" },
				{ "%#x", "42", "true [0x2a]" },
				{ "%.3s", "'str'", "true [str]" },
				{ "%12.12g", "2.5", "true [         2.5]" },
				{ "%123d", "42", "false invalid conversion specification: '%123d'" },
				{ "%.123f", "2.5", "false invalid conversion specification: '%.123f'" },
				{ "%05s", "'str'", "false invalid conversion specification: '%05s'" },
				{ "%#d", "42", "false invalid conversion specification: '%#d'" },
				{ "%5.c", "42", "false invalid conversion specification: '%5.c'" },
				{ "%.3.2f", "2.5", "false invalid conversion specification: '%.3.2f'" },
				{ "%5-d", "42", "false invalid conversion specification: '%5-d'" },
				{ "%1 2d", "42", "false invalid conversion specification: '%1 2d'" },
				{ "%z", "42", "false invalid conversion '%z' to 'format'" },
				{ "%---------------------d", "42", "false invalid format (too long)" },
				{ "%--------------------d", "42", "true [42]" },
				{ "%000000000000000000000000000000d", "42", "false invalid format (too long)" },
				{ "%-0d", "42", "true [42]" },
				{ "%00d", "42", "true [42]" },
				{ "%5.e", "2.5", "true [2e+00]" },
				{ "% s", "'str'", "false invalid conversion specification: '% s'" },
				{ "%.d", "42", "true [42]" }
			};

			Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);

			for (int k = 0; k < cases.GetLength(0); k++)
			{
				DynValue r = s.DoString("local ok, r = pcall(string.format, '[" + cases[k, 0] + "]', " + cases[k, 1] + ") return tostring(ok) .. ' ' .. tostring(r)");
				Assert.AreEqual(cases[k, 2], r.String, cases[k, 0]);
			}
		}

		// tonumber reads each character of a numeral once and takes the end of the string for a character 0:
		// a real character 0, a sign or a prefix with nothing behind it and an exponent without digits are no
		// numerals. The expected lines are what lua 5.5.1 and lua 5.2.4 print for this program (5.2 writes a
		// number with %.14g).
		[EveryLuaVersion]
		[Test]
		public void Tonumber_NumeralsAtTheirEdges()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			DynValue r = script.DoString(@"
				local cases = { ""1\0"", ""\0001"", ""0x"", ""-"", ""+"", ""+ 1"", "" 0x10 "", ""1e"", ""1e+"", ""1e+5 "", ""0x1p"", ""0x.8p1"", ""1 \0"", """", "" "", ""0"", ""-0"", ""0x"", ""0xg"", ""0X1F"", ""-0x10"", ""1."", "".5"", ""."", ""1..2"", ""1e5x"", "" 12 "", ""\t7\n"", ""9223372036854775807"", ""9223372036854775808"", ""-9223372036854775808"", ""-9223372036854775809"", ""00012"", ""0x1.8"", ""1E-2"", ""1e"", ""e1"", ""0x10p-1"", ""0xp1"", ""12a"", ""- 1"", ""--1"", ""1 2"", ""0x 1"", ""5\0005"" }
				local out = {}
				for i, c in ipairs(cases) do local v = tonumber(c) out[i] = (math.type and v and math.type(v):sub(1,1) or '') .. (v and not math.type and ('%.14g'):format(v) or tostring(v)) end
				return table.concat(out, ' ')");

			Assert.AreEqual(script.DoString("return math.type ~= nil").Boolean
				? "nil nil nil nil nil nil i16 nil nil f100000.0 nil f1.0 nil nil nil i0 i0 nil nil i31 i-16 f1.0 f0.5 nil nil nil i12 i7 i9223372036854775807 f9.2233720368547758e+18 i-9223372036854775808 f-9.2233720368547758e+18 i12 f1.5 f0.01 nil nil f8.0 nil nil nil nil nil nil nil"
				: "nil nil nil nil nil nil 16 nil nil 100000 nil 1 nil nil nil 0 -0 nil nil 31 -16 1 0.5 nil nil nil 12 7 9.2233720368548e+18 9.2233720368548e+18 -9.2233720368548e+18 -9.2233720368548e+18 12 1.5 0.01 nil nil 8 nil nil nil nil nil nil nil", r.String);
		}

		// A thread remembers where next was last, and a string key that is the same object is found there without
		// its hash. Loops inside loops, another string with the same text, keys removed on the way, two tables
		// in step and a table that grew must all go on from the right key. The line is what lua 5.5.1 and
		// lua 5.2.4 print.
		[EveryLuaVersion]
		[Test]
		public void Next_GoesOnFromTheKeyItIsGiven()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			DynValue r = script.DoString(@"
				local out = {}
				local function put(v) out[#out + 1] = tostring(v) end
				local function fill() local t = { 'a', 'b' } for i = 1, 30 do t['k' .. i] = i end return t end
				local t = fill()
				local n = 0
				for k in pairs(t) do for k2 in pairs(t) do n = n + 1 end end
				put(n)
				-- a key with the same text in another string, in the middle of a walk
				local seven = 'k' .. 7
				local after = next(t, 'k7')
				put(next(t, seven) == after)
				local k1 = next(t, 'a' == 0 or nil) local k2 = next(t, k1) local k3 = next(t, k2)
				put(next(t, k1) == k2) put(next(t, k2) == k3) put(next(t, k1) == k2)
				-- every key removed while the loop is at it
				n = 0
				for k in pairs(t) do t[k] = nil n = n + 1 end
				put(n) put(next(t))
				-- two tables walked in step, with keys that both have
				local a, b = { x = 1, y = 2, z = 3 }, { z = 1, y = 2, x = 3, w = 4 }
				local ka, kb, na, nb = nil, nil, 0, 0
				repeat
				  if na == 0 or ka ~= nil then ka = next(a, ka) if ka ~= nil then na = na + 1 end end
				  kb = next(b, kb) if kb ~= nil then nb = nb + 1 end
				until kb == nil
				put(na) put(nb)
				local sa, sb = 0, 0
				for k in pairs(a) do sb = sb + b[k] for k2 in pairs(b) do if k2 == k then sa = sa + a[k2] end end end
				put(sa) put(sb)
				-- the walk goes on from a key after the table has grown and its entries have moved
				t = fill()
				local key = next(t, next(t, next(t, 2)))
				local rest = 0
				local k = key repeat k = next(t, k) rest = rest + 1 until k == nil
				for i = 1, 30 do t['k' .. i] = i + 1 end
				local again = 0
				k = key repeat k = next(t, k) again = again + 1 until k == nil
				put(rest == again)
				put(pcall(next, t, 'no such key'))
				put(select('#', next({}, nil)))
				return table.concat(out, ' ')");

			Assert.AreEqual("1024 true true true true 32 nil 3 4 6 6 true false 1", r.String);

			// A key that the host removed is gone for next too, also when next gave it last.
			Table t = script.DoString("return { one = 1, two = 2, three = 3 }").Table;
			DynValue first = t.NextKey(DynValue.Nil).Value.Key;
			Assert.IsTrue(t.NextKey(first).HasValue);
			DynValue second = t.NextKey(first).Value.Key;
			Assert.IsTrue(t.Remove(second.String));
			Assert.IsFalse(t.NextKey(second).HasValue);

			int left = 0;

			foreach (TablePair pair in t.Pairs)
				left++;

			Assert.AreEqual(2, left);
		}

		// The metamethods that the virtual machine looks up by a bit are found by a hash that was worked out once
		// for each name: every one of them is found under its own name, a metatable without them says so, and one
		// that gets them later is asked again. The lines are what lua 5.5.1 and lua 5.2.4 print.
		[EveryLuaVersion]
		[Test]
		public void Metamethods_EachIsFoundUnderItsName()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			DynValue r = script.DoString(@"
				local names = { 'index', 'newindex', 'eq', 'len', 'call', 'concat', 'unm', 'lt', 'le', 'add', 'sub', 'mul', 'div', 'mod', 'pow', 'idiv' }
				local seen = {}
				local mt = {}
				for _, n in ipairs(names) do mt['__' .. n] = function() seen[#seen + 1] = n return n ~= 'eq' and n ~= 'lt' and n ~= 'le' and n or true end end
				local a, b = setmetatable({}, mt), setmetatable({}, mt)
				local x = a.field; a.field = 1; x = a == b; x = #a; x = a(); x = a .. b; x = -a; x = a < b; x = a <= b
				x = a + b; x = a - b; x = a * b; x = a / b; x = a % b; x = a ^ b
				if math.type then load('local a, b = ... return a // b')(a, b) end
				-- a metatable that has none of them remembers that; one that gets them later is asked again
				local late = {}
				local c = setmetatable({}, late)
				local before = { (pcall(function() return c + 1 end)), (pcall(function() return c() end)), c.field == nil, (pcall(function() return c < c end)) }
				late.__add = function() return 'add' end late.__call = function() return 'call' end late.__index = function() return 'index' end late.__lt = function() return true end
				return table.concat(seen, ' ') .. ' | ' .. tostring(before[1]) .. ' ' .. tostring(before[2]) .. ' ' .. tostring(before[3]) .. ' ' .. tostring(before[4]) .. ' | ' .. (c + 1) .. ' ' .. c() .. ' ' .. c.field .. ' ' .. tostring(c < c)");

			Assert.AreEqual(script.DoString("return math.type ~= nil").Boolean
				? "index newindex eq len call concat unm lt le add sub mul div mod pow idiv | false false true false | add call index true"
				: "index newindex eq len call concat unm lt le add sub mul div mod pow | false false true false | add call index true", r.String);
		}

		// A string of one character below 256 is made once and given out again: by sub, by char and as a capture.
		// It is the character that was asked for, also 0, 255 and one that is not below 256, and it is a key and
		// an operand like any string.
		[EveryLuaVersion]
		[Test]
		public void Strings_OfOneCharacterAreTheirCharacter()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			script.Globals["wide"] = "a\u0416\u20ACz";
			DynValue r = script.DoString(@"
				local out = {}
				local s = 'a\0b\255c'
				for i = 1, #s do out[#out + 1] = s:sub(i, i):byte() end
				for i = 1, #s do out[#out + 1] = (s:sub(i, i) == string.char(s:byte(i))) and 'same' or 'other' end
				local seen = {}
				for ch in ('hello'):gmatch('.') do seen[ch] = (seen[ch] or 0) + 1 end
				out[#out + 1] = seen.l .. seen.h .. seen.o
				out[#out + 1] = ('x'):sub(1, 1) .. ('xy'):sub(2, 2) .. ('xy'):match('(.)y') .. string.char(65)
				out[#out + 1] = #wide:sub(2, 2) .. (wide:sub(2, 2) == wide:sub(3, 3) and 'equal' or 'differ') .. (wide:sub(2, 2) == wide:match('a(.)') and 'same' or 'other')
				out[#out + 1] = #('abc'):sub(2, 1) .. ('abc'):sub(3, 3) .. ('abc'):sub(-1)
				return table.concat(out, ' ')");

			Assert.AreEqual("97 0 98 255 99 same same same same same 211 xyxA 1differsame 0cc", r.String);
		}
	}
}
