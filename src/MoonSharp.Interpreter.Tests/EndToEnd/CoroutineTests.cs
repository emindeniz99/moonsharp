using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	class CoroutineTests
	{
		[Test]
		public void Coroutine_Basic()
		{
			string script = @"
				s = ''

				function foo()
					for i = 1, 4 do
						s = s .. i;
						coroutine.yield();
					end
				end

				function bar()
					for i = 5, 9 do
						s = s .. i;
						coroutine.yield();
					end
				end

				cf = coroutine.create(foo);
				cb = coroutine.create(bar);

				for i = 1, 4 do
					coroutine.resume(cf);
					s = s .. '-';
					coroutine.resume(cb);
					s = s .. ';';
				end

				return s;
				";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.String, res.Type);
			Assert.AreEqual("1-5;2-6;3-7;4-8;", res.String);
		}

		[Test]
		public void Coroutine_Wrap()
		{
			string script = @"
				s = ''

				function foo()
					for i = 1, 4 do
						s = s .. i;
						coroutine.yield();
					end
				end

				function bar()
					for i = 5, 9 do
						s = s .. i;
						coroutine.yield();
					end
				end

				cf = coroutine.wrap(foo);
				cb = coroutine.wrap(bar);

				for i = 1, 4 do
					cf();
					s = s .. '-';
					cb();
					s = s .. ';';
				end

				return s;
				";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.String, res.Type);
			Assert.AreEqual("1-5;2-6;3-7;4-8;", res.String);
		}

		[Test]
		public void Coroutine_ClrBoundaryHandling()
		{
			string code = @"
				function a()
					callback(b)
				end

				function b()
					coroutine.yield();
				end						

				c = coroutine.create(a);

				return coroutine.resume(c);		
				";

			// Load the code and get the returned function
			Script script = new Script();

			script.Globals["callback"] = DynValue.NewCallback(
				(ctx, args) => args[0].Function.Call()
				);

			DynValue ret = script.DoString(code);

			Assert.AreEqual(DataType.Tuple, ret.Type);
			Assert.AreEqual(2, ret.Tuple.Length);
			Assert.AreEqual(DataType.Boolean, ret.Tuple[0].Type);
			Assert.AreEqual(false, ret.Tuple[0].Boolean);
			Assert.AreEqual(DataType.String, ret.Tuple[1].Type);
			Assert.IsTrue(ret.Tuple[1].String.EndsWith("attempt to yield across a CLR-call boundary"));
		}

		[Test]
		public void Coroutine_VariousErrorHandling()
		{
			string last = "";
			string code = @"

function checkresume(step, ex, ey)
	local x, y = coroutine.resume(c)
	
	assert(x == ex, 'Step ' .. step .. ': ' .. tostring(ex) .. ' was expected, got ' .. tostring(x));
	assert(y:endsWith(ey), 'Step ' .. step .. ': ' .. tostring(ey) .. ' was expected, got ' .. tostring(y));
end


t = { }
m = { __tostring = function() print('2'); coroutine.yield(); print('3'); end }

setmetatable(t, m);


function a()
	checkresume(1, false, 'cannot resume non-suspended coroutine');
	coroutine.yield('ok');
	print(t);
	coroutine.yield('ok'); 
end

c = coroutine.create(a);

checkresume(2, true, 'ok');
checkresume(3, false, 'attempt to yield across a CLR-call boundary');
checkresume(4, false, 'cannot resume dead coroutine');
checkresume(5, false, 'cannot resume dead coroutine');
checkresume(6, false, 'cannot resume dead coroutine');

				";

			// Load the code and get the returned function
			Script script = new Script();

			script.Options.DebugPrint = (s) => last = s;

			script.DoString(code);

			Assert.AreEqual(last, "2");
		}

		[Test]
		public void Coroutine_Direct_Resume()
		{
			string code = @"
				return function()
					local x = 0
					while true do
						x = x + 1
						coroutine.yield(x)
						if (x > 5) then
							return 7
						end
					end
				end
				";

			// Load the code and get the returned function
			Script script = new Script();
			DynValue function = script.DoString(code);

			// Create the coroutine in C#
			DynValue coroutine = script.CreateCoroutine(function);

			// Loop the coroutine 
			string ret = "";
			while (coroutine.Coroutine.State != CoroutineState.Dead)
			{
				DynValue x = coroutine.Coroutine.Resume();
				ret = ret + x.ToString();
			}

			Assert.AreEqual("1234567", ret);
		}


		[Test]
		public void Coroutine_Direct_AsEnumerable()
		{
			string code = @"
				return function()
					local x = 0
					while true do
						x = x + 1
						coroutine.yield(x)
						if (x > 5) then
							return 7
						end
					end
				end
				";

			// Load the code and get the returned function
			Script script = new Script();
			DynValue function = script.DoString(code);

			// Create the coroutine in C#
			DynValue coroutine = script.CreateCoroutine(function);

			// Loop the coroutine 
			string ret = "";

			foreach (DynValue x in coroutine.Coroutine.AsTypedEnumerable())
			{
				ret = ret + x.ToString();
			}

			Assert.AreEqual("1234567", ret);
		}


		[Test]
		public void Coroutine_AutoYield()
		{
			string code = @"
				function fib(n)
					if (n == 0 or n == 1) then
						return 1;
					else
						return fib(n - 1) + fib(n - 2);
					end
				end
				";

			// Load the code and get the returned function
			Script script = new Script(CoreModules.None);
			script.DoString(code);

			// get the function
			DynValue function = script.Globals.Get("fib");

			// Create the coroutine in C#
			DynValue coroutine = script.CreateCoroutine(function);

			// Set the automatic yield counter every 10 instructions. 
			// 10 is a too small! Use a much bigger value in your code to avoid interrupting too often!
			coroutine.Coroutine.AutoYieldCounter = 10;

			int cycles = 0;
			DynValue result = null;

			// Cycle until we get that the coroutine has returned something useful and not an automatic yield..
			for (result = coroutine.Coroutine.Resume(8); 
				result.Type == DataType.YieldRequest;
				result = coroutine.Coroutine.Resume()) 
			{
				cycles += 1;
			}

			// Check the values of the operation
			Assert.AreEqual(DataType.Number, result.Type);
			Assert.AreEqual(34, result.Number);

			// Check the autoyield actually triggered
			Assert.IsTrue(cycles > 10);
		}

		// Hosts create coroutines freely (one per running task or animation). Each one used to
		// allocate two 131072-slot stacks, about 2 MB, before running a single instruction.
		[Test]
		public void Coroutine_IdleCoroutinesRetainLittleMemory()
		{
			Script S = new Script(CoreModules.Coroutine);
			DynValue body = S.DoString("return function() coroutine.yield(1) end");
			var keep = new List<DynValue>();

			long before = GC.GetTotalMemory(true);

			for (int i = 0; i < 200; i++)
				keep.Add(S.CreateCoroutine(body));

			long perCoroutine = (GC.GetTotalMemory(true) - before) / keep.Count;
			GC.KeepAlive(keep);

			Assert.Less(perCoroutine, 64 * 1024, "bytes retained per idle coroutine");
		}

		// Stacks grow on demand, and a coroutine must still reach the full depth.
		[Test]
		public void Coroutine_DeepRecursionInsideCoroutine()
		{
			Script S = new Script(CoreModules.Coroutine);
			DynValue res = S.DoString(@"
				local function depth(n) if n == 0 then return 0 end return 1 + depth(n - 1) end
				local co = coroutine.create(function() coroutine.yield(depth(30000)) end)
				local ok, v = coroutine.resume(co)
				return v");

			Assert.AreEqual(30000, res.Number);
		}

		[Test]
		public void Coroutine_BodyCanBeACSharpFunction()
		{
			// Lua accepts any function as a coroutine body, C# functions included.
			DynValue r = new Script().DoString(@"
				local ok1, a, b = coroutine.resume(coroutine.create(select), 2, 'x', 'y', 'z')
				local up = coroutine.wrap(string.upper)('abc')

				local co = coroutine.create(error)
				local ok2, msg = coroutine.resume(co, 'boom', 0)
				return ok1, a, b, up, ok2, msg, coroutine.status(co)");

			Assert.IsTrue(r.Tuple[0].Boolean);
			Assert.AreEqual("y", r.Tuple[1].String);
			Assert.AreEqual("z", r.Tuple[2].String);
			Assert.AreEqual("ABC", r.Tuple[3].String);
			Assert.IsFalse(r.Tuple[4].Boolean);
			Assert.AreEqual("boom", r.Tuple[5].String);
			Assert.AreEqual("dead", r.Tuple[6].String);
		}

		[Test]
		public void Coroutine_CSharpBodyCanYieldAndTailCall()
		{
			DynValue r = new Script().DoString(@"
				-- coroutine.yield as the body: the first resume yields its arguments, the second
				-- resume's arguments are the body's results.
				local co = coroutine.create(coroutine.yield)
				local s0 = coroutine.status(co)
				local ok1, y = coroutine.resume(co, 1)
				local s1 = coroutine.status(co)
				local ok2, z = coroutine.resume(co, 2)
				local s2 = coroutine.status(co)
				local ok3 = coroutine.resume(co)

				-- pcall as the body runs the Lua function it is given, which may yield.
				local p = coroutine.create(pcall)
				local okA, v = coroutine.resume(p, function() coroutine.yield(5) return 7 end)
				local okB, pcallOk, w = coroutine.resume(p)
				return s0, ok1, y, s1, ok2, z, s2, ok3, okA, v, okB, pcallOk, w");

			object[] expected = { "suspended", true, 1.0, "suspended", true, 2.0, "dead", false, true, 5.0, true, true, 7.0 };

			for (int i = 0; i < expected.Length; i++)
			{
				DynValue v = r.Tuple[i];
				object actual = v.Type == DataType.Boolean ? (object)v.Boolean : v.Type == DataType.Number ? (object)v.Number : v.String;
				Assert.AreEqual(expected[i], actual, "result " + (i + 1));
			}
		}

		[Test]
		public void Coroutine_HostCanResumeACSharpBody()
		{
			Script s = new Script();
			DynValue body = DynValue.NewCallback((ctx, args) => DynValue.NewNumber(args[0].Number * 2));
			DynValue co = s.CreateCoroutine(body);

			Assert.AreEqual(CoroutineState.NotStarted, co.Coroutine.State);
			Assert.AreEqual(42, co.Coroutine.Resume(DynValue.NewNumber(21)).Number);
			Assert.AreEqual(CoroutineState.Dead, co.Coroutine.State);
		}

		[Test]
		public void Coroutine_ValuesInBothDirections()
		{
			// Every count of values through yield and resume, nil holes included, with one coroutine
			// yielding many times (it reuses its yield request) and a host resume in between.
			Script s = new Script();
			DynValue r = s.DoString(@"
				local function pack(...) return select('#', ...), table.concat((function(...) local t = {} for i = 1, select('#', ...) do t[i] = tostring((select(i, ...))) end return t end)(...), ',') end
				local log = {}
				local co = coroutine.create(function(...)
					log[#log + 1] = table.concat({ pack(...) }, ':')
					log[#log + 1] = table.concat({ pack(coroutine.yield()) }, ':')
					log[#log + 1] = table.concat({ pack(coroutine.yield(1)) }, ':')
					log[#log + 1] = table.concat({ pack(coroutine.yield(1, nil, 3)) }, ':')
					return 'done', nil
				end)
				local out = {}
				out[#out + 1] = table.concat({ pack(select(2, coroutine.resume(co, 'a'))) }, ':')
				out[#out + 1] = table.concat({ pack(select(2, coroutine.resume(co))) }, ':')
				out[#out + 1] = table.concat({ pack(select(2, coroutine.resume(co, 'x', nil))) }, ':')
				out[#out + 1] = table.concat({ pack(select(2, coroutine.resume(co, nil, 'y'))) }, ':')
				local w = coroutine.wrap(function(a) local b, c = coroutine.yield(a + 1) return b + c end)
				out[#out + 1] = w(1) .. ',' .. w(2, 3)
				return table.concat(log, ' | '), table.concat(out, ' | ')");

			// The output of lua5.2 for the same script: no values arrive as no values, not as one nil
			// (upstream #287), in both directions.
			Assert.AreEqual("1:a | 0: | 2:x,nil | 2:nil,y", r.Tuple[0].String);
			Assert.AreEqual("0: | 1:1 | 3:1,nil,3 | 2:done,nil | 2,5", r.Tuple[1].String);
		}

		[Test]
		public void Coroutine_YieldRequestsOfTwoCoroutinesStaySeparate()
		{
			// Each coroutine reuses its own yield request; a coroutine resuming another one in between must
			// not see the other's values.
			DynValue r = new Script().DoString(@"
				local inner = coroutine.wrap(function() for i = 1, 3 do coroutine.yield('in' .. i) end end)
				local outer = coroutine.wrap(function() for i = 1, 3 do local v = inner() coroutine.yield('out' .. i .. v) end end)
				return outer() .. outer() .. outer()");

			Assert.AreEqual("out1in1out2in2out3in3", r.String);
		}

			[Test]
		public void Coroutine_YieldAndResumeShapesFollowLua52()
		{
			// Yielded values wait in a buffer of the coroutine and coroutine.wrap hands one value to its caller
			// without a DynValue: every shape of yield and resume still gives lua5.2's (5.2.4) results.
			const string expected =
				"start,a,b\n" +
				"\n" +
				"got,x,y\n" +
				"1,nil,3\n" +
				"got,z\n" +
				"nil\n" +
				"\n" +
				"s,nil,e\n" +
				"inpcall,9\n" +
				"pcall,true,r1,r2\n" +
				"done,7\n" +
				"true,2,4,5\n" +
				"true,42\n" +
				"false,cannot resume dead coroutine\n" +
				"1,1\n" +
				"2,4\n" +
				"3,9\n" +
				"i1\n" +
				"i2\n" +
				"1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20\n";

			Assert.AreEqual(expected.TrimEnd('\n'), new Script().DoString(@"
				local out = {}
				local function put(...) local t = {} for i = 1, select('#', ...) do t[i] = tostring((select(i, ...))) end out[#out + 1] = table.concat(t, ',') end
				local function none() end
				local co = coroutine.wrap(function(a, b)
				  put('start', a, b)
				  local x, y = coroutine.yield()
				  put('got', x, y)
				  local z = coroutine.yield(1, nil, 3)
				  put('got', z)
				  coroutine.yield(nil)
				  coroutine.yield(none())
				  coroutine.yield('s', none(), 'e')
				  local p = { pcall(coroutine.yield, 'inpcall', 9) }
				  put('pcall', table.unpack(p))
				  return 'done', 7
				end)
				put(co('a', 'b')) put(co('x', 'y')) put(co('z')) put(co()) put(co()) put(co()) put(co('r1', 'r2'))
				local co2 = coroutine.create(function(...) local n = select('#', ...) local v = coroutine.yield(n, ...) return v * 2 end)
				put(coroutine.resume(co2, 4, 5)) put(coroutine.resume(co2, 21)) put(coroutine.resume(co2))
				local gen = coroutine.wrap(function() for i = 1, 3 do coroutine.yield(i, i * i) end end)
				put(gen()) put(gen()) put(gen())
				local outer = coroutine.wrap(function()
				  local inner = coroutine.wrap(function() coroutine.yield('i1') coroutine.yield('i2') end)
				  coroutine.yield(inner()) coroutine.yield(inner())
				end)
				put(outer()) put(outer())
				local big = coroutine.wrap(function() local t = {} for i = 1, 20 do t[i] = i end coroutine.yield(table.unpack(t)) end)
				put(big())
				return table.concat(out, '\n')").String);
		}

		// Results of Lua 5.2.4, where __len gets its operand twice. The yield was taken for "no such metamethod":
		// an error for arithmetic, and for # and == a value on top of the yield's, which broke the value stack.
		[Test]
		public void Coroutine_MetamethodThatIsYield()
		{
			DynValue r = new Script().DoString(@"
				local out = {}
				for event, f in pairs {
					__add = function(a, b) return a + b end, __pow = function(a, b) return a ^ b end, __unm = function(a) return -a end,
					__concat = function(a, b) return a .. b end, __len = function(a) return #a end, __eq = function(a, b) return a == b end,
					__lt = function(a, b) return a < b end, __le = function(a, b) return a <= b end, __index = function(a) return a.x end,
				} do
					local mt = { [event] = coroutine.yield }
					local a, b = setmetatable({}, mt), setmetatable({}, mt)
					local ok, e = pcall(f, a, b)
					local co = coroutine.wrap(f)
					local first = co(a, b)
					out[#out + 1] = event .. ' ' .. tostring(ok) .. ' ' .. e:match('attempt.*') .. ' ' .. tostring(rawequal(first, a)) .. ' ' .. tostring(co(5))
				end
				table.sort(out)
				return table.concat(out, '\n')");

			string expected = "";

			foreach (string line in new[] { "__add 5", "__concat 5", "__eq true", "__index 5", "__le true", "__len 5", "__lt true", "__pow 5", "__unm 5" })
				expected += (expected == "" ? "" : "\n") + line.Replace(" ", " false attempt to yield from outside a coroutine true ");

			Assert.AreEqual(expected, r.String);
		}
	

		[Test]
		public void Coroutine_ARefusedResumeChangesNothing()
		{
			// The lines are those of Lua 5.2.4.
			string script = @"
				local out = {}
				local function log(...) out[#out + 1] = table.concat({...}, ' ') end
				local function show(ok, v) return tostring(ok) .. ' ' .. tostring(v) end

				local main, ismain = coroutine.running()
				log(show(coroutine.resume(main)))
				log(tostring(select(2, coroutine.running())), coroutine.status(main))

				local a
				a = coroutine.create(function()
					log(show(coroutine.resume(a)))
					log('a in a:', coroutine.status(a))
					local b = coroutine.create(function()
						log('a in b:', coroutine.status(a))
						log(show(coroutine.resume(a)))
						log('a in b:', coroutine.status(a))
					end)
					coroutine.resume(b)
					log(show(coroutine.resume(b)))
					log('a in a:', coroutine.status(a))
					log(show(pcall(coroutine.wrap(function() return coroutine.resume(a) end))))
					log('a in a:', coroutine.status(a))
					coroutine.yield('y')
					return 'done'
				end)
				log(show(coroutine.resume(a)))
				log(coroutine.status(a))
				log(show(coroutine.resume(a)))
				log(show(coroutine.resume(a)))
				log(coroutine.status(a))
				return table.concat(out, '\n')";

			string expected = string.Join("\n", new[] {
				"false cannot resume non-suspended coroutine",
				"true running",
				"false cannot resume non-suspended coroutine",
				"a in a: running",
				"a in b: normal",
				"false cannot resume non-suspended coroutine",
				"a in b: normal",
				"false cannot resume dead coroutine",
				"a in a: running",
				"true false",
				"a in a: running",
				"true y",
				"suspended",
				"true done",
				"false cannot resume dead coroutine",
				"dead" });

			Assert.AreEqual(expected, new Script(CoreModules.Preset_Complete).DoString(script).String);
		}

		[Test]
		public void Coroutine_HostCannotRecycleACoroutineThatRuns()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			DynValue co = null;
			string seen = null;

			script.Globals["again"] = (Action)(() =>
			{
				Assert.Throws<ScriptRuntimeException>(() => co.Coroutine.Resume());
				seen = co.Coroutine.State.ToString();
				Assert.Throws<InvalidOperationException>(() => script.RecycleCoroutine(co.Coroutine, script.DoString("return function() end")));
			});

			co = script.CreateCoroutine(script.DoString("return function(a, b) local x = a + b; again(); coroutine.yield(x); return x + 1 end"));

			Assert.AreEqual(3.0, co.Coroutine.Resume(DynValue.NewNumber(1), DynValue.NewNumber(2)).Number);
			Assert.AreEqual("Running", seen);
			Assert.AreEqual(CoroutineState.Suspended, co.Coroutine.State);
			Assert.AreEqual(4.0, co.Coroutine.Resume().Number);
			Assert.AreEqual(CoroutineState.Dead, co.Coroutine.State);
			Assert.Throws<ScriptRuntimeException>(() => co.Coroutine.Resume());
			Assert.AreEqual(CoroutineState.Dead, co.Coroutine.State);
		}

		// A coroutine with an AutoYieldCounter that a script resumes: the forced yields are the host's, the
		// script sees what it sees without a counter.
		static Script ScriptWithBudget()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			script.Globals["budget"] = (Action<DynValue, int>)((co, n) => co.Coroutine.AutoYieldCounter = n);
			script.DoString(@"
				function sum(a)
					local n = a or 0
					for i = 1, 1000 do n = n + i end
					local got = coroutine.yield(n)
					for i = 1, 1000 do n = n + i end
					return n, got
				end");
			return script;
		}

		[Test]
		public void Coroutine_AScriptThatResumesDoesNotSeeForcedYields()
		{
			DynValue r = ScriptWithBudget().DoString(@"
				local co = coroutine.create(sum)
				budget(co, 50)
				local ok1, n1 = coroutine.resume(co, 1)
				local s = coroutine.status(co)
				local ok2, n2, got = coroutine.resume(co, 'x')
				local w = coroutine.wrap(sum)
				return ok1, n1, s, ok2, n2, got, coroutine.status(co), w(1), select(2, w('y'))");

			Assert.AreEqual("True 500501 suspended True 1001001 x dead 500501 y",
				string.Join(" ", System.Linq.Enumerable.Select(r.Tuple, v => v.ToPrintString().Replace("true", "True"))));

			DynValue viaWrap = ScriptWithBudget().DoString(@"
				local co
				local w = coroutine.wrap(function(a) co = coroutine.running() return sum(a) end)
				local first = w(1)
				budget(co, 50)
				return first, w('z')");

			Assert.AreEqual(500501.0, viaWrap.Tuple[0].Number);
			Assert.AreEqual(1001001.0, viaWrap.Tuple[1].Number);
			Assert.AreEqual("z", viaWrap.Tuple[2].String);
		}

		[Test]
		public void Coroutine_AScriptResumesACoroutineTheHostLeftInAForcedYield()
		{
			Script script = ScriptWithBudget();
			DynValue co = script.CreateCoroutine(script.Globals.Get("sum"));
			co.Coroutine.AutoYieldCounter = 50;
			script.Globals["co"] = co;

			Assert.AreEqual(DataType.YieldRequest, co.Coroutine.Resume(DynValue.NewNumber(1)).Type);
			Assert.AreEqual(CoroutineState.ForceSuspended, co.Coroutine.State);

			// It is not inside coroutine.yield, so the value has no place to go; pcall sees no CLR exception.
			DynValue r = script.DoString("return pcall(coroutine.resume, co, 'dropped')");
			Assert.AreEqual(true, r.Tuple[0].Boolean);
			Assert.AreEqual(true, r.Tuple[1].Boolean);
			Assert.AreEqual(500501.0, r.Tuple[2].Number);
			Assert.AreEqual(CoroutineState.Suspended, co.Coroutine.State);

			// The host drives it again, in slices.
			DynValue last = co.Coroutine.Resume(DynValue.NewString("x"));
			int slices = 0;

			for (; last.Type == DataType.YieldRequest; last = co.Coroutine.Resume())
				slices++;

			Assert.IsTrue(slices > 10);
			Assert.AreEqual(1001001.0, last.Tuple[0].Number);
			Assert.AreEqual("x", last.Tuple[1].String);
		}

		[Test]
		public void Coroutine_AHostDrivenCoroutineResumesOneWithACounter()
		{
			Script script = ScriptWithBudget();
			DynValue outer = script.CreateCoroutine(script.DoString(@"return function()
				local co = coroutine.create(sum)
				budget(co, 50)
				local ok, v = coroutine.resume(co, 1)
				coroutine.yield('first')
				return v
			end"));

			Assert.AreEqual("first", outer.Coroutine.Resume().String);
			Assert.AreEqual(500501.0, outer.Coroutine.Resume().Number);
			Assert.AreEqual(CoroutineState.Dead, outer.Coroutine.State);
		}

		[Test]
		public void Coroutine_AYieldOfMoreValuesThanTheOnesBefore()
		{
			// A coroutine keeps one buffer for the values it yields: a yield of more than fit must get a larger one.
			DynValue r = new Script().DoString(@"
				local co = coroutine.wrap(function()
					coroutine.yield(1)
					coroutine.yield(1, 2, 3, 4, 5)
					coroutine.yield(table.unpack({ 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }))
					coroutine.yield('last')
				end)
				local first = co()
				local five, twelve = { co() }, { co() }
				return first .. ' ' .. table.concat(five, ',') .. ' ' .. table.concat(twelve, ',') .. ' ' .. co()");

			Assert.AreEqual("1 1,2,3,4,5 1,2,3,4,5,6,7,8,9,10,11,12 last", r.String);
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static System.WeakReference YieldAnObject(Script s, DynValue co)
		{
			var target = new object();
			s.Globals["make"] = DynValue.NewCallback((ctx, args) => DynValue.NewTable(new Table(s) { ["host"] = DynValue.FromObject(s, target.GetHashCode()) }));
			DynValue table = co.Coroutine.Resume();
			Assert.AreEqual(DataType.Table, table.Type);
			s.Globals["make"] = DynValue.Nil;
			return new System.WeakReference(table.Table);
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static System.WeakReference RunOne(Script s, string body)
		{
			DynValue co = s.CreateCoroutine(s.DoString("return function() " + body + " end"));
			co.Coroutine.Resume();
			Assert.AreEqual(CoroutineState.Dead, co.Coroutine.State, body);
			return new System.WeakReference(co.Coroutine);
		}

		// The state of the pattern matcher, which a script uses again, kept the last coroutine that had matched.
		[Test]
		public void Coroutine_AFinishedOneIsNotKeptByTheLibrary()
		{
			foreach (bool registers in new[] { false, true })
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.Options.RegisterVm = registers;

				foreach (string body in new[] { "local x = ('abc'):find('b+')", "local x = ('abc'):match('(b)')", "local x = ('abc'):gsub('%a', function(c) return c .. c end)", "for w in ('a b'):gmatch('%a') do end",
					"local x = string.format('%5.2f %s', 1.5, {})", "local t = { 3, 1, 2 } table.sort(t, function(a, b) return a < b end)", "local x = table.concat({ 1, 2 }, ', ')", "pcall(string.rep)", "local x = tostring(setmetatable({}, { __tostring = function() return 'x' end }))" })
				{
					var coroutines = new System.WeakReference[10];

					for (int i = 0; i < coroutines.Length; i++)
						coroutines[i] = RunOne(s, body);

					int alive = 0;
					System.GC.Collect();
					System.GC.WaitForPendingFinalizers();
					System.GC.Collect();

					foreach (System.WeakReference one in coroutines)
						alive += one.IsAlive ? 1 : 0;

					// Unity's and Mono's collectors, with fewer generations, may keep a few, as below.
					Assert.LessOrEqual(alive, System.GC.MaxGeneration < 2 ? 5 : 0, registers + " " + body);
				}
			}
		}

		[Test]
		public void Coroutine_ASuspendedOneDoesNotKeepWhatItYielded()
		{
			// Coroutines that wait can be many and wait for long; what they handed over is the receiver's.
			// Many: Unity's and Mono's collectors take whatever is left on the stack for a reference, so they may keep a few.
			Script s = new Script();
			DynValue function = s.DoString("return function() coroutine.yield((make())) coroutine.yield() end");
			var coroutines = new DynValue[20];
			var yielded = new System.WeakReference[coroutines.Length];

			for (int i = 0; i < coroutines.Length; i++)
			{
				coroutines[i] = s.CreateCoroutine(function);
				yielded[i] = YieldAnObject(s, coroutines[i]);
			}

			System.GC.Collect();
			System.GC.WaitForPendingFinalizers();
			System.GC.Collect();

			int alive = 0;

			foreach (System.WeakReference one in yielded)
				if (one.IsAlive)
					alive++;

			Assert.Less(alive, 5, "objects that a suspended coroutine keeps");

			foreach (DynValue one in coroutines)
				Assert.AreEqual(CoroutineState.Suspended, one.Coroutine.State);

			System.GC.KeepAlive(s);
		}
	}
}
