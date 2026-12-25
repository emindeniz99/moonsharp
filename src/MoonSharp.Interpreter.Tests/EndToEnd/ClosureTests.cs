using System;
using MoonSharp.Interpreter.Execution;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class ClosureTests
	{
		[Test]
		public void ClosureOnParam()
		{
			string script = @"
				local function g (z)
				  local function f(a)
					return a + z;
				  end
				  return f;
				end

				return (g(3)(2));";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(5, res.Number);
		}

		[Lua52]
		[Test]
		public void LambdaFunctions()
		{
			string script = @"
g = |f, x|f(x, x+1)
f = |x, y, z|x*(y+z)
return g(|x,y|f(x,y,1), 2)
";
			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(8, res.Number);
		}



		// The '|' after the parameters was lost.
		[Test]
		public void LambdaThatReturnsALambda()
		{
			Assert.AreEqual(3, new Script(CoreModules.Preset_Complete, LuaVersion.Lua52).DoString("local add = |a| |b| a + b return add(1)(2)").Number);
		}

		[Lua52]
		[Test]
		public void ClosureOnParamLambda()
		{
			string script = @"
				local function g (z)
				  return |a| a + z
				end

				return (g(3)(2));";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(5, res.Number);
		}


		[Test]
		public void Closures()
		{
			// expected : 201 2001 20001 200001 2000001
			string script = @"
						a = {}
						x = 0

						function container()
							local x = 20

							for i=1,5 do
								local y = 0
								a[i] = function () y=y+1; x = x * 10; return x+y end
							end
						end

						container();

						x = 4000

						return a[1](), a[2](), a[3](), a[4](), a[5]()";


			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Tuple, res.Type);
			Assert.AreEqual(5, res.Tuple.Length);
			Assert.AreEqual(DataType.Number, res.Tuple[0].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[1].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[2].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[3].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[4].Type);
			Assert.AreEqual(201, res.Tuple[0].Number);
			Assert.AreEqual(2001, res.Tuple[1].Number);
			Assert.AreEqual(20001, res.Tuple[2].Number);
			Assert.AreEqual(200001, res.Tuple[3].Number);
			Assert.AreEqual(2000001, res.Tuple[4].Number);
		}

		[Test]
		public void ClosuresNonAnonymousLocal()
		{
			// expected : 201 2001 20001 200001 2000001
			string script = @"
						a = {}
						x = 0

						function container()
							local x = 20

							for i=1,5 do
								local y = 0
								local function zz() y=y+1; x = x * 10; return x+y end
								a[i] = zz;
							end
						end

						container();

						x = 4000

						return a[1](), a[2](), a[3](), a[4](), a[5]()";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Tuple, res.Type);
			Assert.AreEqual(5, res.Tuple.Length);
			Assert.AreEqual(DataType.Number, res.Tuple[0].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[1].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[2].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[3].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[4].Type);
			Assert.AreEqual(201, res.Tuple[0].Number);
			Assert.AreEqual(2001, res.Tuple[1].Number);
			Assert.AreEqual(20001, res.Tuple[2].Number);
			Assert.AreEqual(200001, res.Tuple[3].Number);
			Assert.AreEqual(2000001, res.Tuple[4].Number);
		}


		[Test]
		public void ClosuresNonAnonymous()
		{
			// expected : 201 2001 20001 200001 2000001
			string script = @"
						a = {}
						x = 0

						function container()
							local x = 20

							for i=1,5 do
								local y = 0
								function zz() y=y+1; x = x * 10; return x+y end
								a[i] = zz;
							end
						end

						container();

						x = 4000

						return a[1](), a[2](), a[3](), a[4](), a[5]()";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Tuple, res.Type);
			Assert.AreEqual(5, res.Tuple.Length);
			Assert.AreEqual(DataType.Number, res.Tuple[0].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[1].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[2].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[3].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[4].Type);
			Assert.AreEqual(201, res.Tuple[0].Number);
			Assert.AreEqual(2001, res.Tuple[1].Number);
			Assert.AreEqual(20001, res.Tuple[2].Number);
			Assert.AreEqual(200001, res.Tuple[3].Number);
			Assert.AreEqual(2000001, res.Tuple[4].Number);
		}

		[Test]
		public void ClosureNoTable()
		{
			string script = @"
				x = 0

				function container()
					local x = 20

					for i=1,5 do
						local y = 0
		
						function zz() y=y+1; x = x * 10; return x+y end
		
						a1 = a2;
						a2 = a3;
						a3 = a4;
						a4 = a5;
						a5 = zz;
					end
				end

				container();

				x = 4000

				return a1(), a2(), a3(), a4(), a5()";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Tuple, res.Type);
			Assert.AreEqual(5, res.Tuple.Length);
			Assert.AreEqual(DataType.Number, res.Tuple[0].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[1].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[2].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[3].Type);
			Assert.AreEqual(DataType.Number, res.Tuple[4].Type);
			Assert.AreEqual(201, res.Tuple[0].Number);
			Assert.AreEqual(2001, res.Tuple[1].Number);
			Assert.AreEqual(20001, res.Tuple[2].Number);
			Assert.AreEqual(200001, res.Tuple[3].Number);
			Assert.AreEqual(2000001, res.Tuple[4].Number);
		}


		[Test]
		public void NestedUpvalues()
		{
			string script = @"
	local y = y;

	local x = 0;
	local m = { };

	function m:a()
		self.t = {
			dojob = function() 
				if (x == 0) then return 1; else return 0; end
			end,
		};
	end

	m:a();

	return 10 * m.t.dojob();
								";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(10, res.Number);
		}

		[Test]
		public void NestedOutOfScopeUpvalues()
		{
			string script = @"

	function X()
		local y = y;

		local x = 0;
		local m = { };

		function m:a()
			self.t = {
				dojob = function() 
					if (x == 0) then return 1; else return 0; end
				end,
			};
		end

		return m;
	end

	Q = X();

	Q:a();

	return 10 * Q.t.dojob();
								";

			DynValue res = new Script(CoreModules.Preset_HardSandbox).DoString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(10, res.Number);
		}


		[Test]
		public void LocalRedefinition()
		{
			string script = @"

				result = ''

				local hi = 'hello'

				local function test()
					result = result .. hi;
				end

				test();

				hi = 'X'

				test();

				local hi = '!';

				test();

				return result;
								";

			DynValue res = new Script(CoreModules.Preset_HardSandbox).DoString(script);

			Assert.AreEqual(DataType.String, res.Type);
			Assert.AreEqual("helloXX", res.String);
		}

		[Test]
		public void ClosuresInLoopCaptureFreshUpvalues()
		{
			// Each iteration's closure keeps its own i, and its own copy of a block local.
			DynValue res = new Script().DoString(@"
				local fs = {}
				for i = 1, 3 do
					local j = i * 10
					fs[i] = function() j = j + 1 return i, j end
				end
				local a1, b1 = fs[1]()
				local a2, b2 = fs[2]()
				local a3, b3 = fs[1]()
				return a1 .. ',' .. b1 .. ',' .. a2 .. ',' .. b2 .. ',' .. a3 .. ',' .. b3");

			Assert.AreEqual("1,11,2,21,1,12", res.String);
		}

		[Test]
		public void ClosuresShareAnUpvalue()
		{
			DynValue res = new Script().DoString(@"
				local function counter()
					local n = 0
					return function() n = n + 1 return n end, function() return n end
				end
				local inc1, get1 = counter()
				local inc2, get2 = counter()
				inc1() inc1() inc2()
				return get1() .. ',' .. get2()");

			Assert.AreEqual("2,1", res.String);
		}

		[Test]
		public void ClosureUpvalueNamesAndOrder()
		{
			// Names and order as debug.getupvalue reports them, and the same through the host API.
			Script s = new Script(CoreModules.Preset_Complete);
			DynValue res = s.DoString(@"
				local a, b, c = 1, 'two', true
				local function f() return c, a, b, print end
				local names = {}
				local i = 1
				while true do
					local name, value = debug.getupvalue(f, i)
					if name == nil then break end
					names[#names + 1] = name .. '=' .. (type(value) == 'table' and 'table' or tostring(value))
					i = i + 1
				end
				return table.concat(names, ' '), f");

			// A function that uses no global has _ENV after the variables it uses. Lua does not have it there.
			Assert.AreEqual("c=true a=1 b=two _ENV=table", res.Tuple[0].String);

			Closure f = res.Tuple[1].Function;
			Assert.AreEqual(4, f.GetUpvaluesCount());
			Assert.AreEqual("c", f.GetUpvalueName(0));
			Assert.AreEqual("a", f.GetUpvalueName(1));
			Assert.AreEqual("b", f.GetUpvalueName(2));
			Assert.AreEqual(WellKnownSymbols.ENV, f.GetUpvalueName(3));
			Assert.AreEqual(Closure.UpvaluesType.Closure, f.GetUpvaluesType());
		}

		[Test]
		public void ClosureWithOnlyEnvSurvivesDump()
		{
			Script s = new Script();
			DynValue f = s.DoString("x = 5 return function(y) return x + y end");

			Assert.AreEqual(Closure.UpvaluesType.Environment, f.Function.GetUpvaluesType());

			var ms = new System.IO.MemoryStream();
			s.Dump(f, ms);
			ms.Position = 0;

			DynValue g = s.LoadStream(ms);
			Assert.AreEqual(7, s.Call(g, 2).Number);
		}

		[Test]
		public void ClosuresOfACallThatFailedKeepTheirUpvalues()
		{
			// The host catches the error and calls on: the place on the stack where x was belongs to the next call.
			Script s = new Script();
			s.DoString(@"
				function busy(...) local a, b, c, d, e, f, g, h = ... return h or a end");
			var host = new System.InvalidOperationException("host");
			s.Globals["boom"] = (System.Action)(() => { throw host; });
			s.Globals["callFails"] = DynValue.NewCallback((ctx, args) =>
			{
				try { return ctx.Call(args[0], args[1]); }
				catch (System.Exception) { return DynValue.Nil; }
			});

			foreach (string stop in new[] { "error('stop')", "boom()", "local t = nil; t.x = 1" })
			{
				foreach (System.Action<DynValue> call in new System.Action<DynValue>[]
				{
					f => Assert.Catch<System.Exception>(() => s.Call(f)),
					f => Assert.Catch<System.Exception>(() => f.Function.Call(DynValue.True)),
					f => s.Call(s.Globals["callFails"], f, DynValue.True),
					f => Assert.Catch<System.Exception>(() => f.Function.Call<int, int>(1)),
				})
				{
					DynValue fail = s.DoString("return function(a) local x, y = 'kept', 1 get = function() y = y + 1 return x .. y end " + stop + " end");
					call(fail);

					for (int i = 2; i < 5; i++)
					{
						Assert.AreEqual(8, s.Call(s.Globals["busy"], 1, 2, 3, 4, 5, 6, 7, 8).Number);
						Assert.AreEqual("kept" + i, s.Call(s.Globals["get"]).String, stop);
					}
				}
			}
		}

		// Of Lua 5.2.4 and 5.5.1, but for the _ENV at the end of a function that uses no global.
		[EveryLuaVersion]
		[Test]
		public void ClosureUpvaluesAreInTheOrderOfLua()
		{
			DynValue r = new Script(CoreModules.Preset_Complete).DoString(@"
				local out = {}
				local function show(f)
					local names = {}
					for i = 1, 9 do local n = debug.getupvalue(f, i) if not n then break end names[i] = n end
					out[#out + 1] = table.concat(names, ' ')
				end
				local a, b, c = 1, 2, 3
				show(function() print(a) end)
				show(function() return a, print, b end)
				show(function() x = a end)
				show(function() local function g() return b, print end return a end)
				show(function() local function g() return 1 end return a, print end)
				show(function() return function() return function() return c end, a end, print, b end)
				show(function() return a, b end)
				show(function() end)
				show(function() local function g() return b end return a end)
				show(function(_ENV) return x, a end)
				return table.concat(out, ',')");
			Assert.AreEqual("_ENV a,a _ENV b,_ENV a,b _ENV a,a _ENV,c a _ENV b,a b _ENV,_ENV,b a _ENV,a _ENV", r.String);
		}

		// dynamic.eval finds the environment of its caller as an upvalue, also in a function that uses no global. The
		// script's own globals would let a sandboxed chunk out.
		[EveryLuaVersion]
		[Test]
		public void ClosureWithoutGlobalsKeepsItsEnvironment()
		{
			DynValue r = new Script(CoreModules.Preset_Complete).DoString(@"
				tag = 'real'
				local d = dynamic.eval
				local f = load([[
					local d = d
					local function f() return d('tag') end
					local function g() return (function() return d('tag') end)() end
					return f(), g(), (function() local a = 1 return (function() return d('tag'), a end)() end)()]], 'x', 't', { tag = 'sandbox', d = d })
				local x, y, z = f()
				local inner = (function() local _ENV = { tag = 'inner' } return (function() return d('tag') end)() end)()
				local param = (function(_ENV) return (function() return (function() return d('tag') end)() end)() end)({ tag = 'param' })
				return table.concat({ x, y, z, inner, param, (function() return d('tag') end)() }, ' ')");
			Assert.AreEqual("sandbox sandbox sandbox inner param real", r.String);
		}

		// setupvalue(g, 1, v) replaced the environment of g, and upvaluejoin changed its second function.
		[EveryLuaVersion]
		[Test]
		public void ClosureUpvaluesChangeAsInLua()
		{
			DynValue r = new Script(CoreModules.Preset_Complete).DoString(@"
				local a, p, q = 1, 10, 20
				local function g() return a end
				local function fp() return p end
				local function fq() return q end
				local name = debug.setupvalue(g, 1, 'new')
				debug.upvaluejoin(fp, 1, fq, 1)
				q = 30
				local results = { name, g(), a, fp(), fq(), p, tostring(debug.upvalueid(fp, 1) == debug.upvalueid(fq, 1)) }
				for _, call in ipairs { { debug.setupvalue, g, 1 }, { debug.setupvalue, g, 9 }, { debug.upvaluejoin, fp, 9, fq, 1 }, { debug.upvaluejoin, fp, 1, print, 1 } } do
					results[#results + 1] = select(2, pcall(table.unpack(call)))
				end
				results[#results + 1] = select('#', debug.setupvalue(g, 9, 1)) + select('#', debug.getupvalue(print, 1))
				return table.concat(results, '|')");
			Assert.AreEqual("a|new|new|30|30|10|true|bad argument #3 to 'debug.setupvalue' (value expected)|bad argument #3 to 'debug.setupvalue' (value expected)|"
				+ "bad argument #2 to 'debug.upvaluejoin' (invalid upvalue index)|bad argument #4 to 'debug.upvaluejoin' (invalid upvalue index)|0", r.String);
		}
	}
}
