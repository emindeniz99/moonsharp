using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter.Execution;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class TailCallTests
	{
		[Test]
		public void TcoTest_Pre()
		{
			// this just verifies the algorithm for TcoTest_Big
			string script = @"
				function recsum(num, partial)
					if (num == 0) then
						return partial
					else
						return recsum(num - 1, partial + num)
					end
				end
				
				return recsum(10, 0)";


			Script S = new Script();
			var res = S.DoString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(55, res.Number);
		}

		[Test]
		public void TcoTest_Big()
		{
			// calc the sum of the first N numbers in the most stupid way ever to waste stack and trigger TCO..
			// (this could be a simple X*(X+1) / 2... )
			string script = @"
				function recsum(num, partial)
					if (num == 0) then
						return partial
					else
						return recsum(num - 1, partial + num)
					end
				end
				
				return recsum(70000, 0)";


			Script S = new Script();
			var res = S.DoString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(2450035000.0, res.Number);
		}


		[Test]
		public void TailCallFromCLR()
		{
			string script = @"
				function getResult(x)
					return 156*x;  
				end

				return clrtail(9)";


			Script S = new Script();

			S.Globals.Set("clrtail", DynValue.NewCallback((xc, a) =>
			{
				DynValue fn = S.Globals.Get("getResult");
				DynValue k3 = DynValue.NewNumber(a[0].Number / 3);

				return DynValue.NewTailCallReq(fn, k3);
			}));

			var res = S.DoString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(468, res.Number);
		}


		[Test]
		public void CheckToString()
		{
			string script = @"
				return tostring(9)";


			Script S = new Script(CoreModules.Basic);
			var res = S.DoString(script);

			Assert.AreEqual(DataType.String, res.Type);
			Assert.AreEqual("9", res.String);
		}

		[Test]
		public void CheckToStringMeta()
		{
			string script = @"
				t = {}
				m = {
					__tostring = function(v)
						return 'ciao';
					end
				}

				setmetatable(t, m);
				s = tostring(t);

				return (s);";


			Script S = new Script();
			var res = S.DoString(script);

			Assert.AreEqual(DataType.String, res.Type);
			Assert.AreEqual("ciao", res.String);
		}

		sealed class SingleFileLoader : Loaders.ScriptLoaderBase
		{
			public override object LoadFile(string file, Table globalContext) { return "return 'loaded'"; }
			public override bool ScriptFileExists(string name) { return true; }
		}

		// dofile ends with a tail call to the loaded chunk. A host calling it through Script.Call got the
		// internal tail call request back instead of the chunk's result.
		[Test]
		public void ClrFunctionTailCall_FinishedForHostCall()
		{
			var S = new Script();
			S.Options.ScriptLoader = new SingleFileLoader();

			DynValue res = S.Call(S.Globals.Get("dofile"), "a.lua");

			Assert.AreEqual(DataType.String, res.Type);
			Assert.AreEqual("loaded", res.String);
		}

		// pcall, xpcall and tostring (with __tostring) end with a tail call that carries a continuation or an
		// error handler. Script.Call handed that internal request to the host as the result, and
		// ScriptExecutionContext.Call refused it ("cannot be called directly"), so a host could not call
		// these library functions at all. Both now finish the call as a Lua caller would.
		[Test]
		public void ClrFunctionTailCall_WithHandlersFinishedForHostCall()
		{
			Script s = new Script();
			s.DoString(@"
				obj = setmetatable({}, { __tostring = function() return 'obj' end })
				bad = setmetatable({}, { __tostring = function() error('bad') end })
				function two(a) return a, a + 1 end
				function fail() error('boom', 0) end");

			DynValue ok = s.Call(s.Globals.Get("pcall"), s.Globals.Get("two"), 1);
			Assert.AreEqual(DataType.Tuple, ok.Type);
			Assert.AreEqual(3, ok.Tuple.Length);
			Assert.AreEqual(true, ok.Tuple[0].Boolean);
			Assert.AreEqual(1, ok.Tuple[1].Number);
			Assert.AreEqual(2, ok.Tuple[2].Number);

			DynValue failed = s.Call(s.Globals.Get("pcall"), s.Globals.Get("fail"));
			Assert.AreEqual(false, failed.Tuple[0].Boolean);
			Assert.AreEqual("boom", failed.Tuple[1].String);

			DynValue str = s.Call(s.Globals.Get("tostring"), s.Globals.Get("obj"));
			Assert.AreEqual(DataType.String, str.Type);
			Assert.AreEqual("obj", str.String);

			// An error of the metamethod reaches the host as a script error.
			Assert.Throws<ScriptRuntimeException>(() => s.Call(s.Globals.Get("tostring"), s.Globals.Get("bad")));

			// The same from inside a host callback.
			s.Globals["viactx"] = DynValue.NewCallback((ctx, args) => ctx.Call(args[0], args.GetArray(1)), "viactx");
			DynValue r = s.DoString(@"
				local a, b, c = viactx(pcall, two, 5)
				return a, b, c, viactx(tostring, obj)");
			Assert.AreEqual(true, r.Tuple[0].Boolean);
			Assert.AreEqual(5, r.Tuple[1].Number);
			Assert.AreEqual(6, r.Tuple[2].Number);
			Assert.AreEqual("obj", r.Tuple[3].String);
		}

		// A C# function that ends with a tail call can ask for a continuation: a C# function that receives
		// the callee's results (tostring checks what __tostring returned, pcall adds true). The VM ran it
		// when the callee was a Lua function and dropped it when the callee was a C# function, so the
		// caller got the callee's raw results.
		static Script WithTailCallingCallbacks()
		{
			Script s = new Script();

			// tail(f, ...) tail-calls f(...) and puts "continued" in front of its results.
			s.Globals["tail"] = DynValue.NewCallback((ctx, args) =>
			{
				DynValue req = DynValue.NewTailCallReq(args[0], args.GetArray(1));
				req.TailCallData.Continuation = new CallbackFunction((c, results) =>
				{
					var values = new List<DynValue> { DynValue.NewString("continued") };
					values.AddRange(results.GetArray());
					return DynValue.NewTuple(values.ToArray());
				}, "continuation");
				return req;
			}, "tail");

			s.Globals["clrvalues"] = DynValue.NewCallback((ctx, args) => DynValue.NewTuple(args.GetArray()), "clrvalues");
			s.Globals["clryield"] = DynValue.NewCallback((ctx, args) => DynValue.NewYieldReq(args.GetArray()), "clryield");
			s.Globals["clrerror"] = DynValue.NewCallback((ctx, args) => { throw new ScriptRuntimeException("clr failed"); }, "clrerror");
			return s;
		}

		[Test]
		public void ClrFunctionTailCall_ContinuationRunsForEveryCallee()
		{
			Script s = WithTailCallingCallbacks();

			DynValue r = s.DoString(@"
				local function luavalues(...) return ... end
				local function join(...) return table.concat({ ... }, ',') end
				return join(tail(luavalues, 1, 2)), join(tail(clrvalues, 1, 2)), join(tail(clrvalues)),
					join(tail(tail, clrvalues, 3)), join(tail(math.abs, -3))");

			Assert.AreEqual("continued,1,2", r.Tuple[0].String);
			Assert.AreEqual("continued,1,2", r.Tuple[1].String);
			Assert.AreEqual("continued", r.Tuple[2].String);
			// Nested requests: each continuation runs once, the inner one first.
			Assert.AreEqual("continued,continued,3", r.Tuple[3].String);
			// A library function the VM calls without a frame still gets the continuation.
			Assert.AreEqual("continued,3", r.Tuple[4].String);
		}

		// The script got the request itself as a value, and an operation on it was an exception that no pcall catches.
		[Test]
		public void ClrFunctionTailCall_AContinuationOrAnErrorHandlerCanEndInATailCall()
		{
			foreach (bool registers in new[] { true, false })
			{
				Script s = WithTailCallingCallbacks();
				s.Options.RegisterVm = registers;

				// chain(f, g, ...): g(...), after f() returned or failed
				s.Globals["chain"] = DynValue.NewCallback((ctx, args) =>
				{
					DynValue then = args[1];
					DynValue[] values = args.GetArray(2);
					var next = new CallbackFunction((c, results) => DynValue.NewTailCallReq(then, values), "next");
					return DynValue.NewTailCallReq(new TailCallData { Function = args[0], Args = new DynValue[0], Continuation = next, ErrorHandler = next });
				}, "chain");

				DynValue r = s.DoString(@"
					local function join(...) local t = { ... } for i = 1, #t do t[i] = tostring(t[i]) end return table.concat(t, ',') end
					local function nothing() end
					local function fails() error('no', 0) end
					local function twice(x) return x * 2, x end
					local out = {}
					for _, f in ipairs { nothing, fails, clrvalues, clrerror } do
						local x, y = chain(f, twice, 5)
						out[#out + 1] = join(x, y, join(chain(f, clrvalues, 1, 2)), join(pcall(chain, f, twice, 7)), join(chain(f, tail, clrvalues, 3)),
							join(pcall(chain, f, fails)), select(2, pcall(chain, f, clrerror)):match('clr failed$'), join(chain(f, chain, f, twice, 1)), tostring(pcall(chain, f, clryield)))
					end
					return table.concat(out, ' ')");

				const string each = "10,5,1,2,true,14,7,continued,3,false,no,clr failed,2,1,false";
				Assert.AreEqual(string.Join(" ", new[] { each, each, each, each }), r.String, "register code " + registers);
			}
		}

		[Test]
		public void ClrFunctionTailCall_ContinuationRunsAfterAYield()
		{
			Script s = WithTailCallingCallbacks();

			DynValue r = s.DoString(@"
				local co = coroutine.create(function(...)
					local got = { tail(clryield, 'out') }
					return table.concat(got, ',')
				end)
				local _, yielded = coroutine.resume(co)
				local _, result = coroutine.resume(co, 'in1', 'in2')
				return yielded, result, coroutine.status(co)");

			Assert.AreEqual("out", r.Tuple[0].String);
			// The values of the resume are the C# callee's results: the continuation sees them.
			Assert.AreEqual("continued,in1,in2", r.Tuple[1].String);
			Assert.AreEqual("dead", r.Tuple[2].String);
		}

		[Test]
		public void ClrFunctionTailCall_ErrorsReachPcallAndSkipTheContinuation()
		{
			Script s = WithTailCallingCallbacks();

			DynValue r = s.DoString(@"
				local ok, e = pcall(function() return tail(clrerror) end)
				local ok2, e2 = pcall(tail, clrerror)
				return ok, e, ok2, e2, select('#', tail(clrvalues, 1))");

			Assert.IsFalse(r.Tuple[0].Boolean);
			StringAssert.EndsWith("clr failed", r.Tuple[1].String);
			Assert.IsFalse(r.Tuple[2].Boolean);
			StringAssert.EndsWith("clr failed", r.Tuple[3].String);
			// The stacks are intact afterwards.
			Assert.AreEqual(2, r.Tuple[4].Number);
		}

		// pcall refused a C# function whose tail call carries a continuation ("cannot be called directly
		// by pcall"), so pcall(tostring, x) failed for any x with a __tostring metamethod, and
		// pcall(coroutine.yield) failed where Lua 5.2 yields. The expectations are lua5.2's output, except
		// for b: MoonSharp's tostring checks what __tostring returns, as Lua 5.3 does.
		[Test]
		public void Pcall_AroundCSharpFunctionsThatTailCallOrYield()
		{
			Script s = WithTailCallingCallbacks();

			DynValue r = s.DoString(@"
				local o = setmetatable({}, { __tostring = function() return 'obj' end })
				local num = setmetatable({}, { __tostring = function() return 7, 8 end })
				local a = { pcall(tostring, o) }
				local b = { pcall(tostring, num) }
				local c = { pcall(pcall, error, 'e') }
				local d = { pcall(tail, clrvalues, 1) }
				local co = coroutine.wrap(function()
					local y = { pcall(coroutine.yield, 'y') }
					return #y, y[1], y[2]
				end)
				co()
				return a[1], a[2], #b, b[2], c[1], c[2], c[3], d[1], d[2], d[3], co('r')");

			Assert.AreEqual(true, r.Tuple[0].Boolean);
			Assert.AreEqual("obj", r.Tuple[1].String);
			// tostring's continuation cuts the results to one and gives a number as a string.
			Assert.AreEqual(2, r.Tuple[2].Number);
			Assert.AreEqual("7", r.Tuple[3].String);
			Assert.AreEqual(true, r.Tuple[4].Boolean);
			Assert.AreEqual(false, r.Tuple[5].Boolean);
			Assert.AreEqual("e", r.Tuple[6].String);
			Assert.AreEqual(true, r.Tuple[7].Boolean);
			Assert.AreEqual("continued", r.Tuple[8].String);
			Assert.AreEqual(1, r.Tuple[9].Number);
			Assert.AreEqual(2, r.Tuple[10].Number);
			Assert.AreEqual(true, r.Tuple[11].Boolean);
			Assert.AreEqual("r", r.Tuple[12].String);
		}

		// A C# __tostring goes through tostring's continuation too: a number becomes a string, as in Lua 5.2
		// (luaL_tolstring), and any other value is returned as it is. Lua 5.5 refuses any other value.
		[Lua52]
		[Test]
		public void ToString_CSharpMetamethodResult()
		{
			Script s55 = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			s55.Options.UseLuaErrorLocations = true; // as Lua, which gives the error of a C function no position
			s55.Globals["clrnumber"] = DynValue.NewCallback((ctx, args) => DynValue.NewNumber(7), "clrnumber");
			s55.Globals["clrtable"] = DynValue.NewCallback((ctx, args) => DynValue.NewTable(ctx.GetScript()), "clrtable");

			Assert.AreEqual("string 7 false '__tostring' must return a string", s55.DoString(@"
				local n = tostring(setmetatable({}, { __tostring = clrnumber }))
				local ok, message = pcall(tostring, setmetatable({}, { __tostring = clrtable }))
				return table.concat({ type(n), n, tostring(ok), message }, ' ')").String);

			Script s = new Script();
			s.Globals["clrnumber"] = DynValue.NewCallback((ctx, args) => DynValue.NewNumber(7), "clrnumber");
			s.Globals["clrtable"] = DynValue.NewCallback((ctx, args) => DynValue.NewTable(ctx.GetScript()), "clrtable");

			DynValue r = s.DoString(@"
				local n = tostring(setmetatable({}, { __tostring = clrnumber }))
				return type(n), n, tostring(setmetatable({}, { __tostring = clrtable }))");

			Assert.AreEqual("string", r.Tuple[0].String);
			Assert.AreEqual("7", r.Tuple[1].String);
			Assert.AreEqual(DataType.Table, r.Tuple[2].Type);
		}
	}
}
