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

		// The place of a C# error in the log of a game, on each way out of a script. il2cpp of Unity 2021.3 and 2022.3 loses it
		// where an exception filter says no.
		[TestCase(true)]
		[TestCase(false)]
		public void Errors_ACSharpExceptionKeepsItsPlace(bool registers)
		{
			foreach (string code in new[] { "callback()", "delegate()", "return callback()", "call(callback)", "call(function() callback() end)",
				"coroutine.wrap(function() callback() end)()", "coroutine.wrap(callback)()", "pcall(callback)", "('x'):gsub('x', callback)", "table.sort({ 1, 2 }, callback)",
				"return setmetatable({}, { __index = function() callback() end }).x", "call(function() call(function() call(callback) end) end)",
				"coroutine.resume(coroutine.create(callback))", "xpcall(error, callback)", "return ('%s'):format(setmetatable({}, { __tostring = callback }))",
				"do local x <close> = setmetatable({}, { __close = callback }) error('x') end", "local c = coroutine.create(function() "
				+ "local x <close> = setmetatable({}, { __close = callback }) coroutine.yield() end) coroutine.resume(c) coroutine.close(c)" })
			{
				Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				script.Options.RegisterVm = registers;
				script.Globals["callback"] = DynValue.NewCallback((c, a) => MethodWithError());
				script.Globals["delegate"] = (Action)(() => MethodWithError());
				script.Globals["call"] = DynValue.NewCallback((c, a) => c.Call(a[0]));

				var exception = Assert.Throws<NullReferenceException>(() => script.DoString(code), code);
				StringAssert.Contains("MethodWithError", exception.StackTrace, code);
			}
		}

		private class Converted
		{
		}

		[Test]
		public void Errors_ACSharpExceptionOfAConverterKeepsItsPlace()
		{
			var converters = Script.GlobalOptions.CustomConverters;
			converters.SetScriptToClrCustomConversion(DataType.Table, typeof(Converted), v => MethodWithError());

			try
			{
				Script script = new Script();
				script.Globals["take"] = (Action<Converted>)(c => { });
				var exception = Assert.Throws<NullReferenceException>(() => script.DoString("take({})"));
				StringAssert.Contains("MethodWithError", exception.StackTrace);
			}
			finally
			{
				converters.SetScriptToClrCustomConversion(DataType.Table, typeof(Converted), null);
			}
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
			// Register code gets the registers of a function in the call, as Lua does: there the position is that of the call.
			Assert.AreEqual(S.Options.RegisterVm ? "chunk_1:(5,17-45): stack overflow" : "mod:(1,0-500): stack overflow", res.Tuple[1].String);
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

		[Lua52]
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
				"2:false,table:7",
				"2:false,nil",
				"2:false,pc:(38,33-43): attempt to index local 'x' (a nil value)",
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

		// xpcall of a Lua function with a function as message handler is set up by the VM too
		// (Processor.ProtectedCallOfLuaFunction). The same scenarios run through the VM path ('xpcall' as
		// the library registers it) and through the library path (the same C# function registered by the
		// host): results, arguments, error messages and positions, the message handler's calls, tracebacks
		// taken inside the function and inside the handler, and yields across the call.
		const string MessageHandlerScenarios = @"
return function(xp)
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
	local function h(m) return 'h:' .. show(m) end
	local function h2(m) return 'h2:' .. show(m), 'extra' end

	-- results: none, one, nils, several, cut to one value, as a tail call
	put(xp(none, h))
	put(xp(id, h, 1))
	put(xp(id, h, nil, nil))
	put(xp(id, h, 1, nil, 3))
	put(xp(two, h))
	put((xp(two, h)))
	local ok, a, b, c = xp(two, h) put(ok, a, b, c)
	local function tail(x) return xp(id, h, x) end
	put(tail(3))

	-- arguments: a call or '...' in the middle gives one value, at the end all of them
	put(xp(id, h, two(), two()))
	put(xp(id, h, none(), none()))
	put(xp(id, h, (two())))
	local function va(...) return xp(id, h, ..., ...) end
	put(va('x', 'y'))
	put(va())

	-- the function and the handler taken from a call
	local function fh() return id, h, 9 end
	local function hx() return h, 7 end
	put(xp(fh()))
	put(xp(id, hx()))
	put(xp(id, hx(), 8))
	put(xp(function() error('from call', 0) end, hx(), 8))

	-- errors: position, level 0, a table, a runtime error, a handler with two results (the first counts), a C# handler
	put(xp(function() error('e2') end, h))
	put(xp(function() error('e3', 0) end, h))
	put(xp(function() error({ code = 7 }) end, h))
	put(xp(function() local x = nil return x.y end, h))
	put(xp(function(p, q) error('e4:' .. p .. q, 0) end, h2, 'p', 'q'))
	put(xp(function() error('e5', 0) end, string.upper))
	put(pcall(function() return xp(function() error('e6', 0) end, function(m) error('handler failed', 0) end) end))

	-- nested calls: each error reaches the handler of the innermost xpcall around it, once
	put(xp(function() return xp(function() error('inner', 0) end, h) end, h2))
	put(xp(function() local ok, e = xp(error, h, 'x', 0) error('outer:' .. tostring(e), 0) end, h2))
	put(xp(function() xp(function() error('n', 0) end, h) error('o', 0) end, h2))
	local function nest(n) if n == 0 then error('deep', 0) end return xp(nest, h, n - 1) end
	put(nest(20))
	local calls = 0
	local function count(m) calls = calls + 1 return m end
	put(xp(function() pcall(function() error('swallowed', 0) end) return 'fine' end, count))
	put(calls)
	put(xp(function() local function deep(n) if n == 0 then error('boom', 0) end return deep(n - 1) + 1 end return deep(5) end, count))
	put(calls)

	-- the handler changes from call to call, and is made per call
	for i = 1, 6 do
		put(xp(function(x) if x % 3 ~= 0 then error('m' .. x, 0) end return x end, (i % 2 == 0) and h or h2, i))
	end
	for i = 1, 3 do put(xp(function() error('p', 0) end, function(m) return m .. i end)) end

	-- tracebacks from inside the function and from inside the handler
	local function traced() return debug.traceback('in') end
	put(xp(traced, h))
	local function failing() error('tb', 0) end
	put(xp(failing, function(m) return debug.traceback(m) end))
	put(xp(failing, debug.traceback))

	-- callees and handlers the library handles: C# functions, __call, values that cannot be called,
	-- no handler, a handler that is no function, no arguments
	put(xp(error, h, 'e1', 0))
	put(xp(setmetatable({}, { __call = function(self, x) return 'called', x end }), h, 5))
	put(pcall(function() return xp(42, h) end))
	put(pcall(function() return xp(id) end))
	put(pcall(function() return xp(id, nil, 5) end))
	put(pcall(function() return xp(function() error('no handler', 0) end, nil) end))
	put(pcall(function() return xp(id, 'a') end))
	put(pcall(function() return xp() end))
	put(xp(xp, h, id, h2, 9))

	-- a local captured before the error keeps its value
	local keep
	put(xp(function() local v = 'up' keep = function() return v end error('after', 0) end, h))
	put(keep())

	-- the value stack is where it was after many calls, failed or not
	local sum = 0
	for i = 1, 300 do
		local ok, v = xp(function(x) if x % 3 == 0 then error('m', 0) end return x end, h, i)
		sum = sum + (ok and v or 1)
	end
	put(sum)

	-- a yield inside the protected function, then a result or an error after the resume
	local co = coroutine.create(function(a)
		local ok, r = xp(function(x) local y = coroutine.yield(x + 1) return y end, h, a)
		put('in', ok, r)
		return xp(function() local y = coroutine.yield('second') error(y, 0) end, h)
	end)
	put(coroutine.resume(co, 1))
	put(coroutine.resume(co, 'back'))
	put(coroutine.resume(co, 'boom'))
	put(coroutine.status(co))

	-- xpcall as the body of a coroutine
	local body = coroutine.create(xp)
	put(coroutine.resume(body, function(x) return coroutine.yield(x) end, h, 'y1'))
	put(coroutine.resume(body, 'r1'))
	put(coroutine.wrap(xp)(function() error('wrapped', 0) end, h))

	return table.concat(log, '\n')
end";

		static readonly string MessageHandlerExpected = string.Join("\n", new string[]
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
			"2:true,9",
			"2:true,7",
			"2:true,8",
			"2:false,h:from call",
			"2:false,h:xp:(44,24-30): e2",
			"2:false,h:e3",
			"2:false,h:table:7",
			"2:false,h:xp:(47,33-43): attempt to index local 'x' (a nil value)",
			"2:false,h2:e4:pq",
			"2:false,E5",
			"3:true,false,error in error handling",
			"3:true,false,h:inner",
			"2:false,h2:outer:h:x",
			"2:false,h2:o",
			"21:true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,true,false,h:deep",
			"2:true,fine",
			"1:0",
			"2:false,boom",
			"1:1",
			"2:false,h2:m1",
			"2:false,h:m2",
			"2:true,3",
			"2:false,h:m4",
			"2:false,h2:m5",
			"2:true,6",
			"2:false,p1",
			"2:false,p2",
			"2:false,p3",
			"2:true,in",
			"stack traceback:",
			"\txp:(72,25-53): in function <xp:72>",
			"\t[C]: in function 'xp'",
			"\txp:(73,4-19): in function <xp:2>",
			"2:false,tb",
			"stack traceback:",
			"\txp:(75,29-54): in function <xp:75>",
			"\t[C]: in function 'error'",
			"\txp:(74,31-40): in function <xp:74>",
			"\t[C]: in function 'xp'",
			"\txp:(75,4-60): in function <xp:2>",
			"2:false,tb",
			"stack traceback:",
			"\t[C]: in function 'error'",
			"\txp:(74,31-40): in function <xp:74>",
			"\t[C]: in function 'xp'",
			"\txp:(76,4-34): in function <xp:2>",
			"2:false,h:e1",
			"3:true,called,5",
			"3:true,false,h:attempt to call a number value",
			"2:false,xp:(83,22-35): bad argument #2 to 'xpcall' (value expected)",
			"3:true,true,5",
			"3:true,false,error in error handling",
			"2:true,true",
			"2:false,xp:(87,22-33): bad argument #2 to 'xpcall' (value expected)",
			"3:true,true,9",
			"2:false,h:after",
			"1:up",
			"1:30100",
			"2:true,2",
			"3:in,true,back",
			"2:true,second",
			"3:true,false,h:boom",
			"1:dead",
			"2:true,y1",
			"3:true,true,r1",
			"2:false,h:wrapped",
		});

		[Lua52]
		[Test]
		public void Errors_XpcallOfLuaFunctionMatchesTheLibraryPath()
		{
			Script S = new Script(CoreModules.Preset_Complete);
			// It reads its arguments in place, as the library's functions do.
			S.Globals["libxpcall"] = new CallbackFunction(MoonSharp.Interpreter.CoreLib.ErrorHandlingModule.xpcall, "xpcall") { UsesArgumentsOnlyDuringCall = true };
			DynValue scenarios = S.DoString(MessageHandlerScenarios, null, "xp");

			string viaVm = S.Call(scenarios, S.Globals.Get("xpcall")).String;
			string viaLibrary = S.Call(scenarios, S.Globals.Get("libxpcall")).String;

			Assert.AreEqual(MessageHandlerExpected, viaLibrary, "the library path");
			Assert.AreEqual(MessageHandlerExpected, viaVm, "the VM path");
		}

		[Lua52]
		[Test]
		public void Errors_XpcallOfLuaFunctionFromDumpedBytecode()
		{
			// The same scenarios from a dumped and loaded chunk: the dump carries nothing about xpcall, the
			// VM recognises the registered function at the call.
			Script s1 = new Script(CoreModules.Preset_Complete);
			DynValue chunk = s1.LoadString(MessageHandlerScenarios, null, "xp");

			using (System.IO.MemoryStream ms = new System.IO.MemoryStream())
			{
				s1.Dump(chunk, ms);
				ms.Seek(0, System.IO.SeekOrigin.Begin);

				Script s2 = new Script(CoreModules.Preset_Complete);
				DynValue scenarios = s2.Call(s2.LoadStream(ms, null, "xp"));

				Assert.AreEqual(MessageHandlerExpected, s2.Call(scenarios, s2.Globals.Get("xpcall")).String);
			}
		}

		[Test]
		public void Errors_XpcallFrameAsTheDebuggerSeesIt()
		{
			// The frame of the protected function is followed by a C# frame named after xpcall, as when the
			// library's tail call request made it: debuggers and Coroutine.GetStackTrace list it.
			Script S = new Script(CoreModules.Preset_Complete);
			string names = null;

			S.Globals["frames"] = DynValue.NewCallback((ctx, args) =>
			{
				names = string.Join(",", ctx.GetCallingCoroutine().GetStackTrace(0).Select(w => w.Name ?? "?"));
				return DynValue.Nil;
			});
			S.Globals["libxpcall"] = new CallbackFunction(MoonSharp.Interpreter.CoreLib.ErrorHandlingModule.xpcall, "xpcall") { UsesArgumentsOnlyDuringCall = true };

			S.DoString("local function h(m) return m end local function body() frames() end function run(xp) xp(body, h) end");

			S.Call(S.Globals.Get("run"), S.Globals.Get("libxpcall"));
			Assert.AreEqual("?,body (local),xpcall,run", names, "the library path");

			names = null;
			S.Call(S.Globals.Get("run"), S.Globals.Get("xpcall"));
			Assert.AreEqual("?,body (local),xpcall,run", names, "the VM path");
		}

		[Test]
		public void Errors_HostCannotChangeTheSharedStatusOfProtectedCalls()
		{
			// A successful pcall or xpcall of a Lua function returns the shared true. A host that assigns to
			// it must get an error: a write would change true for every script in the process.
			Script S = new Script();

			foreach (string call in new string[] { "pcall(f, 5)", "xpcall(f, function(m) return m end, 5)" })
			{
				DynValue res = S.DoString("local function f(x) return x end return " + call);

				Assert.IsTrue(res.Tuple[0].Boolean, call);
				Assert.Throws<ScriptRuntimeException>(() => res.Tuple[0].Assign(DynValue.False), call);
				Assert.IsTrue(DynValue.True.Boolean, call);
			}
		}

		[Test]
		public void Errors_XpcallReplacedByAScriptIsCalledAsAnyFunction()
		{
			// As for pcall: the VM recognises the function the library registered, not the name.
			Script S = new Script();
			DynValue res = S.DoString(@"
				local real = xpcall
				xpcall = function(f, h, ...) return 'mine', real(f, h, ...) end
				return xpcall(function(x) return x end, function(m) return m end, 5)");

			Assert.AreEqual("mine", res.Tuple[0].String);
			Assert.IsTrue(res.Tuple[1].Boolean);
			Assert.AreEqual(5, res.Tuple[2].Number);

			S.Globals["xpcall"] = DynValue.NewCallback((ctx, args) => DynValue.NewString("host"), "xpcall");
			Assert.AreEqual("host", S.DoString("return xpcall(function() error('x') end, function(m) return m end)").String);
		}

		// Every way an instruction or error and assert raise an error that a pcall of the same loop catches.
		static readonly string[,] RaisedInsideTheLoop =
		{
			{ "error('m')", "chunk:1: m" },
			{ "error('m', 0)", "m" },
			{ "error({})", "table" },
			{ "error()", "nil" },
			{ "assert(false, 'm')", "chunk:1: m" },
			{ "assert(nil)", "chunk:1: assertion failed!" },
			{ "local t; t.x = 1", "chunk:1: attempt to index local 't' (a nil value)" },
			{ "local t; return t.x", "chunk:1: attempt to index local 't' (a nil value)" },
			{ "local t; return t[1]", "chunk:1: attempt to index local 't' (a nil value)" },
			{ "local t = {}; t.x.y = 1", "chunk:1: attempt to index field 'x' (a nil value)" },
			{ "missing()", "chunk:1: attempt to call global 'missing' (a nil value)" },
			{ "local s = 'x'; s:missing()", "chunk:1: attempt to call method 'missing' (a nil value)" },
			{ "local t = {}; local x = 1 + t", "chunk:1: attempt to perform arithmetic on local 't' (a table value)" },
			{ "local t = {}; local x = -t", "chunk:1: attempt to perform arithmetic on local 't' (a table value)" },
			{ "local t = {}; local x = 'x' .. t", "chunk:1: attempt to concatenate local 't' (a table value)" },
			{ "local t; local x = #t", "chunk:1: attempt to get length of local 't' (a nil value)" },
			{ "local t = {}; if t < 1 then end", "chunk:1: attempt to compare table with number" },
			{ "local t = {}; return t <= 'x'", "chunk:1: attempt to compare table with string" },
		};

		[Lua52]
		[Test]
		public void Errors_PcallCatchesWithoutAnException()
		{
			// On .NET a thrown exception costs more than the rest of a failed pcall. (Mono does not count
			// first-chance exceptions, so there this checks the messages only.)
			Script S = new Script();
			S.Options.UseLuaErrorLocations = true;
			int thread = System.Threading.Thread.CurrentThread.ManagedThreadId;
			int exceptions = 0;

			EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> count = (sender, e) =>
			{
				if (System.Threading.Thread.CurrentThread.ManagedThreadId == thread)
					exceptions++;
			};

			AppDomain.CurrentDomain.FirstChanceException += count;

			try
			{
				for (int k = 0; k < RaisedInsideTheLoop.GetLength(0); k++)
				{
					string body = RaisedInsideTheLoop[k, 0];
					DynValue res = S.DoString("local ok, e = pcall(function() " + body + " end) return ok, type(e) == 'string' and e or type(e)", null, "chunk");

					Assert.IsFalse(res.Tuple[0].Boolean, body);
					Assert.AreEqual(RaisedInsideTheLoop[k, 1], res.Tuple[1].String, body);
				}
			}
			finally
			{
				AppDomain.CurrentDomain.FirstChanceException -= count;
			}

			Assert.AreEqual(0, exceptions);
		}

		[Test]
		public void Errors_ErrorCalledByAnythingButTheLoop()
		{
			// error raises without an exception only for the loop's own call instruction: a metamethod call, a
			// library function, a coroutine and a host that call it get the exception. The values are Lua 5.2's.
			DynValue res = new Script().DoString(@"
				local out = {}
				local function try(name, f)
					local ok, e = pcall(f)
					out[#out + 1] = name .. ' ' .. tostring(ok) .. ' ' .. tostring(e)
				end
				local mt = { __index = error, __newindex = error, __call = error, __add = error, __lt = error, __concat = error, __eq = error }
				local o, p = setmetatable({}, mt), setmetatable({}, mt)
				local function kind(f) return function() return type(select(2, pcall(f))) end end
				try('index', kind(function() return o.x end))
				try('newindex', kind(function() o.x = 1 end))
				try('call', kind(function() return o(1) end))
				try('call statement', kind(function() o(1) end))
				try('add', kind(function() return o + 1 end))
				try('lt', kind(function() return o < p end))
				try('if lt', kind(function() if o < p then return 1 end end))
				try('concat', kind(function() return o .. 'x' end))
				try('eq', kind(function() return o == p end))
				try('iterator', function() for a in error, 'stop', 0 do end end)
				try('sort', function() table.sort({ 3, 2, 1 }, function(a, b) error('cmp', 0) end) end)
				try('wrap', function() return select(2, pcall(coroutine.wrap(error), 'w', 0)):sub(-1) end)
				try('resume', function() return select(2, coroutine.resume(coroutine.create(error), 'r', 0)) end)
				try('pcall', function() return select(2, pcall(error, 'p', 0)) end)
				try('pcall pcall', function() return select(3, pcall(pcall, error, 'pp', 0)) end)
				try('xpcall', function() return select(2, xpcall(error, function(m) return m .. '!' end, 'x', 0)) end)
				try('handler', function() return select(2, xpcall(function() error('in', 0) end, function(m) return m .. '!' end)) end)
				try('error in handler', function() return select(2, xpcall(function() error('a', 0) end, function(m) error('b', 0) end)) end)
				try('tail call', function() return error('tail', 0) end)
				try('argument', function() print(1, error('arg', 0)) end)
				local co = coroutine.wrap(function() coroutine.yield(select(2, pcall(function() coroutine.yield('y') error('after', 0) end))) end)
				try('coroutine', function() return co() .. co() end)
				return table.concat(out, '\n')");

			Assert.AreEqual(@"index true string
newindex true string
call true table
call statement true table
add true table
lt true string
if lt true string
concat true string
eq true string
iterator false stop
sort false cmp
wrap true w
resume true r
pcall true p
pcall pcall true pp
xpcall true x!
handler true in!
error in handler true error in error handling
tail call false tail
argument false arg
coroutine true yafter".Replace("\r", ""), res.String);
		}

		[Test]
		public void Errors_HostCallbackThatCallsErrorItself()
		{
			// The context of a host callback is not that of a library function: error throws.
			Script S = new Script();
			S.Globals["fail"] = DynValue.NewCallback((ctx, args) => MoonSharp.Interpreter.CoreLib.BasicModule.error(ctx, args));

			Assert.AreEqual("m", S.DoString("return select(2, pcall(function() fail('m', 0) end))").String);
			Assert.Throws<ScriptRuntimeException>(() => S.Globals.Get("error").Callback.Invoke(S.CreateDynamicExecutionContext(), new DynValue[] { DynValue.NewString("m") }));
		}

		[Test]
		public void PCall_RecursionThroughProtectedCallsEnds()
		{
			// Every pcall catches the error of the next one, so without a limit of its own the recursion went on
			// to the end of the stack, 65,000 frames, and each level then copied a longer result or call stack.
			foreach (string f in new[]
			{
				"return pcall(f)",
				"local a, b = pcall(f) return a, b",
				"pcall(f) error('e')",
				"return xpcall(f, function(m) return m end)",
				"return xpcall(f, debug.traceback)",
				"return pcall(pcall, f)",
				"return pcall(setmetatable({}, { __call = f }))",
				"return pcall(string.gsub, 'a', 'a', f)",
				"return pcall(coroutine.wrap(f))",
				"return coroutine.wrap(f)()",
				"return coroutine.resume(coroutine.create(f))",
				"return pcall(tostring, setmetatable({}, { __tostring = f }))",
			})
			{
				var script = new Script(CoreModules.Preset_Complete);
				script.Options.InterruptHandler = executed => executed > 3000000;
				DynValue calls = script.DoString("local n = 0 local function f() n = n + 1 " + f + " end pcall(f) return n");
				Assert.IsTrue(calls.Number > 20 && calls.Number < 1000, f + ": " + calls.Number);
			}

			// The handler runs in a C# frame of its own with 200 levels of its own.
			Assert.IsTrue(new Script(CoreModules.Preset_Complete).DoString("local n = 0 local function f() n = n + 1 return xpcall(f, f) end f() return n").Number <= 200 * 200);
		}

		[Test]
		public void PCall_TooDeepIsAnErrorOfTheInnermostPCall()
		{
			var script = new Script(CoreModules.Preset_Complete);
			script.Options.UseLuaErrorLocations = true;

			// Lua 5.2.4 gives the same with 199 and 198: lua.c itself takes two of the levels.
			Assert.AreEqual("201 true false C stack overflow 200", script.DoString(@"
				local n = 0
				local function f() n = n + 1 return pcall(f) end
				local r = table.pack(f())
				return table.concat({ r.n, tostring(r[1]), tostring(r[r.n - 1]), r[r.n], n }, ' ')").String);
			Assert.AreEqual("201 true false <C stack overflow> 200", script.DoString(@"
				local n = 0
				local function f() n = n + 1 return xpcall(f, function(m) return '<' .. m .. '>' end) end
				local r = table.pack(f())
				return table.concat({ r.n, tostring(r[1]), tostring(r[r.n - 1]), r[r.n], n }, ' ')").String);
			Assert.AreEqual("done", script.DoString(@"
				local function f(n) if n == 0 then return 'done' end return select(2, pcall(f, n - 1)) end
				return f(190)").String);
		}

		[Test]
		public void DoFileAndRequire_RecursionThroughThemEnds()
		{
			var script = new Script(CoreModules.Preset_Complete);
			script.Options.ScriptLoader = new MoonSharp.Interpreter.Loaders.UnityAssetsScriptLoader(new Dictionary<string, string>
			{
				// The tail call kept the stack from growing, and each round left its source in memory.
				{ "self", "n = n + 1 return dofile('self')" },
				{ "deep", "n = n + 1 local r = dofile('deep') return r" },
				{ "a", "n = n + 1 return require('b')" },
				{ "b", "n = n + 1 return { require('a') }" },
				{ "down", "n = n - 1 return n > 0 and dofile('down') or 'done'" },
			});
			script.Options.InterruptHandler = executed => executed > 1000000;

			foreach (string call in new[] { "dofile, 'self'", "dofile, 'deep'", "require, 'a'" })
			{
				DynValue r = script.DoString("n = 0 local ok, message = pcall(" + call + ") return ok, message, n");
				Assert.IsFalse(r.Tuple[0].Boolean, call);
				StringAssert.EndsWith("C stack overflow", r.Tuple[1].String, call);
				Assert.IsTrue(r.Tuple[2].Number > 150 && r.Tuple[2].Number <= 200, call + ": " + r.Tuple[2].Number);
			}

			Assert.AreEqual("done", script.DoString("n = 150 return dofile('down')").String);
		}

		// debug.debug reads until the end of the input or "cont". Unity has no console: its input is null at once,
		// and debug.debug asked for it forever. An interrupt must end it too, not be printed as an error.
		[Test]
		public void DebugDebug_EndsWithTheInputWithContAndWithAnInterrupt()
		{
			Assert.AreEqual("x = 1|done", DebugConsole("x = 1", "print('x = ' .. x)"));
			Assert.AreEqual("stdin:1: oops|2|done", DebugConsole("error('oops')", "= 1 +", "1", "cont", "print('not read')"));

			var script = new Script(CoreModules.Preset_Complete);
			bool stop = false;
			script.Options.InterruptHandler = executed => stop;
			script.Options.DebugInput = prompt => { Assert.IsFalse(stop, "asked again after the interrupt"); stop = true; return "while true do end"; };
			Assert.Throws<ScriptInterruptedException>(() => script.DoString("debug.debug()"));
		}

		private static string DebugConsole(params string[] lines)
		{
			var script = new Script(CoreModules.Preset_Complete);
			var printed = new List<string>();
			int next = 0;
			script.Options.UseLuaErrorLocations = true;
			script.Options.DebugPrint = printed.Add;
			script.Options.DebugInput = prompt =>
			{
				Assert.IsTrue(next <= lines.Length, "asked again after the end of the input");
				return next++ < lines.Length ? lines[next - 1] : null;
			};
			script.DoString("debug.debug() print('done')");
			return string.Join("|", printed.ToArray());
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

		[Test]
		public void PCall_CatchesATailCallOfAValueThatIsNoFunction()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			Script owner = new Script(CoreModules.Preset_Complete);
			DynValue foreign = owner.DoString("return function() return 'ran in the owner' end");

			// "Call what the script gave me", written as a tail call, and a metamethod of the host's own.
			script.Globals["tailto"] = DynValue.NewCallback((ctx, args) => DynValue.NewTailCallReq(args[0]));
			script.Globals["tailforeign"] = DynValue.NewCallback((ctx, args) => DynValue.NewTailCallReq(foreign));
			script.Globals["describe"] = DynValue.NewCallback((ctx, args) =>
				ctx.GetMetamethodTailCall(args[0], "__describe", args[0]) ?? DynValue.NewString("plain"));

			DynValue r = script.DoString("return pcall(tailto, nil)");
			Assert.AreEqual(false, r.Tuple[0].Boolean);
			StringAssert.Contains("attempt to call a nil value", r.Tuple[1].String);

			r = script.DoString("return xpcall(tailto, function(m) return 'H:' .. tostring(m) end, 'str')");
			Assert.AreEqual(false, r.Tuple[0].Boolean);
			StringAssert.StartsWith("H:", r.Tuple[1].String);
			StringAssert.Contains("attempt to call a string value", r.Tuple[1].String);

			r = script.DoString("return pcall(pcall, tailto, nil)");
			Assert.AreEqual(true, r.Tuple[0].Boolean);
			Assert.AreEqual(false, r.Tuple[1].Boolean);

			r = script.DoString("return pcall(describe, setmetatable({}, { __describe = 5 }))");
			Assert.AreEqual(false, r.Tuple[0].Boolean);
			StringAssert.Contains("attempt to call a number value", r.Tuple[1].String);

			r = script.DoString("return pcall(tailforeign)");
			Assert.AreEqual(false, r.Tuple[0].Boolean);
			StringAssert.Contains("another script", r.Tuple[1].String);

			// In a coroutine the error stays in the pcall as well.
			r = script.DoString("return coroutine.resume(coroutine.create(function() local ok = pcall(tailto, nil) return ok, 'alive' end))");
			Assert.AreEqual(true, r.Tuple[0].Boolean);
			Assert.AreEqual(false, r.Tuple[1].Boolean);
			Assert.AreEqual("alive", r.Tuple[2].String);

			// What worked goes on working.
			Assert.AreEqual("2", script.DoString("return select(2, pcall(tailto, function() return '2' end))").String);
			Assert.AreEqual("plain", script.DoString("return select(2, pcall(describe, {}))").String);
			Assert.AreEqual(7.0, script.DoString("return select(2, pcall(tailto, setmetatable({}, { __call = function() return 7 end })))").Number);
		}

		[Lua52]
		[Test]
		public void Exception_ToStringSaysWhereInTheLuaCode()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			script.Globals["fail"] = (Action)(() => { throw new ScriptRuntimeException("from C#"); });

			foreach (string code in new[] { "local x = nil\nreturn x.y", "local t = {}\n\nerror('custom')", "error({ code = 1 })", "fail()", "return 1 +" })
			{
				InterpreterException ex = null;

				try
				{
					script.DoString(code, null, "game");
				}
				catch (InterpreterException e)
				{
					ex = e;
				}

				Assert.IsNotNull(ex, code);
				Assert.IsNotNull(ex.DecoratedMessage, code);

				string text = ex.ToString();
				StringAssert.StartsWith(ex.GetType().FullName + ": " + ex.DecoratedMessage, text, code);

				// The rest is what every exception prints: the stack trace of the C# side.
				if (ex.StackTrace != null)
					StringAssert.Contains(ex.StackTrace, text, code);
			}

			try
			{
				script.DoString("local x = nil\nreturn x.y", null, "game");
			}
			catch (ScriptRuntimeException e)
			{
				Assert.AreEqual("attempt to index local 'x' (a nil value)", e.Message);
				StringAssert.Contains("game:(2,", e.ToString());
			}

			// Not raised by a script: nothing to add.
			StringAssert.StartsWith("MoonSharp.Interpreter.ScriptRuntimeException: plain", new ScriptRuntimeException("plain").ToString());
		}

		// The handler runs on top of the frames of the error: with both stacks full it had no room, and the
		// script got "error in error handling" where a traceback helps most.
		[Test]
		public void XPCall_ALuaHandlerRunsForAStackOverflow()
		{
			Script script = new Script(CoreModules.Preset_Complete);

			DynValue r = script.DoString(@"
				local function handler(m)
					local function describe(depth) if depth == 0 then return tostring(m) end return describe(depth - 1) .. '' end
					return 'handled: ' .. describe(5)
				end
				local function frames() return 1 + frames() end
				local function values(...) return 1 + values(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, ...) end
				local out = {}
				for round = 1, 3 do   -- the room is there again after each overflow
					local ok, m = xpcall(frames, handler)
					out[#out + 1] = tostring(ok) .. ' ' .. (m:find('^handled: .*stack overflow$') and 'handled' or m)
					ok, m = xpcall(values, handler)
					out[#out + 1] = tostring(ok) .. ' ' .. (m:find('^handled: .*stack overflow$') and 'handled' or m)
				end
				-- a handler that overflows itself is still an error in error handling
				local function greedy(m) return greedy(m) .. '' end
				out[#out + 1] = select(2, xpcall(frames, greedy))
				-- and the limit of a function that is no handler is where it was
				local depth = 0
				local function count() depth = depth + 1 return 1 + count() end
				pcall(count)
				local first = depth
				depth = 0
				pcall(count)
				out[#out + 1] = tostring(first == depth)
				return table.concat(out, '; ')");

			Assert.AreEqual("false handled; false handled; false handled; false handled; false handled; false handled; error in error handling; true", r.String);
		}

		// Checked against Lua 5.2.4. A table as the message became the text "table: 0000A1".
		[Lua52]
		[Test]
		public void Errors_TheMessageOfAssertIsAStringOrANumber()
		{
			DynValue r = new Script().DoString(@"
				local function f(...) local ok, e = pcall(assert, ...) return e end
				return f(false, {}), f(nil, true), f(false, 7), f(false, nil), f(false), select('#x', 1, 2), select('#1')");
			Assert.AreEqual("bad argument #2 to 'assert' (string expected, got table)", r.Tuple[0].String);
			Assert.AreEqual("bad argument #2 to 'assert' (string expected, got boolean)", r.Tuple[1].String);
			Assert.AreEqual("7", r.Tuple[2].String);
			Assert.AreEqual("assertion failed!", r.Tuple[3].String);
			Assert.AreEqual("assertion failed!", r.Tuple[4].String);
			Assert.AreEqual(2, r.Tuple[5].Number); // only the first character of '#' counts
			Assert.AreEqual(0, r.Tuple[6].Number);
		}

		[Lua52] // Lua 5.5 follows the chain: Lua55LibraryTests
		[Test]
		public void PCall_Lua52LooksOnceForACallMetamethod()
		{
			// Lua 5.2.4 takes the __call of the value and calls it; a __call that is a table again is no function.
			var script = new Script(CoreModules.Preset_Complete);
			DynValue r = script.DoString(@"
				local f = function(...) return select('#', ...) end
				local one = setmetatable({}, { __call = f })
				local two = setmetatable({}, { __call = one })
				local a, b = pcall(one, 1)
				local c, d = pcall(two, 1)
				return a, b, c, d");

			Assert.AreEqual(true, r.Tuple[0].Boolean);
			Assert.AreEqual(2, r.Tuple[1].Number);
			Assert.AreEqual(false, r.Tuple[2].Boolean);
			Assert.AreEqual("attempt to call a table value", r.Tuple[3].String);
		}

		[Test]
		public void DebugGetLocal_Lua52ListsTheLocalsOfACallToo()
		{
			// What an error handler of a mod or a test framework does: the locals of the function that failed. The
			// answers are those of Lua 5.2.4; the cases as Lua 5.5 are in Lua55LibraryTests.
			var script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52);
			DynValue r = script.DoString(@"
				local function names(level)
					local t, i = {}, 1
					while true do
						local n, v = debug.getlocal(level + 1, i)
						if not n then break end
						if n:sub(1, 1) ~= '(' then t[#t + 1] = n .. '=' .. tostring(v) end
						i = i + 1
					end
					return table.concat(t, ' ')
				end
				local function f(a, ...)
					local x = a * 2
					for i = 1, 1 do x = x + i end
					error('failed')
				end
				local ok, seen = xpcall(f, function(m) return names(2) end, 4, 'more')
				local function g(p) local q = debug.setlocal(1, 1, 'new') return q, p end
				return seen, debug.getlocal(f, 1), g('old')");

			Assert.AreEqual("a=4 x=9", r.Tuple[0].String);
			Assert.AreEqual("a", r.Tuple[1].String);
			Assert.AreEqual("p", r.Tuple[2].String);
			Assert.AreEqual("new", r.Tuple[3].String);
		}
	}
}
