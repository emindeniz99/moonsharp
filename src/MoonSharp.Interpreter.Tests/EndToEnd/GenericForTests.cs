using System;
using MoonSharp.Interpreter.Debugging;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	// A generic for keeps its iterator, its state and its control variable in three slots of the value stack.
	// These check what the expressions after 'in' may give, and that every way out of the loop takes the three
	// slots with it: what stands below them on the stack is still there afterwards.
	[TestFixture]
	public class GenericForTests
	{
		const string Prelude = @"
			local t = { 10, 20, 30 }
			local calls = 0
			local function three() return next, t, nil end
			local function two() return t, nil end
			local function five() return next, t, nil, 4, 5 end
			local function none() end
			local function side() calls = calls + 1 return calls end
			local function sum(...)
				local s = 0
				for k, v in ... do s = s + v end
				return s
			end
			local function sumAfterNext(...)
				local s = 0
				for k, v in next, ... do s = s + v end
				return s
			end
			local function count(to, j) if j < to then return j + 1 end end
			";

		static DynValue Run(string code, Action<Script> setup = null)
		{
			Script s = new Script();

			if (setup != null)
				setup(s);

			return s.DoString(Prelude + code);
		}

		[Lua52]
		[Test]
		public void GenericFor_TakesWhatTheExpressionsGive()
		{
			foreach (string list in new[]
			{
				"next, t",
				"next, t, nil",
				"next, t, nil, 4",
				"next, t, nil, 4, 5",
				"three()",
				"five()",
				"next, two()",
				"next, t, none()",
				"next, t, (none())",
				"next, t, nil, none()",
				"next, t, nil, five()",
				"(three()), t",
				"pairs(t)",
				"ipairs(t)",
				"host()",
				"hostOne(), t",
				"hostList()",
			})
			{
				DynValue r = Run("local s = 0 for k, v in " + list + " do s = s + k * 100 + v end return s", s =>
				{
					s.Globals["host"] = DynValue.NewCallback((c, a) => DynValue.NewTuple(s.Globals.Get("next"), s.Globals.Get("shared"), DynValue.Nil));
					s.Globals["hostOne"] = DynValue.NewCallback((c, a) => s.Globals.Get("next"));
					s.Globals["hostList"] = DynValue.NewCallback((c, a) => DynValue.NewTuple(s.Globals.Get("next"), s.Globals.Get("shared"), DynValue.Nil, DynValue.NewNumber(4)));
					s.DoString("shared = { 10, 20, 30 }");
				});

				Assert.AreEqual(660, r.Number, list);
			}
		}

		[Lua52]
		[Test]
		public void GenericFor_TakesVarArgs()
		{
			Assert.AreEqual(60, Run("return sum(next, t)").Number);
			Assert.AreEqual(60, Run("return sum(next, t, nil, 4, 5)").Number);
			Assert.AreEqual(60, Run("return sum(three())").Number);
			Assert.AreEqual(60, Run("return sumAfterNext(t)").Number);
			Assert.AreEqual(50, Run("return sumAfterNext(t, 1)").Number);
			Assert.AreEqual(50, Run("return sumAfterNext(t, 1, 2, 3)").Number);
		}

		[Test]
		public void GenericFor_StartsAtTheControlVariableItIsGiven()
		{
			Assert.AreEqual(50, Run("local s = 0 for k, v in next, t, 1 do s = s + v end return s").Number);
			Assert.AreEqual(12, Run("local s = 0 for j in count, 5, 2 do s = s + j end return s").Number);
			Assert.AreEqual(30, Run("local s = 0 for j, v in ipairs(t), t, 2 do s = s + v end return s").Number);
		}

		[Lua52]
		[Test]
		public void GenericFor_EvaluatesEveryExpressionOnce()
		{
			Assert.AreEqual(3, Run("for k in next, t, nil, side(), side(), side() do end return calls").Number);
			Assert.AreEqual(1, Run("local function it() side() return next, t end for k in it() do end return calls").Number);
		}

		[Test]
		public void GenericFor_WithoutAFunctionIsAnError()
		{
			foreach (string list in new[] { "nil", "none()", "5, t", "nil, t, nil", "'x'", "..." })
			{
				try
				{
					Run("local function f(...) for k in " + list + " do end end f()");
					Assert.Fail(list);
				}
				catch (ScriptRuntimeException e)
				{
					StringAssert.Contains("attempt to call a", e.Message, list);
				}
			}
		}

		// What is below the loop on the stack: the three values of a numeric for, the table and the function of
		// a constructor or a call that is being built, and the slots of the loops around it.
		[Test]
		public void GenericFor_LeavesTheStackAsItFoundIt()
		{
			foreach (string body in new[]
			{
				"for k, v in pairs(t) do s = s + v end",
				"for k, v in pairs(t) do s = s + v break end",
				"for k, v in pairs(t) do if k == 2 then break end s = s + v end",
				"for k, v in next, t do for j, w in ipairs(t) do if j == 2 then break end s = s + w end end",
				"for k, v in pairs(t) do for j, w in ipairs(t) do goto out end end ::out:: s = s + 1",
				"for k, v in pairs(t) do for j, w in ipairs(t) do goto continue end ::continue:: s = s + v end",
				"for k, v in pairs(t) do goto out end ::out:: s = s + 1",
				"s = s + (function() for k, v in pairs(t) do for j, w in ipairs(t) do return w end end end)()",
				"for k, v, w in pairs(t) do if k == 3 then break end s = s + v end",
				"for j in count, 3, 0 do if j == 2 then break end s = s + j end",
				"pcall(function() for k, v in pairs(t) do error('x') end end) s = s + 1",
				"for k in pairs({}) do s = s + 1 end s = s + 1",
			})
			{
				// Each of these runs the loop where a slot too many or too few moves a value the code then reads.
				string once = Run("local s = 0 " + body + " return s").Number.ToString();

				Assert.AreEqual(once + ",6", Run(@"
					local s, n = 0, 0
					for i = 1, 3 do s = 0 " + body + @" n = n + i end
					return s .. ',' .. n").String, "in a numeric for: " + body);

				Assert.AreEqual("1," + once + ",2,3", Run(@"
					local function mark(x) return x end
					local list = { mark(1), (function() local s = 0 " + body + @" return s end)(), mark(2), 3 }
					return table.concat(list, ',')").String, "in a constructor: " + body);

				Assert.AreEqual(once + ",60", Run(@"
					local s, n = 0, 0
					for a, b in ipairs(t) do s = 0 " + body + @" n = n + b end
					return s .. ',' .. n").String, "in a generic for: " + body);
			}
		}

		[Test]
		public void GenericFor_InACoroutineThatYieldsKeepsItsPlace()
		{
			DynValue r = Run(@"
				local co = coroutine.wrap(function()
					for k, v in ipairs(t) do
						for j, w in pairs({ a = 1 }) do
							coroutine.yield(k * 100 + v + w)
						end
						coroutine.yield(-k)
					end
					return 'done'
				end)
				local out = {}
				for step = 1, 7 do
					-- a loop of the main coroutine between the steps of the other
					for k in pairs(t) do end
					out[#out + 1] = tostring(co())
				end
				return table.concat(out, ' ')");

			Assert.AreEqual("111 -1 221 -2 331 -3 done", r.String);
		}

		[Test]
		public void GenericFor_ACoroutineIsAnIterator()
		{
			DynValue r = Run(@"
				local s = 0
				for a, b in coroutine.wrap(function() for i = 1, 3 do coroutine.yield(i, i * 10) end end) do
					s = s + a + b
				end
				return s");

			Assert.AreEqual(66, r.Number);
		}

		[Lua52]
		[Test]
		public void GenericFor_UsesTheMetamethods()
		{
			Assert.AreEqual(60, Run(@"
				local p = setmetatable({}, { __pairs = function(x) return next, t, nil end })
				local s = 0 for k, v in pairs(p) do s = s + v end return s").Number, "__pairs");

			Assert.AreEqual(50, Run(@"
				local p = setmetatable({}, { __pairs = function(x) return next, t, 1, 'more' end })
				local s = 0 for k, v in pairs(p) do s = s + v end return s").Number, "__pairs with a start");

			Assert.AreEqual(30, Run(@"
				local p = setmetatable({}, { __ipairs = function(x) return function(_, j) if j < 3 then return j + 1, 10 end end, x, 0 end })
				local s = 0 for k, v in ipairs(p) do s = s + v end return s").Number, "__ipairs");

			Assert.AreEqual(60, Run(@"
				local p = setmetatable({}, { __iterator = function(x) return next, t, nil end })
				local s = 0 for k, v in p do s = s + v end return s").Number, "__iterator");

			Assert.AreEqual(6, Run(@"
				local p = setmetatable({}, { __call = function(self, to, j) if j < to then return j + 1 end end })
				local s = 0 for j in p, 3, 0 do s = s + j end return s").Number, "__call");

			Assert.AreEqual(60, Run(@"
				local s = 0 for v in t do s = s + v end return s").Number, "a table without __call gives its values");
		}

		[Test]
		public void GenericFor_OverATableInLuauMode()
		{
			Action<Script> luau = s => s.Options.LuauFeatures = LuauFeatures.GeneralizedIteration;

			Assert.AreEqual("1=10 2=20 3=30 x=1 ", Run(@"
				local m, out = { 10, 20, 30, x = 1 }, ''
				for k, v in m do out = out .. k .. '=' .. v .. ' ' end
				return out", luau).String, "the list first, in order, then the rest");

			Assert.AreEqual("1 2 3 x ", Run(@"
				local m, out = { 10, 20, 30, x = 1 }, ''
				for k, v, w in m do out = out .. k .. ' ' end
				return out", luau).String, "with three variables");

			Assert.AreEqual("11 12 21 22 ", Run(@"
				local m, out = { 1, 2 }, ''
				for a in m do for b in m do out = out .. a .. b .. ' ' end end
				return out", luau).String, "nested over the same table");

			Assert.AreEqual(60, Run(@"
				local p = setmetatable({}, { __iter = function(x) return next, t end })
				local s = 0 for k, v in p do s = s + v end return s", luau).Number, "__iter");

			Assert.AreEqual(60, Run("local s = 0 for k, v in pairs(t) do s = s + v end return s", luau).Number, "pairs");

			try
			{
				Run("for k in 5 do end", luau);
				Assert.Fail();
			}
			catch (ScriptRuntimeException e)
			{
				StringAssert.Contains("attempt to iterate over a number value", e.Message);
			}
		}

		[Test]
		public void GenericFor_MayClearAndAssignFieldsOfTheTable()
		{
			DynValue r = Run(@"
				local m, n = { a = 1, b = 2, c = 3, d = 4 }, 0
				for k, v in pairs(m) do m[k] = nil n = n + v end
				return n * 10 + (next(m) == nil and 1 or 0)");

			Assert.AreEqual(101, r.Number);

			r = Run(@"
				local m, n = { a = 1, b = 2, c = 3, d = 4 }, 0
				for k, v in pairs(m) do m[k] = v * 2 n = n + v end
				return n * 100 + m.a + m.d");

			Assert.AreEqual(1010, r.Number);
		}

		[Test]
		public void GenericFor_OverAKeyThatIsNotInTheTableIsAnError()
		{
			try
			{
				Run("for k, v in next, t, 'nowhere' do end");
				Assert.Fail();
			}
			catch (ScriptRuntimeException e)
			{
				StringAssert.Contains("invalid key to 'next'", e.Message);
			}
		}

		[Test]
		public void GenericFor_AnErrorInTheIteratorNamesIt()
		{
			try
			{
				Run("for k in 5 do end");
				Assert.Fail();
			}
			catch (ScriptRuntimeException e)
			{
				StringAssert.Contains("attempt to call a number value", e.Message);
			}
		}
	}
}
