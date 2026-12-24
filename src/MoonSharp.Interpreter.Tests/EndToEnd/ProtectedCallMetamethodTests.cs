using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class ProtectedCallMetamethodTests
	{
		[Test]
		public void ProtectedCall_TableArgumentsAndMultipleReturns()
		{
			Script.RunString(@"
local t = {}
setmetatable(t, { __call = function(self, ...)
    assert(self == t)
    assert(select('#', ...) == 3)
    local a, b, c = ...
    assert(a == 4 and b == nil and c == 6)
    return a, b, c, nil
end })
local function check(r)
    assert(r.n == 5 and r[1] == true)
    assert(r[2] == 4 and r[3] == nil and r[4] == 6 and r[5] == nil)
end
check(table.pack(pcall(t, 4, nil, 6)))
check(table.pack(xpcall(t, function() error('unexpected handler') end, 4, nil, 6)))
");
		}

		// tostring asks the VM to call __tostring. When that is nothing it can call, the function and its argument
		// stayed on the value stack below pcall's result, and the values around the call were those: this gave
		// table, table, false, message.
		[Test]
		public void ProtectedCall_ErrorBeforeATailCallLeavesNothingBehind()
		{
			DynValue r = new Script().DoString(@"
				local t = setmetatable({}, { __tostring = {} })
				local a, b, ok, message = 1, 2, pcall(tostring, t)
				local packed = { pcall(tostring, t) }
				return a, b, ok, message, #packed, (select(3, 'x', 'y', pcall(tostring, t)))");

			Assert.AreEqual(1, r.Tuple[0].Number);
			Assert.AreEqual(2, r.Tuple[1].Number);
			Assert.IsFalse(r.Tuple[2].Boolean);
			StringAssert.Contains("attempt to call a table value", r.Tuple[3].String);
			Assert.AreEqual(2, r.Tuple[4].Number);
			Assert.IsFalse(r.Tuple[5].Boolean);
		}

		// A metamethod that the library calls and that cannot be called: an ArgumentException for the host before.
		[Test]
		public void ProtectedCall_UncallableMetamethodIsAScriptError()
		{
			DynValue r = new Script(CoreModules.Preset_Complete).DoString(@"
				local mt = { __len = 5, __lt = 5, __tostring = 5, __iterator = 5 }
				local function new() return setmetatable({}, mt) end
				local out = {}
				for _, f in ipairs{
					function() table.unpack(new()) end, function() table.concat(new()) end,
					function() mt.__len = nil table.sort{ new(), new() } end,
					function() print(new()) end, function() for x in new() do end end } do
					local ok, message = pcall(f)
					out[#out + 1] = message:match('attempt to call a number value') or message
				end
				return table.concat(out, ',')");

			Assert.AreEqual("attempt to call a number value,attempt to call a number value,attempt to call a number value,"
				+ "attempt to call a number value,attempt to call a number value", r.String);
		}

		// __iterator that returns only the iterator, as Lua's own iterators do, was a NullReferenceException.
		[Test]
		public void ForIn_IteratorMetamethodCanReturnOneValue()
		{
			DynValue r = new Script().DoString(@"
				local mt = { __iterator = function() local i = 0 return function() i = i + 1 if i < 4 then return i end end end }
				local sum = 0
				for x in setmetatable({}, mt) do sum = sum + x end
				return sum, pcall(function() for x in setmetatable({}, { __iterator = function() end }) do end end)");

			Assert.AreEqual(6, r.Tuple[0].Number);
			Assert.IsFalse(r.Tuple[1].Boolean);
		}

		[Test]
		public void ProtectedCall_TableErrorAndHandler()
		{
			Script.RunString(@"
local calls, handled = 0, 0
local t = setmetatable({}, { __call = function()
    calls = calls + 1
    error('hook-error', 0)
end })
local ok, message = pcall(t)
assert(ok == false and string.find(message, 'hook-error', 1, true))
ok, message = xpcall(t, function(e)
    assert(string.find(e, 'hook-error', 1, true))
    handled = handled + 1
    return 'handled'
end)
assert(ok == false and message == 'handled' and handled == 1 and calls == 2)
assert(pcall(function() return 42 end) == true)
");
		}

		[Test]
		public void ProtectedCall_TableYieldsAndResumes()
		{
			Script.RunString(@"
for _, protected in ipairs({
    function(f) return pcall(f) end,
    function(f) return xpcall(f, function() return 'handled' end) end
}) do
    local t = setmetatable({}, { __call = function()
        local v = coroutine.yield('paused')
        return v, 42
    end })
    local co = coroutine.create(function() return protected(t) end)
    local ok, message = coroutine.resume(co)
    assert(ok == true and message == 'paused')
    local resumed, called, a, b = coroutine.resume(co, 'resumed')
    assert(resumed == true and called == true and a == 'resumed' and b == 42)
    assert(coroutine.status(co) == 'dead')
end
");
		}

		[Test]
		public void ProtectedCall_TableErrorsAfterYield()
		{
			Script.RunString(@"
local handled = 0
local t = setmetatable({}, { __call = function()
    coroutine.yield('paused')
    error('after-yield', 0)
end })
local co = coroutine.create(function()
    return xpcall(t, function(e)
        assert(string.find(e, 'after-yield', 1, true))
        handled = handled + 1
        return 'handled'
    end)
end)
local ok, message = coroutine.resume(co)
assert(ok == true and message == 'paused')
local resumed, called, result = coroutine.resume(co)
assert(resumed == true and called == false and result == 'handled' and handled == 1)
assert(coroutine.status(co) == 'dead')
");
		}

		[Test]
		public void ProtectedCall_NestedCallableTables()
		{
			Script.RunString(@"
local inner = setmetatable({}, { __call = function() return 42 end })
local outer = setmetatable({}, { __call = function()
    return xpcall(inner, function() return 'unexpected' end)
end })
local a, b, c = pcall(outer)
assert(a == true and b == true and c == 42)
");
		}

		[Test]
		public void ProtectedCall_OrdinaryFunctionsAndNonCallableValues()
		{
			Script.RunString(@"
local a, b = pcall(function(x) return x end, 42)
assert(a == true and b == 42)
a, b = xpcall(function() error('ordinary', 0) end, function() return 'handled' end)
assert(a == false and b == 'handled')
for _, value in ipairs({ 5, {}, false, 'text', setmetatable({}, { __call = 5 }) }) do
    local ok, message = pcall(value)
    assert(ok == false and type(message) == 'string')
end
");
		}

		[Test]
		public void ProtectedCall_MetamethodLookupIsRaw()
		{
			Script.RunString(@"
local calls = 0
local mt = setmetatable({}, { __index = function()
    calls = calls + 1
    return function() return 42 end
end })
local t = setmetatable({}, mt)
local ok = pcall(t)
assert(ok == false and calls == 0)
");
		}

		[Test]
		public void ProtectedCall_ClrMetamethodReturns()
		{
			Script script = new Script();
			Table table = new Table(script);
			Table meta = new Table(script);
			table.MetaTable = meta;
			meta.Set("__call", DynValue.NewCallback((context, args) =>
			{
				Assert.AreSame(table, args[0].Table);
				Assert.AreEqual(2, args.Count);
				Assert.AreEqual(42, args[1].Number);
				return DynValue.NewTuple(DynValue.NewNumber(42), DynValue.Nil);
			}));
			script.Globals["t"] = table;
			script.DoString(@"
local function check(r)
    assert(r.n == 3 and r[1] == true and r[2] == 42 and r[3] == nil)
end
check(table.pack(pcall(t, 42)))
check(table.pack(xpcall(t, function() return 'unexpected' end, 42)))
");
		}

		[Test]
		public void ProtectedCall_ClrMetamethodErrors()
		{
			Script script = new Script();
			Table table = new Table(script);
			Table meta = new Table(script);
			table.MetaTable = meta;
			meta.Set("__call", DynValue.NewCallback((context, args) =>
			{
				throw new ScriptRuntimeException("clr-hook-error");
			}));
			script.Globals["t"] = table;
			script.DoString(@"
local ok, message = pcall(t)
assert(ok == false and string.find(message, 'clr-hook-error', 1, true))
local handled = 0
ok, message = xpcall(t, function(e)
    assert(string.find(e, 'clr-hook-error', 1, true))
    handled = handled + 1
    return 'handled'
end)
assert(ok == false and message == 'handled' and handled == 1)
");
		}

		[Test]
		public void ProtectedCall_ClrMetamethodTailCall()
		{
			Script script = new Script();
			DynValue target = script.DoString("return function(x) return x, nil end");
			Table table = new Table(script);
			Table meta = new Table(script);
			table.MetaTable = meta;
			meta.Set("__call", DynValue.NewCallback((context, args) =>
			{
				return DynValue.NewTailCallReq(target, new DynValue[] { args[1] });
			}));
			script.Globals["t"] = table;
			script.DoString(@"
local function check(r)
    assert(r.n == 3 and r[1] == true and r[2] == 42 and r[3] == nil)
end
check(table.pack(pcall(t, 42)))
check(table.pack(xpcall(t, function() return 'unexpected' end, 42)))
");
		}

		// The VM runs a C# function for pcall and xpcall in the frame of pcall. Lua 5.2.4 agrees on every check.
		[Lua52]
		[Test]
		public void ProtectedCall_OfACSharpFunctionInEveryPlaceThatTakesResults()
		{
			DynValue r = new Script(CoreModules.Preset_Complete).DoString(@"
local checks, wrong = 0, {}
local function show(...)
	local o = { ... }
	for i = 1, select('#', ...) do o[i] = tostring(o[i]) end
	return select('#', ...) .. ':' .. table.concat(o, ',')
end
local function expect(place, got, want)
	checks = checks + 1
	if got ~= want then wrong[#wrong + 1] = place .. ' got ' .. got .. ' want ' .. want end
end
local T = setmetatable({}, { __tostring = function() return 'T' end, __call = function(self, ...) return 'called', ... end })
local bad = setmetatable({}, { __tostring = function() error('from T', 0) end })
local function nothing() end
-- status, values: what the call gives, in each place that takes results
local function run(name, status, values, n, f, ...)
	local a, b = values[1], values[2]
	local list = show(status, table.unpack(values, 1, n))
	expect(name .. ' argument', show(pcall(f, ...)), list)
	expect(name .. ' later argument', show(7, pcall(f, ...)), show(7, status, table.unpack(values, 1, n)))
	do local x, y, z = pcall(f, ...) expect(name .. ' locals', show(x, y, z), show(status, a, b)) end
	do local x x = pcall(f, ...) expect(name .. ' one', show(x), show(status)) end
	do local l = { pcall(f, ...) } expect(name .. ' list', show(table.unpack(l, 1, n + 1)), list) end
	x, y = pcall(f, ...) expect(name .. ' globals', show(x, y), show(status, a))
	expect(name .. ' condition', show(pcall(f, ...) and 1 or 2), show(status and 1 or 2))
	local function returned(...) return pcall(f, ...) end
	expect(name .. ' return', show(returned(...)), list)
	expect(name .. ' nested', show(pcall(pcall, f, ...)), show(true, status, table.unpack(values, 1, n)))
	expect(name .. ' coroutine', show(coroutine.wrap(function(...) return pcall(f, ...) end)(...)), list)
	local function handler(m) return 'H' .. tostring(m), 2 end
	expect(name .. ' xpcall', show(xpcall(f, handler, ...)), status and list or show(false, 'H' .. tostring(a)))
	expect(name .. ' xpcall tostring', show(xpcall(f, tostring, ...)), status and list or show(false, tostring(a)))
end
run('floor', true, { 2 }, 1, math.floor, 2.5)
run('find', true, { 4, 4 }, 2, string.find, 'key=value', '=', 1, true)
run('find nothing', true, { nil }, 1, string.find, 'key', '=', 1, true)
run('captures', true, { 'a', 'b' }, 2, string.match, 'a=b', '(%a)=(%a)')
run('insert', true, {}, 0, table.insert, {}, 1)
run('unpack none', true, {}, 0, table.unpack, {})
run('unpack', true, { 1, nil, 3 }, 3, table.unpack, { 1, nil, 3 }, 1, 3)
run('select', true, { 5, nil }, 2, select, 2, 4, 5, nil)
run('number', true, { '12' }, 1, tostring, 12)
run('metamethod', true, { 'T' }, 1, tostring, T)
run('metamethod that fails', false, { 'from T' }, 1, tostring, bad)
run('callable', true, { 'called', 1, nil }, 3, T, 1, nil)
run('error', false, { 'm' }, 1, error, 'm')
run('error of level 1', false, { 'm' }, 1, error, 'm', 1)
run('error of nil', false, { nil }, 1, error, nil)
run('error of a table', false, { T }, 1, error, T)
run('assert', false, { 'message' }, 1, assert, false, 'message')
run('assert that holds', true, { 1, 2 }, 2, assert, 1, 2)
run('bad argument', false, { [[bad argument #1 to '?' (number expected, got no value)]] }, 1, function() local ok, m = pcall(math.floor) error((m:gsub([['.-']], [['?']])), 0) end)
run('callback that fails', false, { 'c' }, 1, string.gsub, 'abc', '%w', function() error('c', 0) end)
run('callback', true, { '1b1', 3 }, 2, string.gsub, 'aba', '%w', { a = 1 })
run('not a function', false, { 'attempt to call a number value' }, 1, 5)
-- a yield inside
local co = coroutine.wrap(function() return 'end', pcall(coroutine.yield, 1, 2) end)
expect('yield', show(co()), '2:1,2')
expect('resume', show(co(3, nil)), '4:end,true,3,nil')
co = coroutine.wrap(function() return 'end', pcall(pcall, coroutine.yield, 1) end)
expect('yield in two', show(co()), '1:1')
expect('resume of two', show(co(3)), '4:end,true,true,3')
-- many results, and a call that returned nothing among the arguments
local big = {} for i = 1, 400 do big[i] = i end
for _, n in ipairs { 0, 1, 2, 63, 64, 249, 250, 251, 400 } do
	expect('unpack ' .. n, show(select('#', pcall(table.unpack, big, 1, n))), show(n + 1))
	expect('last of ' .. n, show((select(-1, pcall(table.unpack, big, 1, n)))), show(n > 0 and n or true))
end
expect('no value', show(pcall(select, '#', nothing(), 1)), '2:true,2')
expect('no last value', show(pcall(select, '#', 1, nothing())), '2:true,1')
expect('one value of several', show(pcall(select, '#', table.unpack(big, 1, 3), 1)), '2:true,2')
expect('no function', show((pcall(pcall))), '1:false')
local function deep(n) if n == 0 then return 'bottom' end return select(2, pcall(pcall, deep, n - 1)) end
expect('deep', show(deep(40)), '41:' .. ('true,'):rep(40) .. 'bottom')
return checks, table.concat(wrong, '\n')");
			Assert.AreEqual("", r.Tuple[1].String);
			Assert.AreEqual(291, r.Tuple[0].Number);
		}

		[Test]
		public void ProtectedCall_OfAHostFunction()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			ScriptExecutionContext kept = null;
			CallbackArguments keptArgs = null;
			s.Globals["keep"] = DynValue.NewCallback((c, a) => { kept = kept ?? c; keptArgs = keptArgs ?? a; return DynValue.NewTuple(a[0], DynValue.Nil); }, "keep");
			s.Globals["fail"] = DynValue.NewCallback((c, a) => { throw new ScriptRuntimeException("from the host"); });
			s.Globals["crash"] = DynValue.NewCallback((c, a) => { throw new System.InvalidOperationException("a bug"); });
			s.Globals["call"] = DynValue.NewCallback((c, a) => c.Call(a[0]));

			// A host callback can keep its context and its arguments.
			DynValue r = s.DoString("local ok, a, b = pcall(keep, 5) pcall(keep, 6) return ok, a, b, select('#', pcall(keep, 7))");
			Assert.AreEqual("true 5 nil 3", string.Join(" ", System.Linq.Enumerable.Select(r.Tuple, v => v.ToPrintString())));
			Assert.AreEqual(5, keptArgs[0].Number);
			Assert.AreEqual("keep", kept.GetScript() == s ? "keep" : "");

			r = s.DoString("local ok, m = pcall(fail) local ok2, m2 = pcall(call, function() return pcall(string.rep) end) return ok, m, ok2, m2");
			Assert.AreEqual("false from the host true false", string.Join(" ", System.Linq.Enumerable.Select(r.Tuple, v => v.ToPrintString())));

			// Only script errors are caught, and the script goes on afterwards.
			Assert.Throws<System.InvalidOperationException>(() => s.DoString("return pcall(crash)"));
			Assert.AreEqual(3, s.DoString("return select('#', pcall(string.find, 'abc', 'b'))").Number);
		}

		[Test]
		public void ProtectedCall_OfACSharpFunctionKeepsTheLimits()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.MemoryLimit = 4 << 20;
			Assert.AreEqual("not enough memory", s.DoString("return select(2, pcall(string.rep, 'x', 1e8))").String);
			Assert.AreEqual("not enough memory", s.DoString("local s, t = ('x'):rep(1e5), {} for i = 1, 200 do local ok, r = pcall(string.gsub, s, 'x', 'y', 1) if not ok then return r end t[i] = r end").String);

			s = new Script(CoreModules.Preset_Complete);
			s.Options.InterruptHandler = executed => executed > 100000;
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("while true do pcall(error, 'x') end"));
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("return pcall(string.gsub, ('x'):rep(1e6), 'x', function(c) return c end)"));
		}

		// A call of a C# function counts its first argument and a single string result as work, so that a loop
		// over a long string reaches the interrupt handler. Under pcall nothing was counted: the handler waited
		// twelve times as long.
		[Test]
		public void PCall_OfAClrFunctionCountsItsStringsAsWork()
		{
			var programs = new System.Collections.Generic.Dictionary<string, string>
			{
				{ "direct", "local s = ... for i = 1, 200 do local u = string.upper(s) end" },
				{ "pcall", "local s = ... for i = 1, 200 do local ok, u = pcall(string.upper, s) end" },
				{ "xpcall", "local s, h = ..., function(m) return m end for i = 1, 200 do local ok, u = xpcall(string.upper, h, s) end" },
				{ "pcall in pcall", "local s = ... for i = 1, 200 do local ok, ok2, u = pcall(pcall, string.upper, s) end" },
				{ "result only", "local s = ... for i = 1, 200 do local ok, u = pcall(string.rep, 'a', 160000) end" },
			};

			foreach (var program in programs)
			{
				Script s = new Script(CoreModules.Preset_Complete);
				int calls = 0;
				s.Options.InterruptHandler = executed => { calls++; return false; };
				s.Call(s.LoadString(program.Value), DynValue.NewString(new string('a', 160000)));

				// 10,000 steps for each string of 160,000 characters, and the handler runs every 10,000 steps.
				Assert.GreaterOrEqual(calls, 200, program.Key);
			}
		}
	}
}
