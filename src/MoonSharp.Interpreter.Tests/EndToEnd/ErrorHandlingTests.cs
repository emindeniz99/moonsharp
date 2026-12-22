using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class ErrorHandlingTests
	{
		[Test]
		public void PCallMultipleReturns()
		{
			string script = @"return pcall(function() return 1,2,3 end)";

			Script S = new Script();
			var res = S.DoString(script);

			Assert.AreEqual(DataType.Tuple, res.Type);
			Assert.AreEqual(4, res.Tuple.Length);
			Assert.AreEqual(true, res.Tuple[0].Boolean);
			Assert.AreEqual(1, res.Tuple[1].Number);
			Assert.AreEqual(2, res.Tuple[2].Number);
			Assert.AreEqual(3, res.Tuple[3].Number);
		}

		[Test]
		public void Errors_PCall_ClrFunction()
		{
			string script = @"
				r, msg = pcall(assert, false, 'catched')
				return r, msg;
								";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.Tuple, res.Type);
			Assert.AreEqual(2, res.Tuple.Length);
			Assert.AreEqual(DataType.Boolean, res.Tuple[0].Type);
			Assert.AreEqual(DataType.String, res.Tuple[1].Type);
			Assert.AreEqual(false, res.Tuple[0].Boolean);
		}

		[Test]
		public void Errors_PCall_Multiples()
		{
			string script = @"
function try(fn)
	local x, y = pcall(fn)
	
	if (x) then
		return y
	else
		return '!'
	end
end

function a()
	return try(b) .. 'a';
end

function b()
	return try(c) .. 'b';
end

function c()
	return try(d) .. 'c';
end

function d()
	local t = { } .. 'x'
end


return a()
";

			DynValue res = Script.RunString(script);

			Assert.AreEqual(DataType.String, res.Type);
			Assert.AreEqual("!cba", res.String);
		}

		[Test]
		public void Errors_TryCatch_Multiples()
		{
			string script = @"
function a()
	return try(b) .. 'a';
end

function b()
	return try(c) .. 'b';
end

function c()
	return try(d) .. 'c';
end

function d()
	local t = { } .. 'x'
end


return a()
";
			Script S = new Script(CoreModules.None);

			S.Globals["try"] = DynValue.NewCallback((c, a) =>
			{
				try
				{
					var v = a[0].Function.Call();
					return v;
				}
				catch (ScriptRuntimeException)
				{
					return DynValue.NewString("!");
				}
			});


			DynValue res = S.DoString(script);

			Assert.AreEqual(DataType.String, res.Type);
			Assert.AreEqual("!cba", res.String);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		private DynValue MethodWithError()
		{
			throw new NullReferenceException();
		}
		
		[Test]
		public void Errors_Get_OriginalException()
		{
			string luaScript = 
@"
	callMethodWithError();
";
			Script script = new Script(CoreModules.None);

			script.Globals["callMethodWithError"] = DynValue.NewCallback((c, a) => MethodWithError());

			var exception = Assert.Throws<NullReferenceException>(() => script.DoString(luaScript));
			AssertOriginalExceptionFrame(exception, typeof(ErrorHandlingTests));
		}

		private class ClassWithMember
		{
			[MethodImpl(MethodImplOptions.NoInlining)]
			public void MethodWithError()
			{
				throw new NullReferenceException();
			}
		}
		
		[Test]
		public void Errors_Get_OriginalException_WhenUsingMember()
		{
			string luaScript = 
				@"
	objectWithMethod.MethodWithError();
";
			Script script = new Script(CoreModules.None);
			
			UserData.RegisterType<ClassWithMember>();

			script.Globals["objectWithMethod"] = new ClassWithMember();

			var exception = Assert.Throws<NullReferenceException>(() => script.DoString(luaScript));
			AssertOriginalExceptionFrame(exception, typeof(ClassWithMember));
		}

		private class ClassWithReflectedMember
		{
			[MethodImpl(MethodImplOptions.NoInlining)]
			public void MethodWithError()
			{
				throw new NullReferenceException();
			}
		}

		// AOT platforms (IL2CPP, iOS) always call through reflection, which wrapped the exception in a
		// TargetInvocationException, so hosts there caught a different type than on .NET or Mono.
		[Test]
		public void Errors_Get_OriginalException_WhenUsingMemberThroughReflection()
		{
			Script script = new Script(CoreModules.None);

			UserData.RegisterType<ClassWithReflectedMember>(InteropAccessMode.Reflection);

			script.Globals["objectWithMethod"] = new ClassWithReflectedMember();

			var exception = Assert.Throws<NullReferenceException>(() => script.DoString("objectWithMethod.MethodWithError()"));
			AssertOriginalExceptionFrame(exception, typeof(ClassWithReflectedMember));
		}

		private class ClassWithReflectedProperty
		{
			public int Value
			{
				get { throw new InvalidOperationException("getter"); }
				set { throw new InvalidOperationException("setter"); }
			}
		}

		// Property accessors go through reflection the same way.
		[Test]
		public void Errors_Get_OriginalException_WhenUsingPropertyThroughReflection()
		{
			Script script = new Script(CoreModules.None);

			UserData.RegisterType<ClassWithReflectedProperty>(InteropAccessMode.Reflection);

			script.Globals["obj"] = new ClassWithReflectedProperty();

			Assert.AreEqual("getter", Assert.Throws<InvalidOperationException>(() => script.DoString("return obj.Value")).Message);
			Assert.AreEqual("setter", Assert.Throws<InvalidOperationException>(() => script.DoString("obj.Value = 1")).Message);
		}

		// A long-lived Script (a game session, a server worker) must survive any number of failed calls.
		// Each failed call used to leave the function, its arguments and the argument count on the value
		// stack, so the Script broke for good after 131072 / (args + 2) errors.
		[Test]
		public void Errors_ScriptStaysUsableAfterManyFailedCalls()
		{
			Script S = new Script(CoreModules.None);
			DynValue fail = S.DoString("return function(...) error('failed') end");

			// 10 arguments leaked 12 slots per call, so this loop overflowed the old stack.
			for (int i = 0; i < 12000; i++)
				Assert.Throws<ScriptRuntimeException>(() => S.Call(fail, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10));

			Assert.AreEqual(2, S.DoString("return 1 + 1").Number);
		}

		[Test]
		public void Errors_ScriptStaysUsableAfterManyClrExceptions()
		{
			Script S = new Script(CoreModules.None);
			S.Globals["throwing"] = (Action)(() => { throw new InvalidOperationException("host failure"); });
			DynValue fail = S.DoString("return function(...) throwing() end");

			for (int i = 0; i < 12000; i++)
				Assert.Throws<InvalidOperationException>(() => S.Call(fail, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10));

			Assert.AreEqual(2, S.DoString("return 1 + 1").Number);
		}

		// Lua reports runaway recursion as a "stack overflow" error that pcall can catch.
		[Test]
		public void Errors_StackOverflowIsCatchableByPcall()
		{
			Script S = new Script(CoreModules.Basic | CoreModules.ErrorHandling);
			DynValue res = S.DoString(@"
				local function f() return 1 + f() end
				return pcall(f)");

			Assert.AreEqual(DataType.Tuple, res.Type);
			Assert.AreEqual(false, res.Tuple[0].Boolean);
			StringAssert.Contains("stack overflow", res.Tuple[1].String);
			Assert.AreEqual(2, S.DoString("return 1 + 1").Number);
		}

		[Test]
		public void Errors_UncaughtStackOverflowIsScriptRuntimeException()
		{
			Script S = new Script(CoreModules.None);

			var ex = Assert.Throws<ScriptRuntimeException>(() => S.DoString("local function f() return 1 + f() end return f()"));
			StringAssert.Contains("stack overflow", ex.Message);
			Assert.AreEqual(2, S.DoString("return 1 + 1").Number);
		}

		// The maximum recursion depth must not shrink: scripts that recursed this deep before keep working.
		[Test]
		public void Errors_DeepRecursionBelowLimitStillWorks()
		{
			Script S = new Script(CoreModules.None);
			DynValue res = S.DoString(@"
				local function depth(n) if n == 0 then return 0 end return 1 + depth(n - 1) end
				return depth(30000)");

			Assert.AreEqual(30000, res.Number);
		}

		[Test]
		public void Errors_PcallCatchesSyntaxErrorsRaisedWhileRunning()
		{
			// A compile error raised from running code (require of a broken module, a C# function that
			// loads source) is an error like any other to pcall, as in Lua.
			Script S = new Script();
			S.Globals["compile"] = DynValue.NewCallback((ctx, args) => ctx.GetScript().LoadString(args[0].String));

			DynValue res = S.DoString(@"
				local ok1, e1 = pcall(compile, 'x = = 1')
				local ok2, e2 = pcall(function() return compile('x = = 1') end)
				local ok3, e3 = xpcall(function() return compile('x = = 1') end, function(m) return 'handled: ' .. m end)
				return ok1, e1, ok2, e2, ok3, e3");

			Assert.IsFalse(res.Tuple[0].Boolean);
			StringAssert.Contains("unexpected symbol", res.Tuple[1].String);
			Assert.IsFalse(res.Tuple[2].Boolean);
			StringAssert.Contains("unexpected symbol", res.Tuple[3].String);
			Assert.IsFalse(res.Tuple[4].Boolean);
			StringAssert.StartsWith("handled: ", res.Tuple[5].String);

			// Without pcall the host still gets the SyntaxErrorException.
			Assert.Throws<SyntaxErrorException>(() => S.DoString("compile('x = = 1')"));
		}

		[Test]
		public void Errors_XpcallHandlerIgnoresErrorsAnInnerPcallCatches()
		{
			// The message handler runs for errors that reach its xpcall, once, as in Lua; it used to run for
			// every error raised anywhere below it, even ones an inner pcall had already caught.
			Script S = new Script();
			DynValue res = S.DoString(@"
				local calls = 0
				local function handler(m) calls = calls + 1 return 'handled: ' .. m end
				local ok1 = xpcall(function() pcall(function() error('inner') end) return 'fine' end, handler)
				local before = calls
				local ok2, msg = xpcall(function() local function deep(n) if n == 0 then error('boom') end return deep(n - 1) + 1 end return deep(5) end, handler)
				return before, ok1, calls, ok2, msg");

			Assert.AreEqual(0, res.Tuple[0].Number);
			Assert.IsTrue(res.Tuple[1].Boolean);
			Assert.AreEqual(1, res.Tuple[2].Number);
			Assert.IsFalse(res.Tuple[3].Boolean);
			StringAssert.StartsWith("handled: ", res.Tuple[4].String);
		}

		// A chunk starts with instructions that have no source position. When the value stack overflowed
		// there, the message read "bytecode:<n>: stack overflow"; a cyclic require showed it (a module that
		// requires a module that requires the first). The chunk below reserves 100 locals, so the overflow
		// happens as one of its copies starts.
		[Test]
		public void Errors_StackOverflowAsAChunkStartsHasAPosition()
		{
			Script S = new Script();
			DynValue res = S.DoString(@"
				local names = {}
				for i = 1, 100 do names[i] = 'v' .. i end
				local src = 'local ' .. table.concat(names, ', ') .. ' = 1\nlocal r = f() return r'
				function f() local r = load(src, 'mod')() return r end
				return pcall(f)");

			Assert.IsFalse(res.Tuple[0].Boolean);
			Assert.AreEqual("mod:(1,0-500): stack overflow", res.Tuple[1].String);
		}

		// pcall of a Lua function is set up by the VM (Processor.ProtectedCallOfLuaFunction) instead of by
		// the library function's tail call request. Scripts must not be able to tell the two apart, so the
		// same scenarios run through both: 'pcall' as the library registers it (the VM path) and the same
		// C# function registered by the host, which the VM does not recognise and calls as before. Each
		// line of the log is the number of values and the values one call gave.
		const string ProtectedCallScenarios = @"
return function(pc)
	local log = {}
	local function show(v) if type(v) == 'table' then return 'table:' .. tostring(v.code) end return tostring(v) end
	local function put(...)
		local t = table.pack(...)
		for i = 1, t.n do t[i] = show(t[i]) end
		log[#log + 1] = t.n .. ':' .. table.concat(t, ',')
	end
	local function id(...) return ... end
	local function none() end
	local function two() return 'a', 'b' end

	-- results: none, one, nils, several, cut to one value
	put(pc(none))
	put(pc(id, 1))
	put(pc(id, nil, nil))
	put(pc(id, 1, nil, 3))
	put(pc(two))
	put((pc(two)))
	local ok, a, b, c = pc(two) put(ok, a, b, c)
	local function tail(x) return pc(id, x) end
	put(tail(3))

	-- arguments: a call or '...' in the middle gives one value, at the end all of them
	put(pc(id, two(), two()))
	put(pc(id, none(), none()))
	put(pc(id, (two())))
	local function va(...) return pc(id, ..., ...) end
	put(va('x', 'y'))
	put(va())

	-- errors: position, level 0, a table, no value, a runtime error, nested calls
	put(pc(function() error('e2') end))
	put(pc(function() error('e3', 0) end))
	put(pc(function() error({ code = 7 }) end))
	put(pc(function() error() end))
	put(pc(function() local x = nil return x.y end))
	put(pc(function() return pc(function() error('inner', 0) end) end))
	put(pc(function() local ok, e = pc(error, 'x', 0) error('outer:' .. tostring(e), 0) end))
	local function nest(n) if n == 0 then error('deep', 0) end return pc(nest, n - 1) end
	put(nest(20))

	-- an error in a message handler stays inside its xpcall; xpcall inside and around
	put(pc(function() return (xpcall(function() error('a', 0) end, function(m) error('handler failed', 0) end)) end))
	put(pc(xpcall, function() error('a', 0) end, function(m) return 'h:' .. m end))
	put(xpcall(function() return pc(function() error('b', 0) end) end, function(m) return 'unexpected' end))

	-- callees the library handles: C# functions, __call, values that cannot be called, pcall itself
	put(pc(error, 'e1', 0))
	put(pc(select, '#', none()))
	put(pc(setmetatable({}, { __call = function(self, x) return 'called', x end }), 5))
	put(pc(42))
	put(pc(nil))
	put(pc(pc, id, 9))
	put(pc(pc, error, 'e', 0))

	-- a local captured before the error keeps its value
	local keep
	put(pc(function() local v = 'up' keep = function() return v end error('after', 0) end))
	put(keep())

	-- the value stack is where it was after many calls, failed or not
	local sum = 0
	for i = 1, 300 do
		local ok, v = pc(function(x) if x % 3 == 0 then error('m', 0) end return x end, i)
		sum = sum + (ok and v or 1)
	end
	put(sum)

	-- a yield inside the protected function, then a result or an error after the resume
	local co = coroutine.create(function(a)
		local ok, r = pc(function(x) local y = coroutine.yield(x + 1) return y end, a)
		put('in', ok, r)
		return pc(function() local y = coroutine.yield('second') error(y, 0) end)
	end)
	put(coroutine.resume(co, 1))
	put(coroutine.resume(co, 'back'))
	put(coroutine.resume(co, 'boom'))
	put(coroutine.status(co))

	-- pcall as the body of a coroutine
	local body = coroutine.create(pc)
	put(coroutine.resume(body, function(x) return coroutine.yield(x) end, 'y1'))
	put(coroutine.resume(body, 'r1'))
	put(coroutine.wrap(pc)(function() error('wrapped', 0) end))

	return table.concat(log, '\n')
end";

		[Test]
		public void Errors_PcallOfLuaFunctionMatchesTheLibraryPath()
		{
			Script S = new Script();
			// It reads its arguments in place, as the library's functions do.
			S.Globals["libpcall"] = new CallbackFunction(MoonSharp.Interpreter.CoreLib.ErrorHandlingModule.pcall, "pcall") { UsesArgumentsOnlyDuringCall = true };
			DynValue scenarios = S.DoString(ProtectedCallScenarios, null, "pc");

			string viaVm = S.Call(scenarios, S.Globals.Get("pcall")).String;
			string viaLibrary = S.Call(scenarios, S.Globals.Get("libpcall")).String;

			string expected = string.Join("\n", new string[]
			{
				"1:true",
				"2:true,1",
				"3:true,nil,nil",
				"4:true,1,nil,3",
				"3:true,a,b",
				"1:true",
				"4:true,a,b,nil",
				"2:true,3",
				"4:true,a,a,b",
				"2:true,nil",
				"2:true,a",
				"4:true,x,x,y",
				"2:true,nil",
				"2:false,pc:(34,24-30): e2",
				"2:false,e3",
				"2:false,pc:(36,24-38): bad argument #1 to 'error' (string expected, got table)",
				"2:false,pc:(37,24-26): bad argument #1 to 'error' (string expected, got no value)",
				"2:false,pc:(38,33-43): attempt to index a nil value",
				"3:true,false,inner",
				"2:false,outer:x",
				"21:true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,false,deep",
				"2:true,false",
				"3:true,false,h:a",
				"3:true,false,b",
				"2:false,e1",
				"2:true,0",
				"3:true,called,5",
				"2:false,attempt to call a number value",
				"2:false,attempt to call a nil value",
				"3:true,true,9",
				"3:true,false,e",
				"2:false,after",
				"1:up",
				"1:30100",
				"2:true,2",
				"3:in,true,back",
				"2:true,second",
				"3:true,false,boom",
				"1:dead",
				"2:true,y1",
				"3:true,true,r1",
				"2:false,wrapped",
			});

			Assert.AreEqual(expected, viaLibrary, "the library path");
			Assert.AreEqual(expected, viaVm, "the VM path");
		}

		[Test]
		public void Errors_PcallReplacedByAScriptIsCalledAsAnyFunction()
		{
			// The VM recognises pcall by the identity of the function the library registered, not by its
			// name: a script or host that replaces the global gets its own function called.
			Script S = new Script();
			DynValue res = S.DoString(@"
				local real = pcall
				pcall = function(f, ...) return 'mine', real(f, ...) end
				return pcall(function(x) return x end, 5)");

			Assert.AreEqual("mine", res.Tuple[0].String);
			Assert.IsTrue(res.Tuple[1].Boolean);
			Assert.AreEqual(5, res.Tuple[2].Number);

			S.Globals["pcall"] = DynValue.NewCallback((ctx, args) => DynValue.NewString("host"), "pcall");
			Assert.AreEqual("host", S.DoString("return pcall(function() error('x') end)").String);
		}

		private static void AssertOriginalExceptionFrame(Exception exception, Type declaringType)
		{
			var frames = new StackTrace(exception).GetFrames();
			Assert.IsNotNull(frames, "Exception should retain its stack frames");
			Assert.IsTrue(frames.Any(frame =>
			{
				var method = frame.GetMethod();
				return method != null && method.DeclaringType == declaringType && method.Name == "MethodWithError";
			}), "Exception should retain the original C# throwing method");
		}

	}
}
