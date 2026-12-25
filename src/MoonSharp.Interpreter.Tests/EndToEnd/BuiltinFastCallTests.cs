using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Library functions with a fast path (math.abs/ceil/floor/sqrt/sin/cos/exp/max/min, string.len/sub/byte,
	/// type, select('#'), table.insert(t, v)) must give the library's results and errors for every argument
	/// shape, and a script that replaces one must get its own function.
	/// </summary>
	[TestFixture]
	public class BuiltinFastCallTests
	{
		static DynValue Run(string code)
		{
			return new Script().DoString(code);
		}

		[Test]
		public void Builtin_ReplacedFunctionRunsAfterAFastCall()
		{
			DynValue r = Run(@"
				local function f(x) return math.floor(x) end
				local floor = math.floor
				local a = f(2.5)
				math.floor = function() return 42 end
				local s = 'abc'
				local b = s:len()
				string.len = function() return -1 end
				return a, f(2.5), floor(2.5), b, s:len(), ('xy'):len()");

			Assert.AreEqual(2, r.Tuple[0].Number);
			Assert.AreEqual(42, r.Tuple[1].Number);
			Assert.AreEqual(2, r.Tuple[2].Number, "a local alias still holds the library function");
			Assert.AreEqual(3, r.Tuple[3].Number);
			Assert.AreEqual(-1, r.Tuple[4].Number);
			Assert.AreEqual(-1, r.Tuple[5].Number);
		}

		[Lua52]
		[Test]
		public void Builtin_ResultsForEveryArgumentShape()
		{
			DynValue r = Run(@"
				local function two() return 4, 9 end
				local function none() end
				local out = {
					math.floor(-2.5), math.ceil(-2.5), math.abs(-3), math.sqrt(16), math.max(3, 7, 5), math.min(3, 7, 5),
					math.max(two()), math.floor('2.5'), math.max(1, '9'), string.len(123),
					string.sub('hello', 2), string.sub('hello', -3, -2), string.sub('hello', 0), string.sub('hello', 4, 2),
					string.byte('A'), string.byte('ABC', -1), select('#', string.byte('ABC', 1, 3)), select('#', string.byte('', 1)),
					type(nil), type(print), type({}), type(true),
					select('#'), select('#', 1, nil, nil), select('#', two()), select('#', 1, none()), select('#', none(), 1),
					string.sub('hello', '2', 3.9), string.byte('ABC', 2.7)
				}
				return table.concat((function() local s = {} for i = 1, 29 do s[i] = tostring(out[i]) end return s end)(), ',')");

			// The output of lua5.2 for the same table. select('#', string.byte('', 1)) is 0: a C# function's
			// empty result list is no value (upstream #287), on the fast path too.
			Assert.AreEqual("-3,-2,3,4,7,3,9,2,9,3,ello,ll,hello,,65,67,3,0,nil,function,table,boolean,0,3,2,1,2,el,66", r.String);
		}

		[Lua52]
		[Test]
		public void Builtin_ErrorsAreTheLibrarys()
		{
			string[] calls = { "math.floor('x')", "math.floor()", "math.max()", "string.sub()", "string.len({})", "type()",
				"select('x')", "table.insert(1, 2)", "table.insert({}, 1, 2, 3)" };
			string[] expected = { "bad argument #1 to 'floor' (number expected, got string)", "bad argument #1 to 'floor' (number expected, got no value)",
				"bad argument #1 to 'max' (number expected, got no value)", "bad argument #1 to 'sub' (string expected, got no value)",
				"bad argument #1 to 'len' (string expected, got table)", "bad argument #1 to 'type' (value expected)",
				"bad argument #1 to 'select' (number expected, got string)", "bad argument #1 to 'insert' (table expected, got number)",
				"wrong number of arguments to 'insert'" };

			for (int k = 0; k < calls.Length; k++)
			{
				DynValue r = Run("local ok, e = pcall(function() return " + calls[k] + " end) return e");
				StringAssert.Contains(expected[k], r.String, calls[k]);
			}
		}

		[Test]
		public void Builtin_TableInsertHonoursLen()
		{
			DynValue r = Run(@"
				local t = setmetatable({}, { __len = function() return 4 end })
				local u = {}
				local results = select('#', table.insert(u, 'a'))
				table.insert(u, 'b')
				table.insert(t, 'x')
				table.insert(u, 1, 'z')
				return rawget(t, 5), table.concat(u, ','), results");

			Assert.AreEqual("x", r.Tuple[0].String);
			Assert.AreEqual("z,a,b", r.Tuple[1].String);
			Assert.AreEqual(0, r.Tuple[2].Number);
		}

		// pairs and ipairs of a plain table write their results into the registers of the loop; what has a metatable, other
		// arguments or another function under the name takes the call.
		[Test]
		public void Builtin_LoopsOverTables()
		{
			DynValue r = Run(@"
				local function sum(t) local s = '' for i, v in ipairs(t) do s = s .. i .. v end for k, v in pairs(t) do s = s .. tostring(k) .. v end return s end
				local plain = sum({ 5, 6, x = 7 }) .. sum({})
				local meta = sum(setmetatable({ 5 }, { __pairs = function(t) return function(_, k) if not k then return 'k', 'v' end end, t, nil end }))
				local t = { 1, 2, 3 }
				local a, b, c, d, e = pairs(t)
				local f, g, h = ipairs(t)
				local pairs_ = type(a) .. tostring(b == t) .. tostring(c) .. tostring(d) .. tostring(e)
				local ipairs_ = type(f) .. tostring(g == t) .. h
				local ok, message = pcall(function() for _ in pairs(nil) do end end)
				local ipairs = function() return function(_, i) if i < 1 then return 1, 'mine' end end, nil, 0 end
				local mine = '' for i, v in ipairs(t) do mine = mine .. i .. v end
				return plain, meta, pairs_, ipairs_, message, mine");

			Assert.AreEqual("1526x71526", r.Tuple[0].String);
			Assert.AreEqual("15kv", r.Tuple[1].String);
			Assert.AreEqual("functiontruenilnilnil", r.Tuple[2].String);
			Assert.AreEqual("functiontrue0", r.Tuple[3].String);
			StringAssert.Contains("bad argument #1 to 'pairs' (table expected, got nil)", r.Tuple[4].String);
			Assert.AreEqual("1mine", r.Tuple[5].String);
		}

		// ipairs of an empty table: no frame, no list of arguments or results.
		[Test]
		public void Builtin_LoopStartAllocatesNothing()
		{
			AllocationBudgetTests.SkipUnlessMeasurable();
			Assert.Less(AllocationBudgetTests.BytesPerIteration(AllocationBudgetTests.LuaLoop(new Script(),
				"local t = { 1 } return function(n) for i = 1, n do for _ in ipairs(t) do end for _ in pairs(t) do end end end"), 1000), 1);
		}

		// setmetatable of a table without a metatable has a path of its own; the others go on to the library.
		[Test]
		public void Builtin_SetMetatable()
		{
			Script script = new Script();
			script.Globals["fixed"] = new Table(script) { ReadOnly = true };
			DynValue r = script.DoString(@"
				local C = { v = 'c' } C.__index = C
				local D = { __index = { v = 'd' }, __metatable = 'locked' }
				local function tail(t, m) return setmetatable(t, m) end
				local function kept(t, m) local x = setmetatable(t, m) return x end
				local function dropped(t, m) setmetatable(t, m) return t end
				local t = {}
				local out = tail({}, C).v .. kept({}, C).v .. dropped({}, C).v .. tostring(tail(t, C) == t) .. tail(t, D).v .. select('#', setmetatable({}, C))
				local a, b = setmetatable({}, C)
				out = out .. a.v .. tostring(b) .. tostring(getmetatable(setmetatable(setmetatable({}, C), nil)))
				local function fail(f, ...) local _, m = pcall(f, ...) return m end
				return out, fail(tail, t, C), fail(kept, t, C), fail(tail, fixed, C), fail(kept, fixed, C), getmetatable(fixed)");

			Assert.AreEqual("ccctrued1cnilnil", r.Tuple[0].String);
			StringAssert.Contains("cannot change a protected metatable", r.Tuple[1].String);
			StringAssert.Contains("cannot change a protected metatable", r.Tuple[2].String);
			Assert.AreEqual(r.Tuple[3].String.Split(')')[1], r.Tuple[4].String.Split(')')[1]);
			StringAssert.Contains("read", r.Tuple[3].String);
			Assert.IsTrue(r.Tuple[5].IsNil());
		}
	}
}
