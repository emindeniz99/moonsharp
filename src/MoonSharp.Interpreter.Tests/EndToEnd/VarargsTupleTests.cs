using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class VarargsTupleTests
	{

		private void DoTest(string code, string expectedResult)
		{
			Script S = new Script();
			
			S.DoString(@"
function f(a,b)
	local debug = 'a: ' .. tostring(a) .. ' b: ' .. tostring(b)
	return debug
end


function g(a, b, ...)
	local debug = 'a: ' .. tostring(a) .. ' b: ' .. tostring(b)
	local arg = {...}
	debug = debug .. ' arg: {'
	for k, v in pairs(arg) do
		debug = debug .. tostring(v) .. ', '
	end
	debug = debug .. '}'
	return debug
end

function r()
	return 1, 2, 3
end

function h(...)
	return g(...)
end

function i(...)
	return g('extra', ...)
end
");
			DynValue res = S.DoString("return " + code);

			Assert.AreEqual(res.Type, DataType.String);
			Assert.AreEqual(expectedResult, res.String);
		}

		[Test]
		public void VarArgsTuple_Basic()
		{
			DoTest("f(3)", "a: 3 b: nil");
			DoTest("f(3,4)", "a: 3 b: 4");
			DoTest("f(3,4,5)", "a: 3 b: 4");
			DoTest("f(r(),10)", "a: 1 b: 10");
			DoTest("f(r())", "a: 1 b: 2");
		}

		[Test]
		public void VarArgsTuple_Intermediate()
		{
			DoTest("g(3)      	", "a: 3 b: nil arg: {}");
			DoTest("g(3,4)    	", "a: 3 b: 4 arg: {}");
			DoTest("g(3,4,5,8)	", "a: 3 b: 4 arg: {5, 8, }");
			DoTest("g(5,r())  	", "a: 5 b: 1 arg: {2, 3, }");
		}

		[Test]
		public void VarArgsTuple_Advanced()
		{
			//DoTest("h(3)      	", "a: 3 b: nil arg: {}");
			//DoTest("h(3,4)    	", "a: 3 b: 4 arg: {}");
			//DoTest("h(3,4,5,8)	", "a: 3 b: 4 arg: {5, }");
			DoTest("h(5,r())  	", "a: 5 b: 1 arg: {2, 3, }");
		}

		[Test]
		public void VarArgsTuple_Advanced2()
		{
			DoTest("i(3)      	", "a: extra b: 3 arg: {}");
			DoTest("i(3,4)    	", "a: extra b: 3 arg: {4, }");
			DoTest("i(3,4,5,8)	", "a: extra b: 3 arg: {4, 5, 8, }");
			DoTest("i(5,r())  	", "a: extra b: 5 arg: {1, 2, 3, }");
		}

		[Test]
		public void VarArgsTuple_DontCrash()
		{
			string script = @"
				function Obj(...)
					do
						local args = { ... }
					end
				end
				Obj(1)
			";

			Script S = new Script(CoreModules.None);
				
			S.DoString(script);

		}

		// select(k, ...) of a function's own '...' takes the values where they are. Each form is compared with a select
		// that gets them from a table. Lua 5.2.4 agrees on every check.
		[Lua52]
		[Test]
		public void VarArgs_PartsOfThemMatchSelectOverATable()
		{
			DynValue r = new Script(CoreModules.Preset_Complete).DoString(@"
local checks, wrong = 0, {}
-- The values and their number, as text. show(select(k, ...)) is itself one of the places.
local function show(...)
	local o = { ... }
	for i = 1, select('#', ...) do o[i] = tostring(o[i]) end
	return select('#', ...) .. ':' .. table.concat(o, ',')
end
local function expect(place, k, got, want)
	checks = checks + 1
	if got ~= want then wrong[#wrong + 1] = place .. ' ' .. tostring(k) .. ' got ' .. got .. ' want ' .. want end
end
-- select with its arguments from an array: never the '...' of the caller.
local function reference(k, t, n)
	local a = { k }
	for i = 1, n do a[i + 1] = t[i] end
	return select(table.unpack(a, 1, n + 1))
end
local object = { m = function(self, ...) return ... end }
local function pass(...) return ... end
local function nothing() end
local function run(k, ...)
	local n = select('#', ...)
	local t = { ... }
	local a, b, c = reference(k, t, n)
	local all = show(reference(k, t, n))
	expect('argument', k, show(select(k, ...)), all)
	expect('later argument', k, show(7, select(k, ...)), show(7, reference(k, t, n)))
	expect('earlier argument', k, show(select(k, ...), 7), show(a, 7))
	expect('method', k, show(object:m(select(k, ...))), all)
	local function returned(...) return select(k, ...) end
	expect('return', k, show(returned(...)), all)
	local function returnedLast(...) return 7, select(k, ...) end
	expect('return last', k, show(returnedLast(...)), show(7, reference(k, t, n)))
	local function returnedOne(...) return (select(k, ...)) end
	expect('return one', k, show(returnedOne(...)), show(a))
	local function returnedAll(...) return ... end
	expect('return ...', k, show(returnedAll(...)), show(table.unpack(t, 1, n)))
	expect('return ... to a local', k, show((returnedAll(...))), show((table.unpack(t, 1, n))))
	do local x, y, z = select(k, ...) expect('locals', k, show(x, y, z), show(a, b, c)) end
	do local x, y, z = ... expect('locals of ...', k, show(x, y, z), show(t[1], t[2], t[3])) end
	do local x, y x, y = 7, select(k, ...) expect('assignment', k, show(x, y), show(7, a)) end
	x, y = select(k, ...) expect('globals', k, show(x, y), show(a, b))
	t.x, t.y = select(k, ...) expect('fields', k, show(t.x, t.y), show(a, b))
	do local l = { select(k, ...) } expect('list', k, show(l[1], l[2], l[3], #l), show(a, b, c, #{ reference(k, t, n) })) end
	do local l = { 7, select(k, ...) } expect('longer list', k, show(l[1], l[2], l[3], #l), show(7, a, b, #{ 7, reference(k, t, n) })) end
	do local l = { [1] = 8, [3] = 9, z = 1, select(k, ...) } expect('list with keys', k, show(l[1], l[2], l[3], l.z), show(select('#', reference(k, t, n)) > 0 and a or l[1], l[2], l[3], 1)) end
	do local l = { select(k, ...), 7 } expect('list of one', k, show(l[1], l[2]), show(a, 7)) end
	expect('condition', k, show(select(k, ...) and 1 or 2), show(a and 1 or 2))
	expect('comparison', k, show(select(k, ...) == a), show(true))
	expect('text', k, show(tostring(select(k, ...) or 'x') .. 'y'), show(tostring(a or 'x') .. 'y'))
	expect('count', k, show(select('#', select(k, ...))), show((select('#', reference(k, t, n)))))
	expect('nested', k, show(select(1, select(k, ...))), show(select(1, reference(k, t, n))))
	expect('pcall', k, show(pcall(select, k, ...)), show(true, reference(k, t, n)))
	expect('pcall of a function', k, show(pcall(returned, ...)), show(true, reference(k, t, n)))
	expect('coroutine', k, show(coroutine.wrap(function(...) coroutine.yield() return select(k, ...) end)(...)), show())
	do
		local co = coroutine.wrap(function(...) return pass(select(coroutine.yield(select(k, ...)), ...)) end)
		expect('yield', k, show(co(...)), all)
		expect('resume', k, show(co(k)), all)
	end
	do local s = 0 for i = 1, select('#', ...) do local v = select(i, ...) if v == t[i] then s = s + 1 end end expect('loop', k, show(s), show(n)) end
end
local function each(...)
	local n = select('#', ...)
	for k = 1, n + 2 do run(k, ...) run(k + 0.5, ...) run(tostring(k), ...) end
	for k = -n, -1 do run(k, ...) end
end
each() each(1) each(nil) each(1, 2) each(nil, nil) each(false, nil, 'three') each(nil, 2, {}, 4) each(1, 2, 3, 4, nil)
each(nothing(), 2) each(1, (nothing())) each(1, nothing()) each(pass(1, 2), pass(3, 4))
-- parameters in front of '...'
local function two(a, b, ...) return show(a, b) .. ' ' .. show(...) end
for i, r in ipairs { two(), two(1), two(1, 2), two(1, 2, 3), two(1, nil, nil), two(nothing(), nothing()), two(pass(1, 2), pass(3, 4)), two(pass(1, 2, 3, 4)) } do
	expect('parameters', i, r, ({ '2:nil,nil 0:', '2:1,nil 0:', '2:1,2 0:', '2:1,2 1:3', '2:1,nil 1:nil', '2:nil,nil 0:', '2:1,3 1:4', '2:1,2 2:3,4' })[i])
end
-- a closure over a parameter, an assignment to one, and many calls in the place of one
local function capture(a, ...) local f = function() a = a + 1 return a end a = 10 return f() + f(), a, ... end
expect('upvalue', 0, show(capture(1, 2, 3)), '4:23,12,2,3')
local function sum(s, n, ...) if n == 0 then return s end return sum(s + (...), n - 1, ...) end
expect('tail calls', 0, show(sum(0, 100000, 1, 2)), '1:100000')
local function drop(n, ...) if n == 0 then return ... end return drop(n - 1, select(2, ...)) end
expect('deep', 0, show(drop(150, table.unpack({}, 1, 152))), '2:nil,nil')
local many = {} for i = 1, 300 do many[i] = i end
local function both(...) return select(2, ...) end
expect('many', 0, tostring(select('#', both(table.unpack(many)))), '299')
expect('many', 1, tostring((select(299, both(table.unpack(many))))), '300')
for _, k in ipairs { 0, -9, 'x', {} } do
	local ok, message = pcall(function(...) return select(k, ...) end, 1, 2)
	local ok2, message2 = pcall(function(...) return reference(k, { ... }, 2) end, 1, 2)
	expect('error', k, show(ok), 'false' and '1:false')
	expect('message', k, message:gsub('^.-:%d+: ', ''):gsub('^[^:]+:[^:]+: ', ''), (message2:gsub('^.-:%d+: ', ''):gsub('^[^:]+:[^:]+: ', '')))
end
return checks, table.concat(wrong, '\n')");
			Assert.AreEqual("", r.Tuple[1].String);
			Assert.AreEqual(5125, r.Tuple[0].Number);
		}

	}
}
