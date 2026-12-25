using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Register code must give the same results and the same errors,
	/// positions included, as the stack VM. Every case runs once with ScriptOptions.RegisterVm off and once
	/// with it on, on values that take the fast paths (numbers, strings, plain tables) and values that
	/// leave them (string coercion, metamethods written in Lua and C#, __index and __newindex functions
	/// and tables, __call, errors).
	/// </summary>
	[TestFixture]
	public class RegisterVmTests
	{
		const string Setup = @"
			MT = {}
			for _, e in ipairs({ '__add', '__sub', '__mul', '__div', '__mod', '__pow' }) do
				MT[e] = function(x, y) return e .. ':' .. type(x) .. ',' .. type(y) end
			end
			MT.__unm = function(x) return 'unm' end
			MT.__lt = function(x, y) return type(x) < type(y) end
			MT.__le = function(x, y) return false end
			MT.__eq = function(x, y) return true end
			MT.__index = function(t, k) return 'idx:' .. tostring(k) end
			MT.__newindex = function(t, k, v) rawset(t, '_' .. tostring(k), v) end
			MT.__call = function(self, a) return 'called:' .. tostring(a) end
			o = setmetatable({}, MT)
			o2 = setmetatable({}, MT)
			LT = { __lt = function(x, y) return x.v < y.v end }
			l1 = setmetatable({ v = 1 }, LT)
			l2 = setmetatable({ v = 2 }, LT)
			it = setmetatable({}, { __index = { x = 'inherited', y = 2 } })
			t = { x = 1, y = 'yy', [1] = 'one', [2] = 2 }
			id = function(x) return x end
			cl = math.floor
			function g(a, b) return a end
			function h(...) return ... end
			function err() error('boom') end
			function two() return 1, 2 end
			ops = {}
			function ops.add(a, b) return a + b end
			function ops.lt(a, b) return a < b end";

		static Script NewScript(bool registers)
		{
			Script s = new Script();
			s.Options.RegisterVm = registers;
			s.DoString(Setup);
			return s;
		}

		static string Run(Script s, string src)
		{
			try
			{
				DynValue r = s.DoString(src, null, "case");
				return Show(r);
			}
			catch (InterpreterException e)
			{
				return "error: " + e.DecoratedMessage;
			}
		}

		static string Show(DynValue r)
		{
			if (r.Type == DataType.Tuple)
			{
				var sb = new StringBuilder("tuple");
				foreach (DynValue v in r.Tuple)
					sb.Append(' ').Append(v.Type == DataType.Void ? Show(DynValue.Nil) : Show(v)); // f(none(), 1): the stack code passes void
				return sb.ToString();
			}

			if (r.Type == DataType.Table || r.Type == DataType.Function || r.Type == DataType.ClrFunction)
				return r.Type.ToString();

			return r.Type + " " + r.ToPrintString();
		}

		static void AssertSame(IEnumerable<string> sources, int minimum)
		{
			Script off = NewScript(false), on = NewScript(true);
			var mismatches = new List<string>();
			int checkedCount = 0;

			foreach (string src in sources)
			{
				checkedCount++;
				string a = Run(off, src), b = Run(on, src);

				if (a != b)
					mismatches.Add(src.Replace("\n", " | ") + "\n    stack:    " + a + "\n    register: " + b);
			}

			Assert.IsTrue(checkedCount >= minimum);

			if (mismatches.Count > 0)
				Assert.Fail(string.Format("{0} of {1} differ:\n{2}", mismatches.Count, checkedCount, string.Join("\n", mismatches.GetRange(0, Math.Min(40, mismatches.Count)).ToArray())));
		}

		static readonly string[] Literals = { "1", "2.5", "-3", "0", "\"10\"", "\"0x10\"", "\" 5 \"", "\"a\"", "nil", "true" };
		static readonly string[] Others = { "0/0", "1/0", "o", "o2", "t", "l1", "l2", "id", "cl" };
		static readonly string[] Arithmetic = { "+", "-", "*", "/", "%", "^" };
		static readonly string[] Comparisons = { "<", "<=", ">", ">=", "==", "~=" };

		static IEnumerable<string> All()
		{
			foreach (string v in Literals) yield return v;
			foreach (string v in Others) yield return v;
		}

		static IEnumerable<string> BinarySources(string[] ops, bool compare)
		{
			var literal = new HashSet<string>(Literals);

			foreach (string op in ops)
				foreach (string A in All())
					foreach (string B in All())
					{
						string e = "a " + op + " b";
						yield return "local a, b = " + A + ", " + B + "\nreturn " + e;
						yield return "local a, b = " + A + ", " + B + "\nlocal r\nr = " + e + "\nreturn r";
						yield return "local a, b = " + A + ", " + B + "\nlocal r = id(a) " + op + " id(b)\nreturn r";

						if (literal.Contains(B))
							yield return "local a = " + A + "\nreturn a " + op + " " + B;
						if (literal.Contains(A))
							yield return "local b = " + B + "\nreturn " + A + " " + op + " b";

						if (compare)
						{
							yield return "local a, b = " + A + ", " + B + "\nif " + e + " then return 'then' else return 'else' end";
							yield return "local a, b = " + A + ", " + B + "\nif not (" + e + ") then return 'then' end\nreturn 'after'";
							yield return "local a, b = " + A + ", " + B + "\nwhile " + e + " do return 'body' end\nreturn 'done'";
							yield return "local a, b = " + A + ", " + B + "\nlocal n = 0\nrepeat n = n + 1 until " + e + " or n > 2\nreturn n";
						}
					}
		}

		[Test]
		public void RegisterVm_ArithmeticMatchesTheStackVm()
		{
			AssertSame(BinarySources(Arithmetic, false), 5000);
		}

		[Test]
		public void RegisterVm_ComparisonsMatchTheStackVm()
		{
			AssertSame(BinarySources(Comparisons, true), 10000);
		}

		[Test]
		public void RegisterVm_UnaryOperatorsMatchTheStackVm()
		{
			var sources = new List<string>();

			foreach (string A in All())
			{
				sources.Add("local a = " + A + "\nreturn -a");
				sources.Add("local a = " + A + "\nlocal r = not a\nreturn r");
				sources.Add("local a = " + A + "\nif not a then return 1 end\nreturn 2");
				sources.Add("local a = " + A + "\nif a then return 1 end\nreturn 2");
			}

			AssertSame(sources, 70);
		}

		[Test]
		public void RegisterVm_IndexingMatchesTheStackVm()
		{
			string[] objects = { "t", "it", "o", "\"str\"", "nil", "5", "{}" };
			string[] keys = { "\"x\"", "\"y\"", "1", "2", "1.5", "nil", "0/0", "\"len\"" };
			var sources = new List<string>();

			foreach (string T in objects)
			{
				sources.Add("local T = " + T + "\nreturn T.x");
				sources.Add("local T = " + T + "\nlocal v = T.len\nreturn v");
				sources.Add("local T = " + T + "\nT.x = 7\nreturn T.x, rawget(T, '_x')");
				sources.Add("local T = " + T + "\nT.z = nil\nreturn T.z");
				sources.Add("Gt = " + T + "\nreturn Gt.x");

				foreach (string K in keys)
				{
					sources.Add("local T, k = " + T + ", " + K + "\nreturn T[k]");
					sources.Add("local T = " + T + "\nreturn T[" + K + "]");
					sources.Add("local T, k = " + T + ", " + K + "\nT[k] = 'v'\nreturn T[k]");
					sources.Add("local T = " + T + "\nT[" + K + "] = 3\nlocal r = T[" + K + "]\nreturn r");
				}
			}

			sources.Add("zz = 5\nreturn zz");
			sources.Add("return undefined_global");
			sources.Add("return undefined_global.x");
			sources.Add("local x = t.x\nx = x + t[2]\nt.x = x\nreturn t.x");

			AssertSame(sources, 200);
		}

		[Test]
		public void RegisterVm_CallsMatchTheStackVm()
		{
			string[] callees = { "g", "h", "cl", "o", "t", "nil", "err", "two", "ops.add", "undefined_global" };
			var sources = new List<string>();

			foreach (string F in callees)
			{
				sources.Add("local r = " + F + "(1.5, 2)\nreturn r");
				sources.Add("local r = " + F + "(1.5, 2)\nr = " + F + "(r, 2)\nreturn r");
				sources.Add(F + "(1, 2)\nreturn 'ok'");
				sources.Add("return " + F + "(1, 2)");
				sources.Add("local a = 2\nreturn " + F + "(a)");
				sources.Add("local ok = pcall(" + F + ", 1)\nreturn ok");
				sources.Add("local x = 0\nfor i = 1, 3 do x = x + id(i) end\nlocal r = " + F + "(x)\nreturn r");
			}

			sources.Add("local function f(n) if n < 2 then return n end return f(n - 1) + f(n - 2) end\nreturn f(15)");
			sources.Add("local s = 0\nfor i = 1, 10 do s = s + ops.add(i, s) end\nreturn s");
			sources.Add("local r = two()\nreturn r");
			sources.Add("return two()");
			sources.Add("local a, b = two()\nreturn b");
			sources.Add("return id(two())");

			AssertSame(sources, 70);
		}

		[Test]
		public void RegisterVm_NumericForMatchesTheStackVm()
		{
			string[] bounds = { "1", "3", "-1", "0", "0.5", "\"2\"", "nil", "0/0", "1/0", "t" };
			var sources = new List<string>();

			foreach (string A in bounds)
				foreach (string B in bounds)
				{
					string[] steps = { null, "1", "-1", "0.5", "0", "\"1\"", "nil", "0/0" };

					foreach (string C in steps)
					{
						string range = A + ", " + B + (C != null ? ", " + C : "");
						sources.Add("local c, s = 0, 0\nfor i = " + range + " do\n  c = c + 1 s = s + i\n  if c > 20 then break end\nend\nreturn c * 1000 + s");
					}
				}

			sources.Add("local s = 0\nfor i = 1, 3 do for j = i, 3 do s = s + i * j end end\nreturn s");
			sources.Add("local s = 0\nfor i = 1, 3 do i = i * 10 s = s + i end\nreturn s");
			sources.Add("local n = 0\nwhile true do n = n + 1 if n == 5 then break end end\nreturn n");
			sources.Add("local n = 0\nrepeat local m = n n = n + 1 until m >= 3\nreturn n");

			AssertSame(sources, 800);
		}

		[Test]
		public void RegisterVm_ErrorsReportTheirLine()
		{
			var sources = new List<string>
			{
				"local x\nfor i = 1, 3 do\n  if i == 2 then\n    x = x + i\n  end\nend",
				"local a, b = 1, {}\nlocal c = 0\nif a < b then\n  c = 1\nend",
				"local t = nil\nlocal y = 1\nreturn t.x",
				"local f = 5\nlocal y = 1\n\nreturn f(y)",
				"local y = 1\nlocal z = undefined_fn(y)\nreturn z",
				"local t = {}\nt[nil] = 1",
				"for i = 1, 'x' do end",
				"local y = 2\ny = -{}\nreturn y",
			};

			AssertSame(sources, sources.Count);
		}

		static readonly string[] Values = { "1", "nil", "false", "\"s\"", "t", "o", "two()", "none()", "h(1, nil, 3)", "(two())", "...", "g" };

		[Test]
		public void RegisterVm_ListsMatchTheStackVm()
		{
			// Every place that takes a list of values, with values that are one, none or several.
			var sources = new List<string>();
			string head = "local function none() end\nlocal function show(...) return select('#', ...), ... end\nlocal x, y, z = 7, 8, 9\n";
			string[] places =
			{
				"return show({0})", "return {0}", "local a, b, c = {0}\nreturn a, b, c", "x, y, z = {0}\nreturn x, y, z", "x = {0}\nreturn x, y",
				"local q = {{ {0} }}\nreturn #q, q[1], q[2], q[3], q[4]", "local q = {{ n = 1, {0} }}\nreturn #q, q.n, q[1], q[2], q[3]",
				"local q = {{}}\nq.a, q.b = {0}\nreturn q.a, q.b", "return (show({0}))", "return pcall(show, {0})", "show({0})\nreturn 'done'",
				"return coroutine.wrap(function(...) return coroutine.yield({0}) end)(...)", "return string.format('%s', type({0}))",
				"local function f(a, b, ...) return b, a, select('#', ...), ... end\nreturn f({0})", "return o.x, show({0})",
			};

			foreach (string place in places)
				foreach (string a in Values)
				{
					sources.Add(head + string.Format(place, a));

					foreach (string b in Values)
						sources.Add(head + string.Format(place, a + ", " + b));
				}

			AssertSame(sources, 2000);
		}

		[Test]
		public void RegisterVm_LogicMatchesTheStackVm()
		{
			var sources = new List<string>();
			string[] values = { "1", "nil", "false", "a", "b", "c", "a < 2", "not b", "g(a)", "two()", "err()", "t.x", "{}" };
			string[] shapes = { "{0} and {1}", "{0} or {1}", "{0} and {1} or {2}", "({0} or {1}) and {2}", "not ({0} and {1})", "{0} == {1} or {2}", "not {0} and {1}" };

			foreach (string shape in shapes)
				foreach (string x in values)
					foreach (string y in values)
						foreach (string z in shape.Contains("{2}") ? new[] { "a", "false", "g(b)" } : new[] { "" })
						{
							string e = string.Format(shape, x, y, z);
							sources.Add("local a, b, c = 1, nil, 'c'\na = " + e + "\nreturn type(a) == 'table' or a");
							sources.Add("local a, b, c = 1, nil, 'c'\nif " + e + " then return 'then' else return 'else' end");
						}

			AssertSame(sources, 2000);
		}

		[Test]
		public void RegisterVm_ProgramsMatchTheStackVm()
		{
			var sources = new List<string>
			{
				// methods, also of strings, and names in errors
				"local C = {}\nC.__index = C\nfunction C.new(x) return setmetatable({ x = x }, C) end\nfunction C:add(y, ...) self.x = self.x + y return self, ... end\nlocal o = C.new(1)\nreturn o:add(2):add(3).x, select('#', o:add(1, 2, 3))",
				"local s = 'abc'\nreturn s:upper(), s:len(), ('x'):rep(3), #s:sub(2)",
				"local o = { a = {} }\nreturn o.a:missing(1)", "local o\nreturn o:m()", "return ('x'):missing()", "local t = {}\nt.x.y = 1", "local t = {}\nreturn t.x.y",
				"local t = {}\nreturn t.a + 1", "return undefined .. 'x'", "local a = {}\nreturn a .. 'x'", "local a\nreturn #a", "local a = {}\nreturn a < 1", "local t = { f = 1 }\nt.f()", "local up = nil\nreturn (function() return up.x end)()",
				"local up = nil\nreturn (function() return up() end)()", "local a, b = {}, nil\na.x, b.x = 1, 2", "return -{}", "local x = 'a'\nreturn x + 1", "for i = 1, {} do end", "for k in 5 do end", "return math.floor({})",
				// closures keep the variable of their iteration
				"local f = {}\nfor i = 1, 3 do f[i] = function() i = i + 1 return i end end\nreturn f[1](), f[1](), f[2](), f[3]()",
				"local f, n = {}, 0\nwhile n < 3 do n = n + 1 local k = n f[n] = function() k = k + 1 return k end if n == 2 then break end end\nreturn f[1](), f[1](), f[2]()",
				"local f, n = {}, 0\nrepeat local k = n n = n + 1 f[n] = function() return k end until k == 2\nreturn f[1](), f[2](), f[3]()",
				"local f = {}\nfor k, v in pairs({ a = 1 }) do f[1] = function() return k, v end end\nreturn f[1]()",
				"local f = {}\nfor i = 1, 3 do for j = 1, 3 do if j == 2 then goto next end f[#f + 1] = function() j = j + i return j end end ::next:: end\nreturn #f, f[1](), f[1](), f[2](), f[3]()",
				"local function counter() local n = 0 return function() n = n + 1 return n end, function() return n end end\nlocal inc, get = counter()\ninc() inc()\nreturn get()",
				"local function fact(n) return n <= 1 and 1 or n * fact(n - 1) end\nreturn fact(10)",
				// a closure changes a local between its use as an operand and the end of the expression
				"local a = 1\nlocal function set(v) a = v return v end\nreturn a + set(5), a .. set(6), a < set(7), a == set(8), ({ [a] = set(9) })[8]",
				"local a = { 1 }\nlocal b = a\nlocal function set() a = { 2 } return 1 end\nreturn a[set()], b == a",
				"local a = 1\nlocal t = {}\nlocal function set() a = 2 return t end\nset().x = a\na = 1\nset()[a] = a\nreturn t.x, t[1], t[2]",
				// assignments
				"local i, t = 1, {}\ni, t[i] = i + 1, 20\nreturn i, t[1], t[2]", "local a\na, a = 1, 2\nreturn a", "local t = { 1, 2 }\nt[1], t[2] = t[2], t[1]\nreturn t[1], t[2]",
				"local t = {}\nt.x, t.y, t.z = two()\nreturn t.x, t.y, t.z", "o.x, o.y = two()\nreturn rawget(o, '_x'), rawget(o, '_y')", "local x = { 1 }\nx = { x, x[1] }\nreturn x[1][1], x[2]",
				"local x = 1\nlocal x = x + 1\nlocal x, y = x + 1, x\nreturn x, y", "gx, gy = 1, 2, err2 and err2()\nreturn gx, gy",
				// constructors
				"local t = { 1, 2, x = 3, [4] = 5, two() }\nreturn #t, t[1], t[3], t[4], t.x", "local t = { two(), two() }\nreturn #t", "local t = { [nil] = 1 }", "local t = { g(1), x = g(2), g(3) }\nreturn t[1], t.x, t[2]",
				"local t = { two(), x = g(2) }\nreturn #t, t.x", "local t = { nil, nil, 3 }\nreturn #t", "local t = { a = { b = { c = 1 } } }\nreturn t.a.b.c",
				// generic for: the library's iterators, others, and none
				"local r = ''\nfor i, v in ipairs({ 1, 'x', nil, 4 }) do r = r .. i .. v end\nreturn r", "local r = 0\nfor k, v, w in pairs({ 1, 2, x = 3 }) do r = r + v assert(w == nil) end\nreturn r", "local r = 0\nfor k in pairs({ 5, 6 }) do r = r + k end\nreturn r",
				"local r = ''\nfor a, b, c in function(s, i) if i < 3 then return i + 1, s end end, 's', 0 do r = r .. a .. b .. tostring(c) end\nreturn r", "local r = 0\nfor v in coroutine.wrap(function() for i = 1, 4 do coroutine.yield(i) end end) do r = r + v end\nreturn r",
				"for x in nil do end", "for x in { 1, 2 } do return x end", "local t = setmetatable({}, { __pairs = function(t) return next, { 7 }, nil end })\nfor k, v in pairs(t) do return k, v end",
				"local t = { 1, 2, 3 }\nfor k in pairs(t) do t[k] = nil end\nreturn next(t)", "for w in string.gmatch('a b c', '%a') do if w == 'b' then return w end end",
				// varargs
				"local function f(...) local a, b = ... return b, a, select('#', ...), (...) end\nreturn f(1, 2, 3)", "local function f(...) return ... end\nreturn #{ f() }, #{ f(1, 2) }, (f(3, 4))", "local function f(a, ...) return #{ ... }, a end\nreturn f(), f(1, 2, 3)",
				// goto
				"local r = ''\nfor i = 1, 5 do if i % 2 == 0 then goto continue end r = r .. i ::continue:: end\nreturn r", "local i = 0\n::top::\ni = i + 1\nif i < 5 then goto top end\nreturn i",
				// protected calls and errors through frames of both kinds
				"return pcall(function() local x = nil return x.y end)", "return pcall(function() error({ code = 1 }) end)", "return pcall(pcall, error, 'x')", "return xpcall(function() return 1 + {} end, function(m) return 'H:' .. m end)",
				"local ok, e = pcall(function() for i = 1, 3 do if i == 2 then error('at ' .. i) end end end)\nreturn ok, e", "local n = 0\nlocal function deep() n = n + 1 return 1 + deep() end\nlocal ok = pcall(deep)\nreturn ok, n > 1000",
				"local function loop(n) if n == 0 then return 'end' end return loop(n - 1) end\nreturn loop(200000)", "return tostring(setmetatable({}, { __tostring = function() return 'T' end }))",
				"local t = { 3, 1, 2 }\ntable.sort(t, function(a, b) return a > b end)\nreturn t[1], t[2], t[3]", "return (('abc'):gsub('%a', function(c) return c .. '.' end))",
				// coroutines: yields in loops, arguments, conditions, metamethods and protected calls
				"local co = coroutine.wrap(function(a) for i = 1, 3 do a = a + coroutine.yield(a) end return 'end', a end)\nreturn co(1), co(2), co(3), co(4)",
				"local co = coroutine.wrap(function() if coroutine.yield(1) == coroutine.yield(2) then return 'same' end return 'other' end)\nco() co(5)\nreturn co(5)",
				"local m = setmetatable({}, { __add = function(a, b) return coroutine.yield('add') end, __index = function(t, k) return coroutine.yield(k) end, __lt = function() return coroutine.yield('lt') end })\nlocal co = coroutine.wrap(function() local x = m + 1 local y = m.key if m < m then return x, y end end)\nreturn co(), co(10), co(20), co(true)",
				"local co = coroutine.create(function() local ok, e = pcall(function() coroutine.yield(1) error('x') end) coroutine.yield(e) return ok end)\nlocal r = {}\nwhile coroutine.status(co) ~= 'dead' do local _, v = coroutine.resume(co) r[#r + 1] = tostring(v) end\nreturn table.concat(r, ',')",
				// names of locals at run time
				"local x = 1\ndo local x = 2 end\nreturn dynamic.eval('x')", "for x = 1, 2 do if x == 2 then return dynamic.eval('x') end end", "local x = 1\nlocal function f() return dynamic.eval('x') end\nreturn f(), x",
				"local function f() return debug.getinfo(1, 'nl') end\nlocal i = f()\nreturn i.name, i.namewhat, i.currentline", "local t = {}\nfunction t.m() return debug.traceback('tb') end\nlocal r = t.m()\nreturn r",
			};

			AssertSame(sources, sources.Count);
		}

		[Test]
		public void RegisterVm_AutoYieldStopsAnywhere()
		{
			const string source = @"return function()
					local r, t = {}, setmetatable({}, { __index = function(_, k) return k .. '!' end })
					local function several(...) return ..., 'x', ... end
					for i, v in ipairs({ 'a', 'b' }) do r[#r + 1] = v .. t[v] local a, b, c = several(i, 2) r[#r + 1] = tostring(a) .. b .. tostring(c) .. select('#', several(i)) end
					local n = 0
					while n < 5 do n = n + 1 if n % 2 == 0 and n > 2 or n == 1 then r[#r + 1] = n end end
					return table.concat(r, ' ')
				end";

			for (int counter = 1; counter < 12; counter++)
			{
				string[] results = new string[2];

				for (int k = 0; k < 2; k++)
				{
					Script s = new Script();
					s.Options.RegisterVm = k == 1;
					Coroutine co = s.CreateCoroutine(s.DoString(source)).Coroutine;
					co.AutoYieldCounter = counter;
					DynValue r = co.Resume();

					while (co.State == CoroutineState.ForceSuspended)
						r = co.Resume();

					results[k] = r.String;
				}

				Assert.AreEqual(results[0], results[1]);
			}
		}

		[Test]
		public void RegisterVm_CallableTablesAndPartsOfVarArgs()
		{
			const string source = @"
				local out = {}
				local function P(...) local s = {} for i = 1, select('#', ...) do s[i] = tostring((select(i, ...))) end out[#out + 1] = table.concat(s, ',') end
				local self
				local c = setmetatable({}, { __call = function(o, ...) return o == self, select('#', ...), ... end }) self = c
				local two = setmetatable({}, { __call = function(o, a, b) return b end })
				local function pass(...) return c(...) end
				for i = 1, 2 do
					P(c()) P(c(1, nil)) P(pass(1, 2, 3)) P(pass()) P((c(5))) P(pcall(c, 7)) P(two(1, 2), two(1), two())
				end
				for x in setmetatable({}, { __call = function(_, s, i) if not i then return 1 end end }) do P(x) end
				local function parts(...) for i = 1, select('#', ...) do local a, b, c = select(i, ...) P(a, b, c) end end
				parts() parts(1) parts(1, nil, 3, 4)
				return table.concat(out, ' ')";
			string[] results = new string[2];

			for (int k = 0; k < 2; k++)
			{
				Script s = new Script();
				s.Options.RegisterVm = k == 1;
				results[k] = s.DoString(source).String;
			}

			Assert.AreEqual(results[0], results[1]);
			StringAssert.StartsWith("true,0 true,2,1,nil true,3,1,2,3 true,0 true true,true,1,7 2,nil,nil ", results[1]);
		}

		[Test]
		public void RegisterVm_TheMemoryLimitCountsTheCodeOfALoadAtOnce()
		{
			long[] held = new long[2];

			for (int k = 0; k < 2; k++)
			{
				Script s = new Script(CoreModules.None);
				s.Options.RegisterVm = k == 1;
				s.LoadString("local a = 1");
				long before = s.MeasureMemory();
				s.Registry["f"] = s.LoadString(string.Concat(System.Linq.Enumerable.Repeat("a = a + b ", 1000)));
				held[k] = s.MeasureMemory() - before;
			}

			Assert.Greater(held[1], held[0] + 10000);
		}

		[Test]
		public void RegisterVm_ConstructorsAndMetatables()
		{
			const string source = @"
				local out = {}
				local function none() end
				local function two() return 1, 2 end
				local function show(t) local s = { #t } for k, v in next, t do s[#s + 1] = tostring(k) .. '=' .. tostring(type(v) == 'table' and #v or v) end out[#out + 1] = table.concat(s, ',') end
				for i = 1, 2 do
					local t = { a = 1, b = 'x' }
					t = { b = t.a, a = t.b, c = nil, d = none(), e = two() } show(t)
					t = { t.a, t.b, x = t.e, two() } show(t)
					t = { n = 1, 1, nil, 3, two() } show(t)
					t = { a = 1, a = 2 } show(t) t.a = nil t.z = 1 show(t)
					show({ a = 1, b = 2, c = 3, d = 4 }) show({ 1, 2, 3, 4, 5, 6 }) show({ nil, nil, 3 }) show({ x = nil }) show({ {}, { 1 } })
					local M = {} M.__index = M M.v = i
					local o = setmetatable({}, M) out[#out + 1] = tostring(o.v) .. tostring(getmetatable(o) == M)
					out[#out + 1] = tostring(getmetatable(setmetatable(o, { __index = { v = 'other' } })).__index == o.v) .. o.v
					out[#out + 1] = tostring(getmetatable(setmetatable(o, nil)))
					local p = setmetatable({}, { __metatable = 'locked' })
					out[#out + 1] = tostring(select(2, pcall(setmetatable, p, {}))) out[#out + 1] = tostring(select(2, pcall(function() setmetatable(p, {}) end)))
					out[#out + 1] = tostring(select(2, pcall(function() setmetatable({}, 1) end))) out[#out + 1] = tostring(select(2, pcall(function() setmetatable({}) end)))
				end
				return table.concat(out, ' ')";
			string[] results = new string[2];

			for (int k = 0; k < 2; k++)
			{
				Script s = new Script();
				s.Options.RegisterVm = k == 1;
				results[k] = s.DoString(source).String;
			}

			Assert.AreEqual(results[0], results[1]);
			StringAssert.StartsWith("0,b=1,a=x,e=1 4,x=1,1=x,2=1,3=1,4=2 ", results[1]);
		}

		// Steps from statement to statement and notes the locals of the function.
		private sealed class Watcher : IDebugger
		{
			public readonly System.Text.StringBuilder Text = new System.Text.StringBuilder();
			public bool AsksForNoFrame;
			public DebuggerAction.ActionType Step = DebuggerAction.ActionType.StepIn;
			DebugService m_Service;
			int m_Line;

			public DebuggerCaps GetDebuggerCaps() { return DebuggerCaps.CanDebugSourceCode; }
			public void SetDebugService(DebugService debugService) { m_Service = debugService; }
			public void SetSourceCode(SourceCode sourceCode) { }
			public void SetByteCode(string[] byteCode) { }
			public bool IsPauseRequested() { return false; }
			public bool SignalRuntimeException(ScriptRuntimeException ex) { Text.Append("error " + ex.Message); return false; }
			public void SignalExecutionEnded() { }
			public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { }
			public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); }
			public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }

			public DebuggerAction GetAction(int ip, SourceRef sourceref)
			{
				if (AsksForNoFrame)
				{
					Assert.AreEqual(0, m_Service.GetLocals(-1).Count);
					Assert.AreEqual(0, m_Service.GetUpvalues(-1).Count);
				}

				if (sourceref != null && sourceref.FromLine != m_Line)
				{
					m_Line = sourceref.FromLine;
					Text.Append("\n" + m_Line + ":");

					foreach (WatchItem item in m_Service.GetLocals(0))
						Text.Append(" " + item.Name + "=" + (item.Value == null ? "?" : item.Value.Type == DataType.Function ? "f" : item.Value.ToString()));
				}

				return new DebuggerAction { Action = Step };
			}
		}

		[Test]
		public void RegisterVm_ADebuggerThatAttachesShowsTheLocals()
		{
			string[] sources = {
				// the end of an iteration, which still has the locals of the body; a local of a block that ended, with a closure
				"function f(...)\nlocal fs = 0\nfor i = 1, 3 do\nlocal a = i\ndo local b = a fs = function() return b end\nend\nattach()\nend\nreturn fs() + ...\nend",
				"function f(...)\nlocal n = 0\nwhile n < 3 do\nn = n + 1\nlocal a = n\nattach()\nend\nlocal z = 1\nreturn n\nend",
				"function f(...)\nlocal n = 0\nrepeat\nlocal a = n\nn = n + 1\nattach()\nuntil n >= 3\nreturn n\nend",
				"function f(...)\nlocal n = 0\nrepeat\nn = n + 1\nif n == 1 then attach() end\nuntil n >= 3\nreturn n\nend",
				"function f(...)\nlocal t = { 4, 5 }\nfor k, v in ipairs(t) do\nlocal a = v\nattach()\nend\nreturn ...\nend",
				// registers that calls have used: the view of the value stack reads them
				"function g()\nlocal b = 2\nattach()\nend\nfunction f(...)\nlocal a = 1\ng()\na = a + ...\nreturn a\nend",
				"function g(...) return ... end\nfunction h()\nattach()\nlocal a = 1\nreturn a\nend\nfunction f(...)\nlocal x = select('#', g(1, 2, 3)) + #{ g(4, ...) }\nlocal y = h()\nreturn x + y\nend",
			};

			foreach (string source in sources)
			{
				string[] results = new string[2];

				for (int k = 0; k < 2; k++)
				{
					Script s = new Script();
					s.Options.RegisterVm = k == 1;
					var watcher = new Watcher();
					bool attached = false;
					s.Globals["attach"] = (Action)(() =>
					{
						if (!attached)
							s.AttachDebugger(watcher);

						attached = true;
					});
					s.DoString(source);
					string result = s.Call(s.Globals["f"], 7).ToString();
					string text = watcher.Text.ToString();

					// The stack engine stops first in what is left of the line that attached.
					results[k] = result + (k == 0 ? text.Substring(text.IndexOf('\n', 1)) : text);
				}

				// Register code stops where a statement starts, stack code at more places: after a call in what is left of
				// its line, at 'repeat' and at the 'end' of a block. Where both stop they show the same.
				string[] stack = results[0].Split('\n'), registers = results[1].Split('\n');
				int at = 0;

				foreach (string stop in registers)
				{
					at = Array.IndexOf(stack, stop, at) + 1;
					Assert.Greater(at, 0, source + "\n" + stop + "\n" + results[0]);
				}

				Assert.Greater(registers.Length, 3, source);
			}
		}

		// The view of the value stack also shows registers that calls have used. A '...' in one of them names slots that hold anything
		// by now: nothing, or that '...' itself, which had no end. (Found by Debugger/midway with programs of RegisterVm/open.py.)
		[Test]
		public void RegisterVm_TheViewOfTheStackShowsWhatCallsLeft()
		{
			const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
			Script s = new Script();
			object processor = typeof(Script).GetField("m_MainProcessor", any).GetValue(s);
			object stack = processor.GetType().GetField("m_ValueStack", any).GetValue(processor);
			Array items = (Array)stack.GetType().GetField("Items", any).GetValue(stack);
			Func<int, int, object> varArgs = (start, count) => stack.GetType().GetMethod("VarArgs", any).Invoke(stack, new object[] { start, count });
			object nothing = Activator.CreateInstance(items.GetType().GetElementType());
			nothing.GetType().GetField("Type", any).SetValue(nothing, DataType.String);

			items.SetValue(nothing, 0);
			items.SetValue(varArgs(0, 2), 1); // of nothing and itself
			items.SetValue(varArgs(3, 2), 2); // of two values
			nothing.GetType().GetField("Number", any).SetValue(nothing, 7.5);
			nothing.GetType().GetField("Type", any).SetValue(nothing, DataType.Number);
			items.SetValue(nothing, 3);
			nothing.GetType().GetField("Type", any).SetValue(nothing, DataType.Boolean);
			items.SetValue(nothing, 4);
			items.SetValue(varArgs(4, 100), 5); // up to a place above the stack
			stack.GetType().GetField("Count", any).SetValue(stack, 6);

			var view = (List<WatchItem>)processor.GetType().GetMethod("Debugger_RefreshVStack", any).Invoke(processor, null);
			Assert.AreEqual("nil true 7.5 7.5,true nil nil", string.Join(" ", view.Select(i => i.Value.Type == DataType.Tuple ? string.Join(",", i.Value.Tuple.Select(v => v.ToPrintString()).ToArray()) : i.Value.ToPrintString()).ToArray()));
		}

		// The call stack has entries that are no frame, with the index -1. To ask for their variables left a position where the next
		// call has its frame, and that call then seemed to come from there.
		[Test]
		public void RegisterVm_ADebuggerThatAsksForNoFrameChangesNothing()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.Options.RegisterVm = true;
			s.Globals["attach"] = (Action)(() => s.AttachDebugger(new Watcher() { AsksForNoFrame = true }));
			string text = s.DoString("local function deep()\nlocal t = debug.traceback('')\nreturn t\nend\nlocal function last() attach() end local function f()\n\nlast()\nlocal a = 1\nlocal t = deep()\nreturn t\nend\nlocal t = f()\nreturn t", null, "program").String;
			string lines = string.Join(" ", System.Text.RegularExpressions.Regex.Matches(text, @"program:\(?(\d+)").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).ToArray());
			Assert.AreEqual("2 9 12", lines, text);
		}

		// Between two instructions the script can yield, and its memory can be measured, which drops the locals that have no value
		// yet and all that is above the count of the value stack. (Research/RegisterVm/yields.sh does it with random programs.)
		// Each block that has ended was looked for among the variables that closures hold, in all of the calls: one measurement
		// took 1.4 s with 13,000 calls, and no time limit could stop it.
		[Test]
		public void RegisterVm_AMeasurementOfADeepRecursionIsFast()
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.Options.RegisterVm = true;
			long best = long.MaxValue;
			s.Globals["measure"] = (Action)(() =>
			{
				for (int k = 0; k < 3; k++)
				{
					var watch = System.Diagnostics.Stopwatch.StartNew();
					s.MeasureMemory();
					best = Math.Min(best, watch.ElapsedMilliseconds);
				}
			});
			Assert.AreEqual(15000, s.DoString(@"
				local keep
				local function f(n)
					do local ended = n keep = function() return ended end end
					local held = n
					local g = function() return held end
					if n == 0 then measure() return 0 end
					return f(n - 1) + g() - n + 1
				end
				return f(15000)").Number);
			Assert.Less(best, 100);
		}

		[Test]
		public void RegisterVm_AYieldAndAMeasurementAtEveryInstruction()
		{
			const string prelude = "local function id(...) return ... end local function none() end local function iter(n, k) k = (k or 0) + 1 if k <= n then return id(k, 'v' .. k) end end "
				+ "local mt = { __add = function() return id(7, 8) end, __index = function(t, k) return id(k .. '!', 1) end, __lt = function() return true end } local obj = setmetatable({}, mt) "
				+ "local function show(t) local o = {} for i = 1, 9 do o[i] = tostring(t[i]) end return table.concat(o, ',') .. tostring(t.x) end ";
			string[] bodies = {
				// values with an open end, that wait for others
				"local k = 1 local t = { id(9), [k] = 6, ... } return show(t)", "local k = 2 return show({ 1, 2, [k] = id(5, 6), x = 4, id(...) }), show({ [k] = 1, ... })",
				"return show({ none(), ... }), show({ ..., ... }), show({ id(...), nil, id(...) })", "return id(1, id(2, ...)), select('#', id(...), none(), ...)",
				"local t = {} t[id(2, 3)] = id(4, 5) return t[id(2, 3)], show({ pcall(id, ...) })", "local a, b, c = id(...) return c, b, a, id(id(...), ...)",
				// a local that holds parts of its value
				"local ok = a == b local no = not (a < b) return ok, no", "local s = a .. id('-') .. b .. #id({ 1, 2 }) return s", "local n = (a + b) * (a - id(3)) / (b + id(1)) return n",
				"local x = a > b and id(1) or b == 2 and 'two' or id(3) return x", "local x, y = (a + 1) * 2, { a, id(b), z = { ... } } return x, show(y), show(y.z)",
				"local x = obj + 1 local y = obj.q .. a local z = obj < obj return x, y, z", "local s = '' for i = 1, 4 do local part = i .. ':' .. (i * 2 + id(1)) s = s .. part end return s",
				// the variables of a loop
				"local s = 0 for i, v in iter, 3 do s = s .. i .. v end return s", "local n = 0 for w in ('a b c'):gmatch('%a') do n = n .. w end return n",
				"local s = '' for i, v in ipairs({ ... }) do local w = v s = s .. i .. tostring(w) end return s", "local s = 0 for i = 5, 1, -2 do local f = function() return i end s = s * 10 + f() end return s",
			};

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
				foreach (string body in bodies)
				{
					string source = prelude + "local function main(a, b, ...) " + body + " end return main(1, 2, 'p', 'q', 'r', 's')";
					string expected = null;

					for (int k = -1; k <= 13; k++)
					{
						Script s = new Script(CoreModules.Preset_Complete, version);
						s.Options.RegisterVm = k >= 0;
						DynValue f = s.LoadString(source);

						if (k <= 0)
						{
							string usual = f.Function.Call().ToString();
							Assert.AreEqual(expected ?? usual, usual, body);
							expected = usual;
							continue;
						}

						DynValue co = s.CreateCoroutine(f);
						s.Globals["waiting"] = co;
						co.Coroutine.AutoYieldCounter = k;
						DynValue result = co.Coroutine.Resume();

						while (co.Coroutine.State == CoroutineState.ForceSuspended)
						{
							s.MeasureMemory();
							result = co.Coroutine.Resume();
						}

						Assert.AreEqual(expected, result.ToString(), body + ", a yield every " + k);
					}
				}
		}

		// The value stack holds more than the 131,072 values that a '...' was made for.
		[Test]
		public void RegisterVm_ManyValues()
		{
			string[] cases = {
				"local function f(...) local a = ... return select('#', ...), a, (select(-1, ...)) end return f(values(1, N))",
				"local function f(x, ...) local a, b = ... return x, a, b, select('#', ...), (select(N // 2, ...)) end return f(0, values(1, N))",
				"local function f(...) return ... end return select('#', f(values(1, N))), (f(values(1, N))), (select(-1, f(values(1, N))))",
				"local function f(...) local t = { ... } return #t, t[1], t[N], t[N // 2] end return f(values(1, N))",
				"local function f(...) local t = table.pack(...) return t.n, t[1], t[N] end return f(values(1, N))",
				"local function f(...) return select('#', ...), ... end local function g(...) return (f(...)) end return g(values(1, N))",
				"local function f(...) return select('#', select(3, ...)), (select(3, ...)) end return f(values(1, N))",
				"local t = { values(1, N) } return #t, t[1], t[N]",
				"local co = coroutine.wrap(function(...) local a = coroutine.yield(...) return a end) return select('#', co(values(1, N))), co(7)",
				"local function f(...) return pcall(select, '#', ...) end return f(values(1, N))",
				"local function f(...) return pcall(function(...) return select('#', ...), (select(-1, ...)) end, ...) end return f(values(1, N))",
				"return count(values(1, N))", "local function f(...) return count(...) end return f(values(1, N))",
				"local function f(...) local s = 0 for i = N - 2, N do s = s + (select(i, ...)) end return s end return f(values(1, N))",
				"return select('#', string.byte(string.rep('b', N), 1, -1)), (select(-1, string.byte(string.rep('b', N), 1, -1)))",
			};
			int right = 0;

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
				foreach (int n in version == LuaVersion.Lua52 ? new[] { 262143, 262144, 262145, 999000 } : new[] { 1000, 300000, 999990 })
					foreach (string c in cases)
					{
						string[] results = new string[3];

						// Stack code with few values says what is right; with many it can say "stack overflow".
						for (int k = 0; k < 3; k++)
						{
							int count = k == 0 ? 1000 : n;
							Script s = new Script(CoreModules.Preset_Complete, version);
							s.Options.RegisterVm = k == 2;
							s.Globals["count"] = DynValue.NewCallback((x, args) => DynValue.NewTuple(DynValue.NewNumber(args.Count), args[args.Count - 1]));
							s.DoString("local t = {} for i = 1, " + count + " do t[i] = i end local unpack = table.unpack function values(i, j) return unpack(t, i, j) end");

							try
							{
								results[k] = s.DoString(c.Replace("N // 2", (count / 2).ToString()).Replace("N", count.ToString())).ToPrintString().Replace(".0", "");
							}
							catch (ScriptRuntimeException e)
							{
								results[k] = e.Message;
							}
						}

						string many = System.Text.RegularExpressions.Regex.Replace(results[0], @"\b(1000|500|998|999|2997)\b", m =>
							m.Value == "500" ? (n / 2).ToString() : m.Value == "2997" ? (3L * n - 3).ToString() : (n - 1000 + int.Parse(m.Value)).ToString());
						string what = c + " with " + n + ", " + version;

						if (results[1] != "stack overflow" && !results[1].Contains("too many"))
							Assert.AreEqual(many, results[1], what + ", stack code");

						if (results[2].Contains("stack overflow") || results[2].Contains("too many"))
						{
							Assert.Greater(n, 300000, what + ": " + results[2]);
							continue;
						}

						Assert.AreEqual(many, results[2], what);
						right++;
					}

			Assert.Greater(right, 70);
		}

		// A debugger looks at register code where it is, from wherever it comes: a block that ends there still closes its
		// variables, once and in order. Steps by instruction are steps by statement in register code.
		[Test]
		public void RegisterVm_ADebuggerThatAttachesAtTheEndOfABlock()
		{
			string[][] blocks = {
				new[] { "for i = 1, 3 do", "end" }, new[] { "for i = 1.5, 3.5 do", "end" }, new[] { "for i = 3, 1, -1 do", "end" },
				new[] { "for _, i in ipairs({ 1, 2, 3 }) do", "end" }, new[] { "for i in next, { 1, 2, 3 }, nil, c('loop') do", "end" },
				new[] { "local i = 0 while i < 3 do i = i + 1", "end" }, new[] { "local i = 0 repeat i = i + 1", "until i >= 3" },
				new[] { "local i = 1 do", "end" }, new[] { "local i = 1 if i == 1 then", "else log('no') end" },
				new[] { "local i = 2 if attach() and i == 1 then log('one') elseif attach() and i == 2 then", "elseif attach() then log('no') end" },
				new[] { "for h = 1, 2 do for i = 1, 2 do", "end end" }, new[] { "for h = 1, 2 do local x <close> = c('x' .. h) for i = 1, 2 do", "end end" },
			};
			string[] ends = {
				"attach()", "local v = attach()", "if attach() then end", "if attach() then goto continue end log('not') ::continue::",
				"do local z <close> = c('z') attach() end", "if attach() then local z <close> = c('z') attach() end",
				"while true do local z <close> = c('z') attach() break end", "repeat local z <close> = c('z') attach() until attach()",
				"for j = 1, 2 do local z <close> = c('z' .. j) attach() end", "for j in next, { 1, 2 }, nil, c('inner') do attach() end",
				"for j = 1, 2 do local z <close> = c('z' .. j) for k = 1, 2 do local w <close> = c('w' .. k) attach() if k == 2 then goto continue end end end ::continue::",
				"for j = 1, 2 do for k = 1, 2 do local w <close> = c('w' .. k) attach() if k == 1 then break end end attach() end",
				"if i == 2 then attach() break end", "if i == 2 then attach() return i end", "if i == 2 then return attach() end",
				"local z <close> = setmetatable({}, { __close = function() attach() log('z' .. i) end })",
				"fs[#fs + 1] = function() i = i + 1 return i end attach()", "pcall(function() local z <close> = c('z') attach() error('x') end)",
				"do local q = i * 10 fs[#fs + 1] = function() return q end end attach()", // register code closes q at the end of the loop
				"",
			};
			int programs = 0;

			foreach (string[] block in blocks)
				foreach (string end in ends)
				{
					string source = @"
						local text, fs = {}, {}
						local function log(s) text[#text + 1] = s end
						local function c(name) return setmetatable({}, { __close = function() log(name) end }) end
						local function run()
							" + block[0] + " local y <close> = c('y' .. i) fs[#fs + 1] = function() return i end " + end + " " + block[1] + @"
							log('after') attach()
						end
						log(tostring((run())))
						for k = 1, #fs do log(tostring(fs[k]())) end
						return table.concat(text, ' ')";

					string expected = null;
					int calls = 1;

					// Without a debugger, then with one of each kind that comes at each call of attach. The first of all is the
					// stack engine.
					for (int at = 0; at <= calls; at++)
						for (int k = at == 0 ? 0 : 1; k < (at == 0 ? 2 : 3); k++)
						{
							Script s = new Script(CoreModules.Preset_Default, LuaVersion.Lua55);
							s.Options.RegisterVm = k >= 1;
							int count = 0;
							var step = k == 2 ? DebuggerAction.ActionType.ByteCodeStepIn : DebuggerAction.ActionType.StepIn;
							s.Globals["attach"] = (Func<bool>)(() =>
							{
								if (++count == at)
									s.AttachDebugger(new Watcher() { Step = step });

								return true;
							});

							DynValue f;

							try
							{
								f = s.LoadString(source);
							}
							catch (SyntaxErrorException) // break outside a loop, or a label before 'until'
							{
								at = calls;
								break;
							}

							string result = f.Function.Call().String;
							Assert.AreEqual(expected ?? result, result, block[0] + " " + end + " " + block[1] + ", at call " + at + (k == 0 ? ", stack code" : k == 2 ? ", by instruction" : ""));
							expected = result;
							calls = count;
							programs++;
						}
				}

			Assert.Greater(programs, 1000);
		}

		// Of the chunk of the function: all functions of one have register code, or none.
		private static bool IsRegisterCode(DynValue function)
		{
			const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
			object chunk = typeof(Closure).GetField("Chunk", any).GetValue(function.Function);
			// NativeAOT keeps the field for the name of its type. The interpreter can also be compiled into the tests.
			Type type = Type.GetType("MoonSharp.Interpreter.Execution.VM.ByteCode, MoonSharp.Interpreter") ?? chunk.GetType();
			return ((Array)type.GetField("Registers", any).GetValue(chunk)).Length > 0;
		}

		// Script.LoadFunction with a table: the function has _ENV as a local, which it reads from its upvalue when it starts.
		[TestCase(true)]
		[TestCase(false)]
		public void RegisterVm_AFunctionWithItsOwnEnvironment(bool registers)
		{
			Script script = new Script();
			script.Options.RegisterVm = registers;
			Table globals = new Table(script);
			globals["b"] = 10;
			script.Globals["b"] = 1000;

			Func<string, object[], string> call = (code, arguments) =>
			{
				DynValue result = script.Call(script.LoadFunction(code, globals), arguments);
				return string.Join(", ", (result.Type == DataType.Tuple ? result.Tuple : new[] { result }).Select(v => v.ToPrintString()).ToArray());
			};

			Assert.AreEqual("12", call("function(a) return a + b end", new object[] { 2 }));
			Assert.AreEqual("3, 13, 2", call("function(a, ...) local n = #{ ... } return a, a + b, n end", new object[] { 3, 4, 5 }));
			Assert.AreEqual("16", call("function(a) local function inner(x) return x + b end return inner(a) end", new object[] { 6 }));
			Assert.AreEqual("false, 7", call("function(a) c = a return _ENV == nil, c end", new object[] { 7 }));
			Assert.AreEqual(7.0, globals.Get("c").Number, "a global of the function is a field of its table");
			Assert.AreEqual("5", call("function(a) local _ENV = { b = 4 } return a + b end", new object[] { 1 }));

			var error = Assert.Throws<ScriptRuntimeException>(() => call("function(a) return a + missing end", new object[] { 1 }));
			StringAssert.Contains("global 'missing'", error.DecoratedMessage);
		}

		// The count of a call is a byte: from 121 arguments on they are open values (ROp.Open).
		[TestCase(true)]
		[TestCase(false)]
		public void RegisterVm_ACallWithManyArguments(bool registers)
		{
			foreach (int count in new[] { 119, 120, 121, 130, 300 })
			{
				string arguments = string.Join(", ", new string[count].Select((x, k) => (k + 1).ToString()).ToArray());
				Script script = new Script(CoreModules.Preset_Complete);
				script.Options.RegisterVm = registers;
				script.Options.BinaryChunks = BinaryChunks.Allowed;
				script.DoString(@"
					function sum(...) local s = 0 for _, v in ipairs({ ... }) do s = s + v end return s, select('#', ...) end
					function two() return 1000, 2000 end
					o = { base = 5 } function o:m(...) return self.base + select('#', ...), (select(-1, ...)) end");

				script.DoString("function calls(...) return "
					+ "{ sum(" + arguments + ") }, { select('#', " + arguments + ") }, { o:m(" + arguments + ") }, "
					+ "{ sum(" + arguments + ", two()) }, { sum(" + arguments + ", ...) }, { select(" + count + ", " + arguments + ", ...) } end");
				Assert.AreEqual(registers, IsRegisterCode(script.Globals.Get("calls")));

				int total = count * (count + 1) / 2;
				string expected = total + " " + count + ", " + count + ", " + (5 + count) + " " + count + ", "
					+ (total + 3000) + " " + (count + 2) + ", " + (total + 15) + " " + (count + 2) + ", " + count + " 7 8";

				foreach (string calls in new[] { "calls", "load(string.dump(calls))" })
				{
					DynValue result = script.DoString("local r = { " + calls + "(7, 8) } for k = 1, #r do r[k] = table.concat(r[k], ' ') end return table.concat(r, ', ')");
					Assert.AreEqual(expected, result.String, count + " " + calls);
				}
			}
		}

		static string TextOf(DynValue r)
		{
			return string.Join(", ", (r.Type == DataType.Tuple ? r.Tuple : new[] { r }).Select(v => v.ToPrintString()).ToArray());
		}

		// Runs each source, from the source and, unless it has a third part that says why not, from its dump, and asks for its result; as
		// register code nothing may stay stack code.
		private static void AssertRuns(bool registers, string before, IEnumerable<string[]> cases)
		{
			UserData.RegisterType<Grid>();
			Script script = new Script(CoreModules.Preset_Complete);
			script.Options.RegisterVm = registers;
			script.Options.BinaryChunks = BinaryChunks.Allowed;
			script.Options.LuauFeatures = LuauFeatures.CompoundAssignment;
			script.Globals["grid"] = new Grid();
			script.DoString(before);

			foreach (string[] c in cases)
			{
				DynValue f = script.LoadString(c[0]);
				Assert.AreEqual(registers, IsRegisterCode(f), c[0]);
				Assert.AreEqual(c[1], TextOf(script.Call(f)), c[0]);

				if (c.Length > 2)
					continue;

				script.Globals["chunk"] = f;
				Assert.AreEqual(c[1], TextOf(script.DoString("return load(string.dump(chunk))()")), c[0] + ", from its dump");
			}
		}

		// { f(), x = g() }: all the values of f have to wait while g runs, as one (ROp.Pack).
		[TestCase(true)]
		[TestCase(false)]
		[EveryLuaVersion]
		public void RegisterVm_ACallBeforeANamedField(bool registers)
		{
			const string before = @"
				function none() end
				function one() return 1 end
				function two() return 1, 2 end
				function many() return table.unpack(list, 1, 100) end
				list = {} for i = 1, 100 do list[i] = i end
				log = ''
				function note(x, ...) log = log .. x return ... end
				function show(t) local keys = {} for k, v in pairs(t) do keys[#keys + 1] = tostring(k) .. '=' .. tostring(v) end return #t .. ' ' .. table.concat(keys, ' ') end";

			AssertRuns(registers, before, new[]
			{
				new[] { "return show({ none(), x = one() })", "0 x=1" },
				new[] { "return show({ one(), x = one() })", "1 x=1 1=1" },
				new[] { "return show({ two(), x = two() })", "2 x=1 1=1 2=2" },
				new[] { "local t = { many(), x = two() } return #t, t[1], t[50], t[100], t.x", "100, 1, 50, 100, 1" },
				new[] { "return show({ 7, 8, two(), x = two() })", "4 x=1 1=7 2=8 3=1 4=2" },
				new[] { "return show({ two(), two(), 9, two(), x = two() })", "5 x=1 1=1 2=1 3=9 4=1 5=2" },
				new[] { "return show({ x = two(), two(), [one()] = 'no', y = two() })", "2 x=1 1=1 y=1 2=2" },
				new[] { "return show({ two(), [2] = one(), [3] = two() })", "3 2=2 3=1 1=1" },
				new[] { "return show({ 5, none(), x = one() })", "1 x=1 1=5" },
				new[] { "local function f(...) return show({ ..., x = one() }) end return f(4, nil, 6) .. ' ' .. f() .. ' ' .. f(3)", "3 x=1 1=4 3=6 0 x=1 1 x=1 1=3" },
				new[] { "return show({ ({ two(), x = one() })[2], two(), y = ({ two(), x = one() }).x })", "3 y=1 1=2 2=1 3=2" },
				new[] { "log = '' local t = { note('a', 1), note('b', 1, 2), x = note('c', 3), [note('d', 'y')] = note('e', 4) } return log, show(t)", "abcde, 3 x=3 y=4 1=1 2=1 3=2" },
				// The table goes to a local that the fields can see, and the call yields while the values wait.
				new[] { "local t = { 5, 6 } t = { table.unpack(t), x = #t, y = t[1] } return show(t)", "2 x=2 y=5 1=5 2=6" },
				new[] { "local co = coroutine.wrap(function() return show({ two(), x = coroutine.yield(1), y = coroutine.yield(2) }) end) co() co(8) return co(9)", "2 x=8 y=9 1=1 2=2" },
			});
		}

		// Says which indexes it got.
		public class Grid
		{
			public string Log = "";
			public int this[int a] { get { Log += "get " + a + ";"; return a; } set { Log += "set " + a + "=" + value + ";"; } }
			public int this[int a, int b] { get { Log += "get " + a + "," + b + ";"; return a * b; } set { Log += "set " + a + "," + b + "=" + value + ";"; } }
			public int this[int a, int b, int c] { get { Log += "get " + a + "," + b + "," + c + ";"; return a; } set { Log += "set " + a + "," + b + "," + c + "=" + value + ";"; } }
			public string Taken() { string log = Log; Log = ""; return log; }
		}

		// a, t[f()] = 1, 2: an object gets all the values of f as indexes, a table the first.
		[TestCase(true)]
		[TestCase(false)]
		[EveryLuaVersion]
		public void RegisterVm_ACallAsAnIndexAmongSeveralTargets(bool registers)
		{
			const string before = @"
				function none() end
				function two() return 1, 2 end
				log = ''
				function note(x, ...) log = log .. x return ... end";

			AssertRuns(registers, before, new[]
			{
				new[] { "local t, a = {} a, t[two()] = 5, 6 return a, t[1], t[2]", "5, 6, nil" },
				new[] { "local t = {} t[two()], t[(two())] = 5, 6 return t[1], t[2]", "5, nil" },
				new[] { "local t = {} t.x, t[two()], y = two() return t.x, t[1], y", "1, 2, nil" },
				new[] { "local a a, grid[two()] = 5, 6 return a, grid.Taken()", "5, set 1,2=6;" },
				new[] { "local t = {} grid[two()], t[two()], grid[3] = 5, 6, 7 return t[1], grid.Taken()", "6, set 3=7;set 1,2=5;" },
				new[] { "local function f(...) grid[...], grid[(...)] = 5, 6 return grid.Taken() end return f(3, 4) .. ' ' .. f(8)", "set 3=6;set 3,4=5; set 8=6;set 8=5;" },
				new[] { "log = '' local t = {} note('a', t)[note('b', 1, 2)], note('c', t)[note('d', 3)] = note('e', 5), note('f', 6) return log, t[1], t[3]", "abcdef, 5, 6" },
				new[] { "local t = {} local ok, e = pcall(function() local a a, t[none()] = 1, 2 end) return ok, e:match('table index is nil')", "false, table index is nil" },
				// The one target of a compound assignment is read and written.
				new[] { "local t = { 5 } t[two()] += 2 return t[1]", "7" },
				new[] { "grid[two()] *= 5 return grid.Taken()", "get 1,2;set 1,2=10;" },
				new[] { "local co = coroutine.wrap(function() local a, t = 0, {} a, t[coroutine.yield(1)], grid[coroutine.yield(2)] = coroutine.yield(3), 7, 8 return a, t[4], grid.Taken() end) co() co(4) co(5, 6) return co(9)", "9, 7, set 5,6=8;" },
			});
		}

		private static string Repeat(string s, int count)
		{
			return new StringBuilder().Insert(0, s, count).ToString();
		}

		// A chain parses in a loop into a tree as deep as the chain is long. The register compiler goes down 32 operands at a time
		// (RegisterCompiler.Shorten) and gave a function up at 100.
		[TestCase(true)]
		[TestCase(false)]
		[EveryLuaVersion]
		public void RegisterVm_ChainsOfAnyLength(bool registers)
		{
			const string before = "function counter() local c = 0 return function(a) c = c + (a or 1) return c end end t = { n = 5 } t.a = t t[1] = t";
			string point = Script.DefaultOptions.LanguageVersion == LuaVersion.Lua55 ? ".0" : "";
			var cases = new List<string[]>();

			foreach (int n in new[] { 31, 32, 33, 64, 65, 66, 97, 100, 129, 1000, 3000 })
			{
				// The first operand goes on: the second ones have to run in their order.
				cases.Add(new[] { "local x = 2 return x" + Repeat(" + x", n), (2 * n + 2).ToString() });
				cases.Add(new[] { "local g = counter() return g()" + Repeat(" - g() * 2", n), (1 - (n + 1) * (n + 2) + 2).ToString() });
				cases.Add(new[] { "local x = 8 return (x" + Repeat(" / 2 * 2", n) + ")", "8" + point });
				cases.Add(new[] { "return t" + Repeat(".a", n) + ".n, t" + Repeat("[1]", n) + ".n", "5, 5" });
				cases.Add(new[] { "local n, f = 0 function f(a) n = n + a return f end f" + Repeat("(2)", n) + " return n", (2 * n).ToString() });
				cases.Add(new[] { "local o = { n = 0 } function o:m(a) self.n = self.n + a return self end return o" + Repeat(":m(2)", n) + ".n", (2 * n).ToString() });
				cases.Add(new[] { "local x = 1 return x == 0" + Repeat(" == false", n % 2 == 0 ? n : n + 1), "false" });
				// ... and stop where the result is known.
				cases.Add(new[] { "local g = counter() return g() > 40" + Repeat(" or g() > 40 and 'at' .. g()", n) + ", g()", n < 40 ? "false, " + (n + 2) : "at42, 43" });
				cases.Add(new[] { "local g, r = counter() if g() == 0" + Repeat(" or g() == 70", n) + " then r = 'yes' else r = 'no' end return r, g()", (n >= 69 ? "yes, 71" : "no, " + (n + 2)) });
				cases.Add(new[] { "local g, r = counter() if g() ~= 0" + Repeat(" and g() ~= 70", n) + " then r = 'yes' else r = 'no' end return r, g()", (n >= 69 ? "no, 71" : "yes, " + (n + 2)) });
				cases.Add(new[] { "local g, n = counter(), 0 while g() < 500" + Repeat(" and n < 5", n) + " do n = n + 1 end return n, g()", "5, 7" });
				cases.Add(new[] { "local x, g = 1, counter() local function f(...) return select('#', ...), (select(3, ...)), (select(-1, ...)) end return f(0, x" + Repeat(" + x", n) + ", g()" + Repeat(" + g()", n) + ", x"
					+ Repeat(" - x", n) + ")", "4, " + ((n + 1) * (n + 2) / 2) + ", " + (1 - n) });
				// The other way round: a .. (b .. c), a ^ (b ^ c)
				cases.Add(new[] { "local x, g = 1, counter() return x" + Repeat(" ^ g()", n) + ", g(), 2 ^ x" + Repeat(" ^ 1", n), "1" + point + ", " + (n + 1) + ", 2" + point });
				cases.Add(new[] { "local g = counter() local s = 0" + Repeat(" .. g() .. ','", n) + " return #s, s:sub(1, 9), s:match(',(%d+),$')", null });
				cases.Add(new[] { "local ok, e = pcall(function() return t" + Repeat(".a", n) + ".b.c end) return ok, (e:gsub('^.-: ', ''))", Script.DefaultOptions.LanguageVersion == LuaVersion.Lua55
					? "false, attempt to index a nil value (field 'b')" : "false, attempt to index field 'b' (a nil value)" });
			}

			foreach (string[] c in cases)
				c[1] = c[1] ?? OfTheStackEngine(before, c[0]);

			AssertRuns(registers, before, cases);
		}

		private static string OfTheStackEngine(string before, string source)
		{
			Script script = new Script(CoreModules.Preset_Complete);
			script.Options.RegisterVm = false;
			script.DoString(before);
			return TextOf(script.DoString(source));
		}

		// What the parser takes has register code: Lua's 200 levels.
		[TestCase(true)]
		[TestCase(false)]
		[EveryLuaVersion]
		public void RegisterVm_NestingAsDeepAsTheParserTakes(bool registers)
		{
			var cases = new List<string[]>();

			foreach (int n in new[] { 45, 60, 90, 97 })
				foreach (string[] c in new[] {
					new[] { "return ", "(", "x", ")", "3" }, new[] { "return ", "x + (", "x", ")", (3 * n + 3).ToString() }, new[] { "return ", "x ~= (", "x", ")", null }, new[] { "return ", "not (", "x", ")", n % 2 == 0 ? "true" : "false" },
					new[] { "return ", "x and (", "x", ")", "3" }, new[] { "return ", "f(", "x", ")", (3 + n).ToString() }, new[] { "return #", "{ ", "x", " }", "1" }, new[] { "if ", "x == 3 and (", "x > 5", ") then return 'yes' end return 'no'", "no" } })
					cases.Add(new[] { "local x = 3 " + c[0] + Repeat(c[1], n) + c[2] + (c[3].StartsWith(")") ? Repeat(")", n) + c[3].Substring(1) : Repeat(c[3], n)), c[4] });

			foreach (int n in new[] { 60, 101, 150, 195 })
				foreach (string[] c in new[] {
					new[] { "do ", "4" }, new[] { "if x then ", "4" }, new[] { "for i = 1, 1 do local y = i ", "4" }, new[] { "for _, v in ipairs({ 1 }) do ", "4" }, new[] { "while x == 3 do ", "4" } })
				{
					string source = "local x = 3 " + Repeat(c[0], n) + "x = x + 1" + Repeat(" end", n) + " return x";
					cases.Add(c[0].StartsWith("for i") && n > 60 ? new[] { source, c[1], "its dump is refused: too costly to check" } : new[] { source, c[1] });
				}

			cases.Add(new[] { "local x = 3 return " + Repeat("(function() return ", 60) + "x" + Repeat(" end)()", 60), "3" });

			foreach (string[] c in cases)
				c[1] = c[1] ?? OfTheStackEngine("", c[0]);

			AssertRuns(registers, "function f(x) return x + 1 end", cases);
		}

		// Eight operators of rising priority in each other are one level for the parser here and eight for Lua, which takes 22 of these.
		// The register compiler takes more, and then ends the load as the parser does.
		[Test]
		public void RegisterVm_OperatorsNestedTooDeepAreASyntaxError()
		{
			foreach (int n in new[] { 22, 30, 190 })
			{
				Script script = new Script(CoreModules.Preset_Complete);
				string source = "local x = 3 return " + Repeat("x or x and x == x .. x + x * -x ^ (", n) + "x" + Repeat(")", n);

				if (n < 100)
				{
					Assert.AreEqual(3, script.DoString(source).Number);
					continue;
				}

				var ex = Assert.Throws<SyntaxErrorException>(() => script.DoString("\n" + source, null, "deep"));
				Assert.AreEqual("chunk has too many syntax levels", ex.Message);
				StringAssert.StartsWith("deep:", ex.DecoratedMessage);
				Assert.AreEqual(1, script.DoString("return 1").Number, "the script works");
			}
		}

		// Calls among the positional values and the named fields of a constructor run as they are written, so the values wait in registers. There
		// was a limit of 100 for them; with 3,300 of them the table gets its values in parts.
		[TestCase(true)]
		[TestCase(false)]
		[EveryLuaVersion]
		public void RegisterVm_ALongConstructorWithCalls(bool registers)
		{
			const string before = @"
				function none() end
				function two() return 1, 2 end
				log = 0
				function f(x, ...) log = (log * 31 + x) % 1000003 return x, ... end
				function show(t) local keys = {} for k, v in pairs(t) do keys[#keys + 1] = tostring(k) .. '=' .. tostring(v) end return #t .. ' ' .. table.concat(keys, ' ') end";

			var cases = new List<string[]>
			{
				new[] { "return show({ f(1), x = f(2), f(3), f(4), y = f(5), [f(6)] = f(7), f(8, 9, 10) })", "6 x=2 y=5 6=10 1=1 2=3 3=4 4=8 5=9" },
				new[] { "local u = 1 local function up() u = u + 1 return u end return show({ u, up(), a = u, up(), b = up(), [u] = 'k', u, up() })", "5 a=2 b=4 4=4 1=1 2=2 3=3 5=5" },
				new[] { "return show({ f(1), nil, a = f(2), none(), nil, b = f(3), 'e' })", Script.DefaultOptions.LanguageVersion == LuaVersion.Lua55 ? "5 a=2 b=3 1=1 5=e" : "5 a=2 b=3 1=1 5=e" },
			};

			foreach (int pairs in new[] { 49, 50, 101, 130, 1100 })
				foreach (string last in new[] { "", "7", "two()", "none()", "two(), z = f(9)" })
				{
					var constructor = new StringBuilder();
					int log = 0;

					for (int k = 1; k <= pairs; k++)
					{
						constructor.Append("f(" + k + "), x" + k + " = f(" + (k + 5) + "), ");
						log = (int)((log * 31L + k) % 1000003 * 31 + k + 5) % 1000003;
					}

					int more = last == "" || last == "none()" ? 0 : last == "7" ? 1 : 2;

					if (last.EndsWith("f(9)"))
						log = (int)((log * 31L + 9) % 1000003);

					cases.Add(new[] { "log = 0 local t = { " + constructor + last + " } local named, sum = 0, 0 for k, v in pairs(t) do if type(k) == 'string' then named = named + 1 sum = sum + v end end "
						+ "return log, #t, t[1], t[" + pairs + "], t[" + (pairs + 2) + "], t.x1, t.x" + pairs + ", named, sum",
						log + ", " + (pairs + more) + ", 1, " + pairs + ", " + (more == 2 ? "2" : "nil") + ", 6, " + (pairs + 5) + ", " + (pairs + (last.EndsWith("f(9)") ? 1 : 0))
						+ ", " + (pairs * (pairs + 1) / 2 + 5 * pairs + (last.EndsWith("f(9)") ? 9 : 0)) });
				}

			AssertRuns(registers, before, cases);
		}

		// The count of the variables is a byte of the instruction: from 127 on it is in the one that follows.
		[TestCase(true)]
		[TestCase(false)]
		[EveryLuaVersion]
		public void RegisterVm_AGenericForWithManyVariables(bool registers)
		{
			const string before = @"
				function count(...) local n = 0 for k = 1, select('#', ...) do if select(k, ...) ~= nil then n = n + 1 end end return n end
				function numbers(n) return function(_, k) if k < 3 then local r = {} for i = 1, n do r[i] = k + i end return table.unpack(r, 1, n) end end, nil, 0 end";

			foreach (int variables in new[] { 100, 101, 126, 127, 128, 300 })
			{
				string names = string.Join(", ", new string[variables].Select((x, k) => "v" + (k + 1)).ToArray());
				string loop = "local n, last = 0 local list = setmetatable({ 7, 8, 9 }, { __index = function() end }) for " + names + " in {0} do n = n * 10 + count(" + names + ") last = v" + variables + " v"
					+ variables + ", v3 = 5, 6 end return n, last";

				AssertRuns(registers, before, new[]
				{
					new[] { loop.Replace("{0}", "pairs({ 7, 8, 9 })"), "222, nil" },
					new[] { loop.Replace("{0}", "ipairs({ 7, 8, 9 })"), "222, nil" },
					new[] { loop.Replace("{0}", "ipairs(list)"), "222, nil" },
					new[] { loop.Replace("{0}", "('ab'):gmatch('(.)()')"), "22, nil" },
					new[] { loop.Replace("{0}", "coroutine.wrap(function() coroutine.yield(1, 2, 3) coroutine.yield(4) end)"), "31, nil" },
					new[] { loop.Replace("{0}", "numbers(" + variables + ")"), ((variables * 10 + variables) * 10 + variables) + ", " + (2 + variables) },
				});
			}
		}

		// Lua 5.2 here takes f(..., a), which Lua refuses: '...' is one of the parameters then, with one value.
		[TestCase(true)]
		[TestCase(false)]
		[Lua52]
		public void RegisterVm_AParameterAfterVarArgs(bool registers)
		{
			AssertRuns(registers, "", new[]
			{
				new[] { "local function f(..., a) return a, ..., a end return f(1, 2, 3)", "2, 1, 2" },
				new[] { "local function f(..., a) return a, ... end return f(1), select('#', f())", "nil, 2" },
				new[] { "local function f(a, ..., b) return select('#', ...), ..., b, #{ ... }, a end return f(4, 5, 6, 7)", "1, 5, 6, 1, 4" },
				new[] { "local function f(..., a) local t = { ... } local x, y = ... return #t, x, y, a, (...) end return f(1, 2, 3)", "1, 1, nil, 2, 1" },
				new[] { "local function f(..., a) return function() a = a + 1 return a end, ... end local g, x = f(7, 8) g() return g(), x", "10, 7" },
				new[] { "local o = { n = 5 } function o:f(..., a) return self.n, a, ... end return o:f(1, 2)", "5, 2, 1" },
				// Of two, the last one has the values.
				new[] { "local function f(..., a, ...) return a, ... end return f(1, 2, 3, 4)", "2, 3, 4" },
				new[] { "local function f(..., a) return (...).x end return select(2, pcall(f, nil, 1)):match('attempt to index .*')", "attempt to index a nil value" },
			});
		}

		// x[1, 2]: only a C# object takes several indexes.
		[TestCase(true)]
		[TestCase(false)]
		[EveryLuaVersion]
		public void RegisterVm_SeveralIndexes(bool registers)
		{
			const string before = @"
				function none() end
				function two() return 1, 2 end
				function wrong(f, ...) return (select(2, pcall(f, ...)):match('cannot multi%-index.*')) end";

			AssertRuns(registers, before, new[]
			{
				new[] { "local x = false if x then x[1, 2] = 3 end return 4", "4" },
				new[] { "return grid[3, 4], grid[two(), 5], grid[7, two()], grid.Taken()", "12, 5, 7, get 3,4;get 1,5;get 7,1,2;" },
				new[] { "return grid[8, none()], grid[(two()), (two())], grid.Taken()", "8, 1, get 8;get 1,1;" },
				new[] { "grid[3, 4] = 5 grid[5, two()] = two() grid[6, none()] = 7 return grid.Taken()", "set 3,4=5;set 5,1,2=1;set 6=7;" },
				new[] { "local a a, grid[3, 4], grid[two()] = 1, 2, 3 return a, grid.Taken()", "1, set 1,2=3;set 3,4=2;" },
				new[] { "local function f(...) grid[9, ...], grid[...] = grid[..., 3], 5 return grid.Taken() end return f(2)", "get 2,3;set 2=5;set 9,2=6;" },
				new[] { "grid[3, 4] += 2 return grid.Taken()", "get 3,4;set 3,4=14;" },
				new[] { "local g = grid local function change() g = nil return 6 end return g[2, change()], g, grid.Taken()", "12, nil, get 2,6;" },
				new[] { "return wrong(function(t) return t[1, 2] end, {}), wrong(function(t) t[1, 2] = 3 end, {})", "cannot multi-index a table. userdata expected, cannot multi-index a table. userdata expected" },
				new[] { "local t = setmetatable({}, { __index = function() end, __newindex = function() end }) return wrong(function() return t[1, 2] end), wrong(function() t[1, 2] = 3 end)",
					"cannot multi-index through metamethods. userdata expected, cannot multi-index through metamethods. userdata expected" },
				new[] { "local t = setmetatable({}, { __index = grid, __newindex = grid }) t[4, 5] = 6 return t[2, 3], grid.Taken()", "6, set 4,5=6;get 2,3;" },
				new[] { "local ok, e = pcall(function() local n n[1, 2] = 3 end) return ok, e:match('attempt to index .*')", Script.DefaultOptions.LanguageVersion == LuaVersion.Lua55
					? "false, attempt to index a nil value (local 'n')" : "false, attempt to index local 'n' (a nil value)" },
				new[] { "local co = coroutine.wrap(function() return grid[coroutine.yield(1), coroutine.yield(2)] end) co() co(4) return co(5), grid.Taken()", "20, get 4,5;" },
			});
		}

		// A jump, the number of a constant, of an access to a field and of an inner function have 16 bits in an instruction. What needs
		// more has instructions of its own (JmpX, LoadKX), or does without a cache; such a function was stack code.
		[TestCase(true)]
		[TestCase(false)]
		[EveryLuaVersion]
		public void RegisterVm_AFunctionOfAnyLength(bool registers)
		{
			const int m = 33000;
			bool lua55 = Script.DefaultOptions.LanguageVersion == LuaVersion.Lua55;
			string far = Repeat("x = x + 1 ", m);
			Func<int, string, string> each = (count, text) => string.Join(" ", Enumerable.Range(1, count).Select(k => string.Format(text, k)).ToArray());

			var cases = new List<string[]>
			{
				new[] { "local x = 0 " + far + "return x", m.ToString() },
				new[] { "local x = 0 if x == 0 then " + far + "else x = -1 end if x == 5 then " + far + "elseif x == 6 then " + far + "else x = x * 2 end return x", (2 * m).ToString() },
				new[] { "local x, c = 0, 0 while c < 3 do c = c + 1 " + far + "if c == 2 then break end " + far + "end return x, c", 3 * m + ", 2" },
				new[] { "local x, c = 0, 0 repeat c = c + 1 " + far + "if c == 2 then goto on end " + far + "::on:: until c >= 3 return x, c", 5 * m + ", 3" },
				new[] { "local x, c, f = 0, 0 repeat c = c + 1 local z = c f = function() return z end " + far + "until z >= 3 return x, c, f()", 3 * m + ", 3, 3" },
				new[] { "local x = 0 for i = 1, 3 do " + far + "if i == 2 then goto continue end x = x * 2 " + far + "::continue:: end for i = 3, 1, -1.5 do " + far + "x = x + i end for i = 1, 0 do " + far
					+ "end return x", 13 * m + 4 + ".5" },
				new[] { "local x = 0 for k, v in pairs({ 1, 2, 3 }) do " + far + "if v == 2 then goto continue end x = x * 2 " + far + "::continue:: end "
					+ "for k in coroutine.wrap(function() coroutine.yield(1) coroutine.yield(2) end) do " + far + "x = x + k if k == 1 then x = x + 5 else break end end return x", (13 * m + 8).ToString() },
				new[] { "local x, c = 0, 0 ::top:: c = c + 1 " + far + "if c < 3 then goto top end goto done " + far + "::done:: return x, c", 3 * m + ", 3" },
				// Conditions over more than a jump can say.
				new[] { "local x = 0 local function f(...) return select('#', ...) end return x == 0 and f(" + each(m / 3, "x + {0} - x + {0},") + " 1) or f(" + each(m / 3, "x + {0} - x + {0},") + " 1)", (m / 3 + 1).ToString() },
				// Constants: loaded, as operands on both sides, compared, joined, as keys.
				new[] { "local s = 0 " + each(m, "s = s + {0}.25") + " s = 70000.125 - s + 80000.125 return s, 90000.125 * 2.5 - s, s < 91111.5 and s ~= 91112.5",
					(150000.25 - (m * (m + 1.0) / 2 + m * 0.25)).ToString("0.0##") + ", " + (225000.3125 - 150000.25 + m * (m + 1.0) / 2 + m * 0.25).ToString("0.0###") + ", true" },
				new[] { "local t = { " + each(20000, "'s{0}', {0}.5,") + " } t['last' .. #t] = 'end' return #t, t[1], t[39999] .. '-' .. t[40000] .. '-' .. t.last40000", "40000, s1, s20000-20000.5-end" },
				new[] { "local t = {} " + each(m, "t[{0}.5] = 'v{0}'") + " t.x = t[1.5] t.y = t.x .. t[32999.5] return t[33000.5], t.x, t.y", "v33000, v1, v1v32999" },
				// Accesses to fields, globals and methods.
				new[] { "local s = 0 " + each(m, "g{0} = {0}") + " for k = 1, " + m + " do s = s + _G['g' .. k] _G['g' .. k] = nil end g1 = 7 g1 = g1 + 1 return s, g1, g2, math.floor(2.5), ('x'):rep(3)", m * (m + 1L) / 2 + ", 8, nil, 2, xxx" },
				new[] { "local t, u, o = {}, { a = { b = {} } }, { n = 0 } function o:m(a) self.n = self.n + a return self end " + each(m, "t.f{0} = {0}") + " function u.a.b.f() return 7 end "
					+ "function u.a:g() return self.b.f() end o:m(2):m(3) t.x = o.n t.y = (t.x or 0) + t.f33000 local r = { name = 'n', { id = 5 } } return t.f1, t.f33000, t.x, t.y, u.a:g(), o:m(1).n, r.name, r[1].id",
					"1, 33000, 5, 33005, 7, 6, n, 5" },
				new[] { "local r = { " + each(m / 2, "{{ id = {0}, name = 'n{0}' }},") + " } local s = 0 for _, v in ipairs(r) do s = s + v.id end return #r, s, r[1].name, r[#r].name", m / 2 + ", " + m / 2 * (m / 2 + 1L) / 2 + ", n1, n" + m / 2 },
				// Inner functions.
				new[] { "local t, up = {}, 3 " + each(m, "t[{0}] = function() return {0} + up end") + " return t[1](), t[32768](), t[32769](), t[33000]()", "4, 32771, 32772, 33003" },
				// The line and the names of an error.
				new[] { "local ok, e = pcall(function() local x, t = 0, {} " + far + "\nif x then " + far + "\nreturn t.a.b end end) return ok, (e:gsub('^.-[:(]3[^ ]* ', '3: '))",
					lua55 ? "false, 3: attempt to index a nil value (field 'a')" : "false, 3: attempt to index field 'a' (a nil value)" },
				new[] { "local ok, e = pcall(function() local t = {} " + each(m, "t.f{0} = {0}") + " return t.b.c end) return ok, (e:gsub('^.-[:(]1[^ ]* ', '1: '))",
					lua55 ? "false, 1: attempt to index a nil value (field 'b')" : "false, 1: attempt to index field 'b' (a nil value)" },
				new[] { "local ok, e = pcall(function() local t = {} " + each(m, "t.f{0} = {0}") + " return missing.c end) return ok, (e:gsub('^.-[:(]1[^ ]* ', '1: '))",
					lua55 ? "false, 1: attempt to index a nil value (global 'missing')" : "false, 1: attempt to index global 'missing' (a nil value)" },
			};

			if (lua55)
				cases.Add(new[] { "local x, log = 0, '' do local a <close> = setmetatable({}, { __close = function() log = log .. 'a' end }) for i = 1, 2 do local b <close> = setmetatable({}, { __close = function() log = log .. 'b' .. i end }) "
					+ far + "if i == 2 then break end end end return x, log", 2 * m + ", b1b2a" });

			AssertRuns(registers, "", cases);
		}

		// A function has as many registers as locals in all its blocks, and the temporaries. With more than 16,000 it stays stack code, the
		// only one that does. Lua refuses it.
		[TestCase(true)]
		[TestCase(false)]
		[EveryLuaVersion]
		public void RegisterVm_MoreRegistersThanAnInstructionCanName(bool registers)
		{
			Script script = new Script(CoreModules.Preset_Complete);
			script.Options.RegisterVm = registers;

			foreach (int n in new[] { 15900, 16001, 40000 })
			{
				DynValue locals = script.DoString("return function() local n = 0 " + Repeat("do local a = 1 n = n + a end ", n) + " return n end");
				Assert.AreEqual(n, script.Call(locals).Number);
				DynValue arguments = script.DoString("return function() return (select('#'" + Repeat(", 1", n) + ")) end");
				Assert.AreEqual(n, script.Call(arguments).Number);

				// Another function of the chunk has its register code all the same.
				DynValue both = script.LoadString("local function f(a) return a + 1 end local function g() " + Repeat("local a = 1 ", n) + " return f(a) end return g()");
				Assert.AreEqual(2, script.Call(both).Number);
				Assert.AreEqual(registers, IsRegisterCode(both));
			}

			// One register for all the tables on the way to the last name.
			DynValue table = script.DoString("a = {} a.a = a function a" + Repeat(".a", 40000) + ".f() return 7 end return a.f");
			Assert.AreEqual(7, script.Call(table).Number);
		}

		// Detaches at its n-th stop.
		private sealed class Leaver : IDebugger
		{
			public Script Script;
			public int Stops;

			public DebuggerCaps GetDebuggerCaps() { return DebuggerCaps.CanDebugSourceCode; }
			public void SetDebugService(DebugService debugService) { }
			public void SetSourceCode(SourceCode sourceCode) { }
			public void SetByteCode(string[] byteCode) { }
			public bool IsPauseRequested() { return false; }
			public bool SignalRuntimeException(ScriptRuntimeException ex) { return false; }
			public void SignalExecutionEnded() { }
			public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { }
			public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); }
			public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }

			public DebuggerAction GetAction(int ip, SourceRef sourceref)
			{
				if (--Stops <= 0)
				{
					Script.DetachDebugger();
					return new DebuggerAction { Action = DebuggerAction.ActionType.Run };
				}

				return new DebuggerAction { Action = DebuggerAction.ActionType.StepIn };
			}
		}

		[Test]
		public void RegisterVm_BothKindsOfCodeCallEachOther()
		{
			// even is stack code: its chunk is loaded with the option off. odd is register code. 200 calls deep, with something of each
			// frame still to do after its call: arguments, results, varargs and locals of both have to survive what happens at the bottom.
			const string evenSource = @"
				local odd
				local steps, up = 0, 0
				function link(f) odd = f end
				function counts() return steps, up end
				function even(n, bottom, ...)
					local a, b = n * 2, ...
					if n == 0 then return bottom(...) end
					local function add() up = up + a end
					local x, y, z = odd(n - 1, bottom, b, n, ...)
					steps = steps + 1 add()
					return x, (y or 0) + a, z, select('#', ...)
				end";
			const string src = @"
				local even, odd = even
				local steps, up = 0, 0
				function odd(n, bottom, ...)
					local a, b = n * 3, ...
					if n == 0 then return bottom(...) end
					local function add() up = up + a end
					local t = { even(n - 1, bottom, b, ...) }
					steps = steps + 1 add()
					if n % 7 == 0 then return (table.unpack(t)), t[2] + a, #t end
					return t[1], (t[2] or 0) + a, ...
				end
				link(odd)
				local function show(...)
					local o = {} for i = 1, math.min(select('#', ...), 12) do o[i] = tostring((select(i, ...))) end
					return select('#', ...) .. ':' .. table.concat(o, ',') .. ' steps ' .. steps .. ' up ' .. up .. ' of even ' .. table.concat({ counts() }, ' ')
				end
				function run(how, n)
					if how == 'plain' then return show(even(n, function(...) return ... end, 'p', nil, 'q')) end
					if how == 'error' then return show(pcall(even, n, function(...) error('bottom') end, 1)) end
					if how == 'type' then return show(pcall(even, n, function(...) return nil + 1 end, 1)) end
					if how == 'handler' then return show(xpcall(even, debug.traceback, n, function(...) error('bottom') end, 1)) end
					if how == 'caught' then
						return show(even(n, function(...) return select(2, pcall(even, n, function() error({}, 0) end)) and 5, 6 end, 1)) end
					if how == 'host' then return show(even(n, function(...) return host(function(x) return (even(20, function(y) return y end, x)) end, 9) end, 1)) end
					if how == 'yield' then
						local co = coroutine.create(even)
						local out = { show(coroutine.resume(co, n, function(...) local r = 0 for i = 1, 3 do r = r + coroutine.yield(i, r) end return r end, 1)) }
						for i = 1, 4 do out[#out + 1] = show(coroutine.resume(co, i * 10)) end
						return table.concat(out, ';') .. coroutine.status(co)
					end
					if how == 'yielderror' then
						local co = coroutine.wrap(function() return pcall(even, n, function(...) error(coroutine.yield('y'), 0) end, 1) end)
						return show(co()) .. show(co('late'))
					end
					if how == 'endless' then return show(even(n, function(...) while true do end end)) end
					if how == 'debug' then return show(even(n, function(...) debugit() local s = 0 for i = 1, 5 do s = s + i end return s, ... end, 1)) end
					if how == 'debugout' then return show(even(n, function(...) return even(5, function() debugit() return 1, 2 end) end, 1)) end
					if how == 'memory' then return show(pcall(even, n, function(...) local t = {} while true do t[#t + 1] = { ... } end end, 1)) end
				end";

			var runs = new List<string[]>();

			foreach (string how in new[] { "plain", "error", "type", "handler", "caught", "host", "yield", "yielderror", "endless", "memory" })
				foreach (int depth in new[] { 1, 2, 199, 200 })
					runs.Add(new[] { how, depth.ToString(), "0" });

			foreach (string how in new[] { "debug", "debugout" })
				foreach (int stops in new[] { 1, 2, 5, 9, 14, 30, 200, 100000 })
					runs.Add(new[] { how, "200", stops.ToString() });

			foreach (string[] run in runs)
			{
				string[] results = new string[4];

				// Engine off and on, then both with a yield every few instructions. Each Resume by the host counts anew, so
				// no limit ends the endless loop there.
				for (int k = 0; k < (run[0] == "endless" ? 2 : 4); k++)
				{
					Script s = new Script(CoreModules.Preset_Complete);
					s.Options.RegisterVm = k % 2 == 1;
					s.Options.UseLuaErrorLocations = true;
					bool stop = run[0] == "endless";
					s.Options.InterruptHandler = n => stop && n > 100000;
					s.Globals["host"] = (Func<Closure, double, DynValue>)((f, x) => f.Call(x));
					s.Globals["debugit"] = (Action)(() => s.AttachDebugger(new Leaver { Script = s, Stops = int.Parse(run[2]) }));
					bool registers = s.Options.RegisterVm;
					s.Options.RegisterVm = false;
					s.DoString(evenSource);
					s.Options.RegisterVm = registers;
					s.DoString(src);

					if (run[0] == "memory")
						s.MemoryLimit = s.MeasureMemory() + 2000000;

					for (int twice = 0; twice < 2; twice++)
					{
						try
						{
							if (k < 2)
								results[k] += s.Call(s.Globals["run"], run[0], int.Parse(run[1])).String + "\n";
							else
							{
								Coroutine co = s.CreateCoroutine(s.Globals.Get("run")).Coroutine;
								co.AutoYieldCounter = 7;
								DynValue result = co.Resume(DynValue.NewString(run[0]), DynValue.NewNumber(int.Parse(run[1])));

								while (co.State == CoroutineState.ForceSuspended)
									result = co.Resume();

								results[k] += result.String + "\n";
							}
						}
						catch (Exception ex) when (ex is ScriptInterruptedException || ex is ScriptRuntimeException)
						{
							results[k] += ex.GetType().Name + "\n";
						}

						// Nothing is left behind.
						stop = false;
						results[k] += s.DoString("return 1 + 1").Number + "\n";
						stop = run[0] == "endless";
					}
				}

				string name = string.Join(" ", run);
				Assert.AreEqual(results[0], results[1], name);
				Assert.AreEqual(results[2], results[3], name + " with yields");
			}
		}

		// An object whose members call Lua, deep enough for a larger stack.
		public class DeepCaller
		{
			internal Closure Bigger;
			public Closure F;
			public int Plain = 5;
			public string Text = "text";
			public double Value { get { return Bigger.Call(F).Number; } set { Bigger.Call(F); } }
			public double Run(int x) { return Bigger.Call(F).Number + x; }
			public double this[int x] { get { return Bigger.Call(F).Number * x; } }
		}

		[Test]
		public void RegisterVm_TheStackCanGrowInEveryInstruction()
		{
			// Each of these runs in a coroutine, whose stack is small, with 0 to 140 more arguments, so that every slot is once
			// the last one before the stack moves to a larger array. big() needs a larger one in any case, and calls change,
			// which writes to a local of the function that is in the middle of the instruction.
			string[] bodies = {
				"a = big(change)", "a, b = big(change)", "a = { big(change) }", "a = { n = big(change), 2 }", "a = (big(change))", "a = { many() } b = #a", "a, b = many()", "a = select('#', many())",
				"a = none(many()) b = 3", "a = { ... } b = #a", "a = select('#', ..., 1)", "a = tab.key", "a = tab[z]", "a = tab[7]", "tab.key = z", "tab[z] = x", "tab[7] = z", "a = tab:method(z)", "a, tab.key = z, x",
				"a = tab + 1", "a = 1 + tab", "a = z - tab", "a = tab * tab", "a = tab / 2", "a = tab % z", "a = tab ^ 2", "a = tab .. 'x'", "a = 'x' .. tab", "a = -tab", "a = #tab", "a = tab < other", "a = tab <= other",
				"a = tab == other", "if tab < other then a = 1 end", "if tab == other then a = 2 end", "a = tab(z)", "a = tostring(tab)", "a = pcall(big, change)", "a = pcall(function() big(change) error('e') end)",
				"a = xpcall(error, function() big(change) return 4 end)", "a = host(function() return (big(change)) end)", "a = host2(change)", "local t = { 3, 1, 2 } table.sort(t, function(p, q) big(change) return p < q end) a = t[1]",
				"a = (('abc'):gsub('b', function(s) big(change) return s end))", "for k in function(s, c) big(change) return not c and 1 or nil end do a = k end", "for k, v in pairs(proxy) do a = k b = v end",
				"for i = 1, (big(change)) - 5 do a = i end", "for k, v in next, { 7, 8 } do a = k z = z + v end", "a = coroutine.wrap(function() big(change) coroutine.yield(4) end)()", "coroutine.yield(big(change)) a = 1",
				"a = function() return x + z end a = a()", "do local c = 3 b = function() return c end end a = b() b = nil", "a = load('return ...')(big(change))", "local p <close> = setmetatable({}, { __close = function() big(change) end }) a = 6",
				"do local p <close> = setmetatable({}, { __close = function() big(change) end }) end a = 6", "do global gg = z z = z + 1 x = x + 5 gg = nil end", "do global gg = big(change) x = x + 5 gg = nil end",
				"a = tab // 2", "a = tab & 1", "a = 1 << tab", "a = ~tab", "a = 7 // z", "a = 3 & z", "a = named(change, 1, 2, 3)",
				// C# between: one result, no result, a member whose getter or setter calls Lua, a method, an index, surplus arguments
				"a = call(change)", "call(change)", "a = call(change) + call(change)", "hold = change a = obj.Value", "hold = change a = obj.Value + obj.Value", "hold = change obj.Value = 3",
				"hold = change a = obj:Run(1)", "hold = change a = obj[2]", "a = obj.Plain", "a = obj.Plain b = obj.Text", "a = call(change, 1, 2, 3, 4, 5, 6, 7, 8, 9)", "a = short(1, 2, 3, 4, 5, 6, 7, 8, 9) big(change)",
				"hold = change a = 1 + obj.Value",
				// an iterator that is no function, and a return of more values than the stack takes one by one
				"for k in setmetatable({}, { __call = function(_, s, c) return not c and z or nil end }) do a = k end", "a = { hundreds() } b = #a",
			};

			var source = new StringBuilder(@"
				local steps
				local function deep(n) local a, b, c, d, e, f = 1, 2, 3, 4, 5, 6 if n == 0 then return 0 end return deep(n - 1) + a end
				local function big(change) deep(40) change() return 6, 7, 8 end
				local function many() local t = {} for i = 1, 90 do t[i] = i end return table.unpack(t) end
				local function hundreds() local t = {} for i = 1, 300 do t[i] = i end return table.unpack(t) end
				local function none() end
				local function short(p) return p end
				local function named(change, ...rest) big(change) return rest.n, ... end
				local r = {}
			");

			for (int k = 0; k < bodies.Length; k++)
			{
				source.Append("r[" + (k + 1) + @"] = function(...)
					local x, z, a, b = 1, 5
					local function change() x = x + 10 z = z + 100 end
					local function meta() big(change) return 9 end
					local mt = { __index = function(_, key) if key == 'method' then return meta end return meta() end, __newindex = meta, __call = meta, __concat = meta, __tostring = function() meta() return 'text' end }
					for _, name in ipairs({ 'add', 'sub', 'mul', 'div', 'mod', 'pow', 'unm', 'len', 'lt', 'le', 'eq', 'idiv', 'band', 'shl', 'bnot' }) do mt['__' .. name] = meta end
					local tab, other = setmetatable({}, mt), setmetatable({}, mt)
					local proxy = setmetatable({}, { __pairs = function() return function(_, c) big(change) if not c then return 1, 2 end end end })
					" + bodies[k] + @"
					x = x + 1 z = z + x
					local again = (function() return x * 1000 + z end)()
					if type(a) == 'table' then a = #a end
					return x, z, a, b, again
				end
				");
			}

			source.Append(@"return function(k, extra)
				local args = {} for i = 1, extra do args[i] = i end
				local co = coroutine.create(function(...) return r[k](...) end)
				local out = { coroutine.resume(co, table.unpack(args)) }
				if coroutine.status(co) ~= 'dead' then out = { coroutine.resume(co) } end
				for i = 1, 6 do out[i] = tostring(out[i]) end
				return table.concat(out, ' ', 1, 6)
			end");

			var functions = new Closure[2];

			for (int k = 0; k < 2; k++)
			{
				Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				s.Options.RegisterVm = k == 1;
				UserData.RegisterType<DeepCaller>();
				s.Globals["host"] = (Func<Closure, DynValue>)(f => f.Call());
				s.Globals["call"] = DynValue.NewCallback((c, args) => { s.Call(s.Globals["bigger"], args[0]); return DynValue.NewNumber(args.Count); });
				s.DoString("function bigger(change) local function deep(n) local a, b, c, d = 1, 2, 3, 4 if n == 0 then return 0 end return deep(n - 1) + a end deep(90) change() return 4 end");
				// hold is set without a push, so that the member is the first to need a slot.
				s.Globals["obj"] = new DeepCaller() { Bigger = (Closure)s.Globals["bigger"], F = s.DoString("return function() hold() end").Function };
				s.Globals["host2"] = DynValue.NewCallback((c, args) => { c.Call(args[0]); return DynValue.NewNumber(3); });
				functions[k] = s.DoString(source.ToString()).Function;
			}

			for (int k = 0; k < bodies.Length; k++)
			{
				for (int extra = 0; extra <= 140; extra++)
				{
					string expected = functions[0].Call(k + 1, extra).String;
					StringAssert.StartsWith("true ", expected, bodies[k]);
					Assert.AreEqual(expected, functions[1].Call(k + 1, extra).String, bodies[k] + " with " + extra);
				}
			}

			Assert.AreEqual("true 12 117 6 nil 12117", functions[1].Call(1, 0).String);
		}

		[Test]
		public void RegisterVm_ClosesOnTheLineOfTheStackCode()
		{
			// A __close and its errors see where the block, the iteration, the function or the jump ended.
			string[] results = new string[2];

			for (int k = 0; k < 2; k++)
			{
				var text = new System.Text.StringBuilder();
				Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				s.Options.RegisterVm = k == 1;
				s.Options.DebugPrint = line => text.AppendLine(line);
				s.DoString(@"
					local function C(n) return setmetatable({}, { __close = function(_, e)
					  print('close ' .. n, e, debug.traceback('', 1), debug.getinfo(2, 'l').currentline)
					  print(pcall(error, 'x', 2)) end }) end
					local function bad() return setmetatable({}, { __close = function() error('b', 2) end }) end
					local function T(f, ...) print(pcall(f, ...)) print(xpcall(f, debug.traceback, ...)) end
					T(function()
					  local a <close> = C(1)
					  local x = 1

					end)
					T(function()
					  do
					    local a <close> = C(2)
					    local b <close> = C(3)
					  end
					  for i = 1, 2 do
					    local a <close> = C(4)
					    if i == 2 then
					      break
					    end
					  end
					  while true do
					    local a <close> = C(5)
					    goto done
					  end
					  ::done::
					  return 1,
					    2
					end)
					T(function() local a <close> = C(6)
					  return
					    #'abc'
					end)
					T(function() local a <close> = bad()
					  local y = 2
					end)
					T(function() local a <close> = bad()
					  return 1,
					   3
					end)
					T(function()
					  for k, v in next, { 1 }, nil, C(7) do
					    if k then break end
					  end
					  for k, v in next, { 1 }, nil, C(8) do
					    local z = 1
					  end
					  for k, v in next, { 1 }, nil, bad() do
					    local z = 1
					  end
					end)
					T(function()
					  repeat
					    local a <close> = bad()
					    local q = 1
					  until q
					end)
					T(function() local a <close> = C(9)
					  local b <close> = bad()
					  error('main')
					end)
					T(function() local a <close> = C(10) return 1 end)
					T(function() for i = 1, 2 do local a <close> = bad()
					  if i then goto continue end
					  print(i)
					  ::continue:: end
					end)");
				results[k] = text.ToString();
			}

			Assert.AreEqual(results[0], results[1]);
			StringAssert.Contains("close 4", results[0]);
		}

		[Test]
		public void RegisterVm_CompilesLua55()
		{
			// Integers, the operators, both kinds of loops, <close>, goto out of a block that closes, and global.
			var register = typeof(Closure).GetField("Register", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
			string[] results = new string[2];

			for (int k = 0; k < 2; k++)
			{
				Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				s.Options.RegisterVm = k == 1;
				DynValue f = s.DoString(@"return function(...)
					local out, t = {}, {}
					local function P(...) for i = 1, select('#', ...) do out[#out + 1] = tostring((select(i, ...))) end end
					local function C(n) return setmetatable({}, { __close = function(_, e) P('close ' .. n, e) end }) end
					for i = 1, 3 do t[i] = i * 2 end for i = 3, 1, -1 do P(t[i]) end for i = 1, 2.5 do P(i) end for i = 1.0, 2 do P(i) end for i = 1, 0 do P('no') end
					P(#t, 7 // 2, -7 // 2, 7 % -3, 7 / 2, 2 ^ 2, 1 == 1.0, 1 < 1.5, 3 | 4, 3 & 6, 3 ~ 1, ~5, 1 << 3, 256 >> 4, 7.0 // 2, '10' + 1, 1.0 .. '')
					P(math.maxinteger + 1 == math.mininteger, 3 % math.huge, t[1.0])
					P(pcall(function() return 1 // 0 end)) P(pcall(function() return 1.5 | 1 end)) P(pcall(function() for i = 1, 2, 0 do end end))
					do local a <close> = C(1) local b <close> = C(2) P('in') end
					local function r(x) local a <close> = C(3) if x then return 'r', x end for i = 1, 2 do local b <close> = C(i) if i == 2 then break end end return select('#', 1, 2) end
					P(r(1)) P(r()) P(pcall(function() local a <close> = C('e') error('boom', 0) end))
					for k, v in next, { 10 }, nil, C('for') do P(k, v) end
					repeat local q <close> = C('repeat') until true
					while true do local w <close> = C('while') goto done end ::done::
					do global <const> * global x, y = 1, 2 P(x, y) end
					local function named(a, ...t)
						local b, c, d = ... P(a, t.n, #t, b, c, d) P(...) P((...)) t[1] = 'new' t.n = 2 P(..., select('#', ...)) local u = { ... } P(#u, u[1])
						local function inner() return t[1] end t[1] = inner() .. '!' t.n = t[3] and 1 or t.n return ...
					end
					P(named('a', 'b', nil, 'c')) P(named()) P(select('#', named(1, 2))) P(pcall(function(...t) t.n = 'x' return ... end, 1)) P((named(1, 2)))
					for i, v in ipairs({ 'a' }) do P(i, v) end for k, v in pairs({ [2^53] = 1 }) do P(k, v) end
					return table.concat(out, ' '), ...
				end");
				Assert.AreEqual(k == 1, register.GetValue(f.Function) != null);
				results[k] = s.Call(f).String;
			}

			Assert.AreEqual(results[0], results[1]);
			StringAssert.StartsWith("6 4 2 1 2 1.0 2.0 3 3 -4 -2 3.5 4.0 true true 7 2 2 -6 8 16 3.0 11 1.0 true 3.0 2 false ", results[1]);
		}

		[Test]
		public void RegisterVm_CompilesEveryConstruct()
		{
			Script s = new Script();
			s.Options.RegisterVm = true;
			var register = typeof(Closure).GetField("Register", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
			DynValue f = s.DoString(@"return function(a, ...)
				local t = { 1, x = 2, ... }
				for k, v in pairs(t) do if k and v or a then goto done end ::done:: end
				repeat local z = function() return a, t end until true
				local x, y = t:m(1), #t .. 'x'
				return select('#', ...), a
			end");
			Assert.IsNotNull(register.GetValue(f.Function));
		}

		[Test]
		public void RegisterVm_KeepsNoObjectAfterTheCall()
		{
			// Registers keep what they held until the call from C# ends, also when C# called back in between.
			Script s = new Script();
			s.Options.RegisterVm = true;
			s.DoString("function make(n) local t = { n } if n > 0 then return make(n - 1), { t } end return t end\nfunction run() local a, b = {}, { make(50) } table.sort({ 3, 1, 2 }, function(x, y) local z = { x } return x < y end) local c = { a, b } return 1 end");
			s.Call(s.Globals["run"]);

			// Calls from C# inside a call from C#, which end with no, one and several values, an error and a tail call,
			// with objects in the registers of the caller before and after them.
			s.Globals["typed"] = DynValue.NewCallback((c, a) => { a[0].Function.Call<double, DynValue>(1); return DynValue.Nil; });
			s.Globals["called"] = DynValue.NewCallback((c, a) => c.GetScript().Call(a[0], 1, "x"));
			s.DoString(@"function back()
				local before = { make(3) }
				for _, call in ipairs{ typed, called } do
					call(function() end) call(function(x) return { x } end) call(function(x) local a, b = {}, { x } return a, b, make(9) end)
					call(function(x, ...) local t = { ... } return ... end) call(function(x) return make(x) end)
					pcall(call, function(x) local t = { x } error(t) end) pcall(call, function(x) local t = { x } typed(function() return t.x.y end) end)
					call(function(x) call(function() local t = { x } return t end) local t, u = { x }, make(20) return t end)
				end
				local after = { make(30), {}, {}, {} }
				return #before + #after
			end");

			for (int k = 0; k < 3; k++)
				Assert.AreEqual(6, s.Call(s.Globals["back"]).Number);

			// A call that fails after the call from C#, with objects in the registers of a block that has ended.
			foreach (string name in new[] { "typed", "called" })
			{
				DynValue fails = s.DoString("return function() do local a, b, c, d, e, f, g, h, i, j, k, l = {}, {}, {}, {}, {}, {}, {}, {}, {}, {}, {}, {} end " + name + "(function(x) return x end) error('x') end");
				Assert.Throws<ScriptRuntimeException>(() => s.Call(fails));
				AssertNoObjects(s);
			}

			AssertNoObjects(s);
		}

		const string DumpedProgram = @"
			local up = 10
			local function sum(...) local s = 0 for _, v in ipairs({ ... }) do s = s + v end return s, select('#', ...) end
			local Point = {} Point.__index = Point
			function Point.new(x, y) return setmetatable({ x = x, y = y, name = 'p' .. x }, Point) end
			function Point:add(o) return Point.new(self.x + o.x, self.y + o.y) end
			local function stack(t, f) t[f()], t.z = 1, 2 return t.a end -- stays stack code
			local out = {}
			for i = 1, 3 do up = up + i out[#out + 1] = function() return up * i end end
			for k, v in pairs({ q = true, [1] = false }) do out[#out + 1] = tostring(k) .. tostring(v) end
			local p = Point.new(1, 2):add(Point.new(3, 4))
			out[1], out[2], out[3] = out[1](), out[2](), out[3]()
			local ok, message = pcall(function()
				local nothing
				return nothing.field.x
			end)
			return table.concat(out, ' '), p.name, p.x + p.y, stack({}, function() return 'a' end), message, sum(1, 2, 3.5, -4)";

		// A host can measure the memory from its interrupt handler, between any two instructions. The measurement forgets
		// the locals that are not in use (ForgetDeadRegisters): none that has a value the code still reads.
		static string WithMeasurements(string code)
		{
			Script s = new Script(CoreModules.Preset_Default, LuaVersion.Lua52);
			s.Options.RegisterVm = true;
			s.Options.InterruptHandler = executed => { s.MeasureMemory(); return false; };
			return s.DoString(code).ToString();
		}

		[Test]
		public void RegisterVm_AMeasurementKeepsTheVariablesOfAGenericFor()
		{
			// Any iterator but next: its call writes the variables, and the test of the first one follows.
			Assert.AreEqual("1200000", WithMeasurements(@"
				local function iter(t, i) i = i + 1 if t[i] then return i, t[i] end end
				local n = 0
				for r = 1, 200000 do
					for i, v in iter, { 1, 2, 3 }, 0 do n = n + v end
				end
				return n"));
		}

		[Test]
		public void RegisterVm_AMeasurementKeepsAValueThatTwoWaysWrite()
		{
			// 'a and b or c' writes its value in two places and jumps past one of them.
			Assert.AreEqual("0", WithMeasurements(@"
				local missing = 0
				local wait = 0
				for r = 1, 400000 do
					if r % 7 == 0 then wait = wait + 1 end -- the handler runs at another instruction each time
					local x = r % 3 == 0 and 'a' or 'b'
					if x == nil then missing = missing + 1 end
				end
				return missing"));
		}

		static void WithRegisterCodeOfDumps(Action test)
		{
			test();
		}

		static byte[] DumpOf(bool registers, string code, bool locations = true, LuaVersion version = LuaVersion.Lua55)
		{
			Script s = new Script(CoreModules.Preset_Default, version);
			s.Options.RegisterVm = registers;
			var stream = new System.IO.MemoryStream();
			s.Dump(s.LoadString(code, null, "program"), stream, locations);
			return stream.ToArray();
		}

		[Test]
		public void RegisterVm_OnlyAScriptWithRegisterCodeReadsItInADump()
		{
			byte[] dump = DumpOf(true, DumpedProgram);
			byte[] plain = DumpOf(false, DumpedProgram);
			Assert.Greater(dump.Length, plain.Length);
			Assert.AreEqual(plain[11] | 8, dump[11]);

			Func<bool, string> run = registers =>
			{
				Script s = new Script(CoreModules.Preset_Default, LuaVersion.Lua55);
				s.Options.RegisterVm = registers;
				return s.LoadStream(new System.IO.MemoryStream(dump), null, "program").Function.Call().ToString();
			};

			string expected = run(true);
			Assert.AreEqual(expected, run(false));

			// Without the option the block is not even read: with any bytes in it the dump runs the same, as stack code.
			// With it every byte is read and checked (DumpCheck_Registers.cs), and such a dump is refused.
			for (int at = plain.Length + 3; at < dump.Length; at++)
				dump[at] = 0xEE;

			Assert.AreEqual(expected, run(false));
			StringAssert.Contains("bad binary format", Assert.Throws<SyntaxErrorException>(() => run(true)).Message);
		}

		[Test]
		public void RegisterVm_ADumpHoldsTheRegisterCode()
		{
			WithRegisterCodeOfDumps(() =>
			{
				var register = typeof(Closure).GetField("Register", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

				foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
				foreach (bool locations in new[] { true, false })
				{
					string expected = null;

					// written with it and without, read with it and without
					for (int k = 0; k < 4; k++)
					{
						Script s = new Script(CoreModules.Preset_Default, version);
						s.Options.RegisterVm = (k & 1) != 0;
						byte[] dump = DumpOf(k >= 2, DumpedProgram, locations, version);
						var stream = new System.IO.MemoryStream(dump);
						DynValue f = s.LoadStream(stream, null, "program");
						Assert.AreEqual(dump.Length, stream.Position, "all is read");
						string result = f.Function.Call().ToString();
						Assert.AreEqual(expected ?? result, result, k.ToString());
						expected = result;
						Assert.AreEqual(k == 3, register.GetValue(f.Function) != null, k.ToString());

						// and once more from there
						stream = new System.IO.MemoryStream();
						s.Dump(f, stream, locations);
						Assert.AreEqual(k == 3 ? dump.Length : DumpOf(false, DumpedProgram, locations, version).Length, stream.Length, k.ToString());
					}

					StringAssert.StartsWith("\"16 32 48 ", expected);
					StringAssert.Contains("program:(" + (locations ? "15,4-26" : "0,0") + "): attempt to index " + (version == LuaVersion.Lua52 ? "local 'nothing' (a nil value)" : "a nil value (local 'nothing')"), expected);
				}
			});
		}

		// Everything that the Script holds as register code, without the caches. Addresses of stack code count from the first one of
		// the function: the code of a dump starts one instruction earlier.
		static string RegisterCodeOf(DynValue function)
		{
			const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
			object chunk = typeof(Closure).GetField("Chunk", any).GetValue(function.Function);
			var text = new System.Text.StringBuilder();
			int first = 0;
			Write(chunk.GetType().GetField("Registers", any).GetValue(chunk));
			return text.ToString();

			void Write(object o)
			{
				// An upvalue of a function inside (RFunction.Upvalues) is the symbol of the stack code: what a closure reads of it,
				// its kind, index and name. A dump does not keep the rest (i_Captured), with or without register code.
				if (o == null || o is string || o is SymbolRef || o.GetType().IsPrimitive || o.GetType().IsEnum)
				{
					text.Append(o is double d ? BitConverter.DoubleToInt64Bits(d).ToString() : o ?? "nil").Append(' ');
				}
				else if (o is Array list)
				{
					text.Append(list.Length).Append('\n');

					foreach (object element in list)
						Write(element);
				}
				else
				{
					foreach (var field in o.GetType().GetFields(any))
					{
						object value = field.GetValue(o);
						text.Append(field.Name).Append('=');

						// A chunk numbers its positions as they come: what they are has to be the same.
						if (o.GetType().Name == "RegisterProto" && (field.Name == "Name" || field.Name == "NameSource"))
						{
							// A function without a name is called after its position: source keeps the position, a dump the text.
							value = field.Name == "Name" ? chunk.GetType().GetMethod("NameOf", any, null, new[] { o.GetType() }, null).Invoke(chunk, new[] { o }) : "in Name";
						}
						else if (field.Name == "Sources" || field.Name == "FirstSource" || field.Name == "LastSource")
						{
							// Also the positions of 'function' and 'end'.
							var sourceAt = chunk.GetType().GetMethod("SourceAt", any);
							Converter<int, string> position = k => k >= 0 && sourceAt.Invoke(chunk, new object[] { k }) is SourceRef at
								? at.FromLine + ":" + at.FromChar + "-" + at.ToLine + ":" + at.ToChar + (at.IsStepStop ? "s" : "") : "none";
							value = value is int one ? (object)position(one) : Array.ConvertAll((int[])value, position);
						}
						else if (field.Name == "Stack")
						{
							first = ((int[])value)[0];
							value = Array.ConvertAll((int[])value, address => address - first);
						}
						else if (field.Name == "Address")
						{
							value = (int)value - first;
						}
						else if (field.Name == "FromAddress" || (field.Name == "ToAddress" && (int)value != 0))
						{
							// Of the statement that declares a local and of the last one of its scope: a dump does not hold
							// them, a load takes them from the statements. None before the first statement.
							value = (int)value < 0 ? -1 : (int)value - first;
						}

						Write(field.Name == "Caches" ? ((Array)value).Length : value);
					}
				}
			}
		}

		// Each instruction has the operands that the dump writes for it, and what is too large for its byte comes back as it was.
		[Test]
		public void RegisterVm_ADumpChangesNoInstruction()
		{
			WithRegisterCodeOfDumps(() =>
			{
				var many = new System.Text.StringBuilder("local t = {} ");

				for (int k = 0; k < 150; k++)
					many.Append("local v").Append(k).Append(" = t[").Append(k * 1000 - 40000).Append("] ");

				many.Append("for i = v1, v149 do if v3 then v140 = v130 .. v20 v149(v148, v147) else v146 = v2 + 70000 end ");

				for (int k = 0; k < 150; k++)
					many.Append("t.f").Append(k).Append(" = v").Append(k).Append(' ');

				many.Append("end return -0.0, 1.5, 2^40, 5000000000, 'x', nil, true, false, v149");
				var programs = new List<string>() { DumpedProgram, many.ToString() };

				if (System.IO.Directory.Exists("TestMore"))
				{
					foreach (string file in System.IO.Directory.GetFiles("TestMore", "*.t", System.IO.SearchOption.AllDirectories))
						programs.Add(System.IO.File.ReadAllText(file));
				}

				// The corpus of the hosts too, where the tests run in a checkout: its scripts, and each source of a case.
				int few = programs.Count;
				string fixtures = FixturesFolder();

				if (fixtures != null)
				{
					foreach (string file in System.IO.Directory.GetFiles(System.IO.Path.Combine(fixtures, "scripts"), "*.lua", System.IO.SearchOption.AllDirectories))
						programs.Add(System.IO.File.ReadAllText(file));

					foreach (string file in System.IO.Directory.GetFiles(fixtures, "*.suite.json"))
						SourcesOf(MoonSharp.Interpreter.Serialization.Json.JsonTableConverter.ParseString(System.IO.File.ReadAllText(file)), programs);

					Assert.Greater(programs.Count, few + 300);
				}

				int count = 0;

				foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
					foreach (LuauFeatures luau in new[] { LuauFeatures.None, LuauFeatures.All })
					foreach (string program in programs)
					{
						Script source = new Script(CoreModules.Preset_Default, version), loaded = new Script(CoreModules.Preset_Default, version);
						source.Options.RegisterVm = loaded.Options.RegisterVm = true;
						source.Options.LuauFeatures = loaded.Options.LuauFeatures = luau;
						var stream = new System.IO.MemoryStream();

						DynValue function;

						try
						{
							function = source.LoadString(program, null, "program");
							source.Dump(function, stream);
						}
						catch (SyntaxErrorException)
						{
							continue; // of the other version
						}

						stream.Position = 0;
						string expected = RegisterCodeOf(function);
						Assert.Greater(expected.Length, 100, program);
						Assert.AreEqual(expected, RegisterCodeOf(loaded.LoadStream(stream, null, "program")), program);
						count++;
					}

				Assert.Greater(count, programs.Count);
			});
		}

		static string FixturesFolder()
		{
			for (var folder = new System.IO.DirectoryInfo(System.IO.Directory.GetCurrentDirectory()); folder != null; folder = folder.Parent)
			{
				string fixtures = System.IO.Path.Combine(folder.FullName, "src", "Hosting", "fixtures");

				if (System.IO.Directory.Exists(System.IO.Path.Combine(fixtures, "scripts")))
					return fixtures;
			}

			return null;
		}

		static void SourcesOf(DynValue json, List<string> sources)
		{
			if (json.Type != DataType.Table)
				return;

			foreach (TablePair pair in json.Table.Pairs)
			{
				if (pair.Key.Type == DataType.String && pair.Key.String == "source" && pair.Value.Type == DataType.String)
					sources.Add(pair.Value.String);
				else
					SourcesOf(pair.Value, sources);
			}
		}

		[Test]
		public void RegisterVm_ADamagedDumpLeavesTheScriptUsable()
		{
			WithRegisterCodeOfDumps(() =>
			{
				byte[] dump = DumpOf(true, DumpedProgram, false);
				int from = DumpOf(false, DumpedProgram, false).Length - 16;
				Script s = null;
				int ran = 0;

				for (int at = from; at < dump.Length; at++)
				{
					if (s == null || at % 32 == 0) // what loads stays loaded
					{
						s = new Script(CoreModules.Preset_Default, LuaVersion.Lua55);
						s.Options.RegisterVm = true;
						s.MemoryLimit = 1 << 24;
					}

					foreach (byte change in new byte[] { 1, 0x7F, 0x80, 0xFF })
					{
						byte[] damaged = (byte[])dump.Clone();
						damaged[at] ^= change;
						DynValue f;

						try
						{
							f = s.LoadStream(new System.IO.MemoryStream(damaged));
						}
						catch (InterpreterException)
						{
							continue;
						}

						s.Options.InterruptHandler = n => n > 50000;

						try
						{
							f.Function.Call();
							ran++;
						}
						catch (Exception)
						{
							// Not verified: it can fail in any way.
						}

						s.Options.InterruptHandler = null;
						Assert.AreEqual(55, s.DoString("local s = 0 for _, v in ipairs({ 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 }) do s = s + v end return s").Number, at + " " + change);
					}
				}

				Assert.Greater(ran, 100);
			});
		}

		// A checkpoint in a small function clears what is above it, and forgot that the registers of its caller reach further: what the
		// caller put there afterwards stayed when it had returned.
		[Test]
		public void RegisterVm_LetsGoOfTheRegistersOfTheCallerToo()
		{
			Script s = new Script();
			s.Options.RegisterVm = true;
			s.DoString("function small() for i = 1, 30000 do end end function big() local a = 1 do local p, q, r, s, t, u, v small() p, q, r, s, t, u, v = {}, {}, {}, {}, {}, {}, {} end return a end function run() return big() + 1 end");
			Assert.AreEqual(2, s.Call(s.Globals["run"]).Number);
			AssertNoObjects(s);
		}

		// The same for a caller with more registers than all the calls between it and the checkpoint together. The place where they end was
		// looked for in the last 64 calls: at a depth of 66 the script kept 64 tables, which no measurement counted.
		[Test]
		public void RegisterVm_LetsGoOfTheRegistersOfACallerFarAway()
		{
			string tables = string.Join(", ", System.Linq.Enumerable.Repeat("{}", 100));

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			foreach (int depth in new[] { 1, 30, 62, 64, 66, 70, 90, 97, 100, 150, 1000 })
			{
				Script s = new Script(CoreModules.Preset_Complete, version);
				s.Options.RegisterVm = true;
				int above = -1;
				s.Globals["measured"] = (Action)(() =>
				{
					s.MeasureMemory();
					above = ObjectsInSlots(s).FindAll(o => o is Table t && t.Length == 0 && t.MetaTable == null && t != s.Globals).Count;
				});

				Assert.AreEqual(1, s.DoString(@"
					local sort = table.sort
					local function r(n) if n > 0 then r(n - 1) else sort({ 2, 1 }, function(a, b) return a < b end) end end
					local function f() end
					local function big() r(" + depth + ") f({}, " + tables + ", f({}, " + tables + @")) end
					big()
					measured()
					return 1").Number);
				Assert.AreEqual(0, above, version + ", after a measurement, at a depth of " + depth);
				AssertNoObjects(s);
			}
		}

		// The same when each function has code of its own load, and the load with the large frame came first: no frame of the
		// Script may be larger than what the search takes for the largest. The code of a dump counts too.
		[TestCase(false, false)]
		[TestCase(true, false)]
		[TestCase(false, true)]
		[TestCase(true, true)]
		public void RegisterVm_LetsGoOfTheRegistersOfACallerInAnotherChunk(bool lua55, bool fromDump)
		{
			string tables = string.Join(", ", System.Linq.Enumerable.Repeat("{}", 100));

			foreach (int depth in new[] { 1, 30, 62, 64, 66, 70, 90, 97, 100, 150, 1000 })
			{
				Script s = new Script(CoreModules.Preset_Complete, lua55 ? LuaVersion.Lua55 : LuaVersion.Lua52);
				s.Options.RegisterVm = true;
				int above = -1;
				s.Globals["measured"] = (Action)(() =>
				{
					s.MeasureMemory();
					above = ObjectsInSlots(s).FindAll(o => o is Table t && t.Length == 0 && t.MetaTable == null && t != s.Globals).Count;
				});

				string big = "local function f() end function big(n) even(n) f({}, " + tables + ", f({}, " + tables + ")) end";

				if (fromDump)
				{
					Script compiler = new Script(CoreModules.None, lua55 ? LuaVersion.Lua55 : LuaVersion.Lua52);
					compiler.Options.RegisterVm = true;
					var dump = new System.IO.MemoryStream();
					compiler.Dump(compiler.LoadString(big), dump);
					dump.Position = 0;
					s.Call(s.LoadStream(dump));
				}
				else
					s.DoString(big);

				s.DoString("function even(n) if n > 0 then odd(n - 1) else finish() end end");
				s.DoString("function odd(n) if n > 0 then even(n - 1) else finish() end end");
				s.DoString("local sort = table.sort function finish() sort({ 2, 1 }, function(a, b) return a < b end) end");
				s.DoString("big(" + depth + ") measured()");
				Assert.AreEqual(0, above, "after a measurement, at a depth of " + depth);
				AssertNoObjects(s);
			}
		}

		// A handler in a handler of a stack overflow got more values, and the frames of the first one. Register code has more room for
		// values and meets the limit of frames: the inner handler had none left and the message was "error in error handling".
		[Test]
		public void RegisterVm_AHandlerInAHandlerOfAStackOverflow()
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			foreach (bool registers in new[] { false, true })
			{
				Script s = new Script(CoreModules.Preset_Complete, version);
				s.Options.RegisterVm = registers;
				Assert.AreEqual("bottom bottom bottom", s.DoString(@"
					local function inf(n) return 1 + inf(n) end
					local function deep(k)
						if k == 0 then return 'bottom' end
						return (select(2, xpcall(inf, function() return deep(k - 1) end, 1)))
					end
					return deep(1) .. ' ' .. deep(2) .. ' ' .. deep(5)").String);
			}
		}

		[Test]
		public void RegisterVm_LetsGoOfObjectsWhileTheCallRuns()
		{
			// Calls that have returned leave objects in registers until those are used again, or until the script has run
			// 10,000 instructions more or a coroutine yields.
			foreach (string wait in new[] { "for i = 1, 30000 do end", "coroutine.wrap(function() d(5) coroutine.yield() end)()" })
			{
				Script s = new Script();
				s.Options.RegisterVm = true;
				var seen = new System.Collections.Generic.List<Table>();
				s.Globals["track"] = DynValue.NewCallback((c, a) => { seen.Add(a[0].Table); return DynValue.Nil; });
				// not what the collector says: Mono's keeps what it finds on the native stack
				s.Globals["alive"] = (Func<int>)(() => ObjectsInSlots(s).FindAll(o => o is Table && seen.Contains((Table)o)).Count);

				if (wait.StartsWith("for"))
					s.DoString("function d(n) local t = {} track(t) if n > 0 then d(n - 1) end end function run() d(40) " + wait + " return alive() end");
				else
					s.DoString("function d(n) local t = {} track(t) if n > 0 then d(n - 1) end end function run() C = " + wait.Substring(0, wait.Length - 2) + " C() return alive() end");

				// The registers of the caller that the first of the calls used.
				Assert.LessOrEqual(s.Call(s.Globals["run"]).Number, 2, wait);
			}
		}

		// The call of a table moves the arguments up by one, and the call stack that grows for it can measure the memory. At one limit in
		// three the last argument was gone then.
		[Test]
		public void RegisterVm_AMemoryLimitInTheCallOfATable()
		{
			string[] programs = {
				"local t = setmetatable({}, {}) getmetatable(t).__call = function(f) return f() end t()",
				"local t = setmetatable({}, {}) getmetatable(t).__call = function(f) return 1 + f() end t()",
				"local t = setmetatable({}, {}) getmetatable(t).__call = function(f, a, b) if b.x ~= 1 then error('lost') end return 1 + f(a, { x = 1 }) end t({}, { x = 1 })",
				"local t = setmetatable({}, {}) getmetatable(t).__call = function(f, n, ...) local a, b = ... if b.x ~= 1 then error('lost') end return 1 + f(n + 1, ...) end t(1, {}, { x = 1 })",
			};

			foreach (string program in programs)
				for (double limit = 300000; limit < 3000000; limit *= 1.05)
				{
					Script s = new Script();
					s.Options.RegisterVm = true;
					s.MemoryLimit = (long)limit;
					var ex = Assert.Throws<ScriptRuntimeException>(() => s.DoString(program), program + " with " + limit);
					StringAssert.Contains("not enough memory", ex.Message);
				}
		}

		// The variables of a block that has ended: a coroutine that yields for the rest of the game, or a loop without an end, must
		// not keep what they held. Stack code clears them at the end of the block.
		[Test]
		public void RegisterVm_LetsGoOfWhatBlocksHeld()
		{
			string[] programs = {
				"do local t = new() use(t) end WAIT", "use(new(), new()) WAIT", "for i, v in ipairs({ new() }) do use(v) end WAIT", "local m = {} setmetatable({ new() }, m) WAIT", "local function make() return setmetatable({ new() }, {}) end make() WAIT", "for i = 1, 3 do local t = new() use(t) end WAIT", "for k, v in pairs({ new(), new() }) do use(v) end WAIT",
				"do local t = new() keep = function() return t end end keep = nil WAIT", "if new() then local a, b = new(), new() use(a, b) end WAIT",
				"local function late() WAIT end do local t = new() end late()", "local function middle() do local t = new() end WAIT end middle()", "local t = new() t = nil local n = #{ new(), x = new() } WAIT",
				"local n = #{ new(), x = new(), 5 } WAIT", "local n = #{ 1, { 2, { 3, { 4, { new(), new() }, new() } } } } WAIT", "for i = 1, 2 do use(1, 2, 3, 4, { new(), new() }) end WAIT",
				"local function deep(n) local t = new() if n > 0 then deep(n - 1) end end deep(20) local a, b, c = 1 WAIT",
				"repeat local t = new() local f = function() return t end until f() WAIT",
			};

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
				foreach (string program in programs)
					foreach (string wait in new[] { "coroutine.yield()", "for i = 1, 30000 do end look()", "measure() look()" })
					{
						Script s = new Script(CoreModules.Preset_Complete, version);
						s.Options.RegisterVm = true;
						var made = new List<Table>();
						Coroutine co = null;
						int held = -1;
						Action look = () => held = ObjectsInSlots(co).FindAll(o => o is Table && made.Contains((Table)o)).Count;
						s.Globals["new"] = (Func<Table>)(() => { var t = new Table(s); made.Add(t); return t; });
						s.Globals["use"] = DynValue.NewCallback((c, a) => DynValue.Nil);
						s.Globals["measure"] = (Action)(() => s.MeasureMemory());
						s.Globals["look"] = look;
						co = s.CreateCoroutine(s.LoadString(program.Replace("WAIT", wait))).Coroutine;
						co.Resume();

						if (co.State == CoroutineState.Suspended)
							look();

						Assert.Greater(made.Count, 0);
						Assert.AreEqual(0, held, program.Replace("WAIT", wait) + ", " + version);
					}
		}

		[Test]
		public void RegisterVm_AMeasurementBetweenTwoInstructionsKeepsWhatTheFirstWrote()
		{
			// A handler that calls Lua under a memory limit measures at any instruction, and so does the script while a
			// coroutine waits that the host made yield at any instruction.
			for (int every = 1; every < 40; every++)
			{
				Script s = new Script();
				s.Options.RegisterVm = true;
				s.MemoryLimit = 1 << 26;
				DynValue body = s.DoString(@"
					local function f(a, ...) return a, ... end
					return function()
						local wrong = 0
						for i = 1, 30 do
							local a = (f(i)) if a ~= i then wrong = wrong + 1 end
							local b, c = f(a, 'c') if b ~= i or c ~= 'c' then wrong = wrong + 1 end
							local t = { a } if t[1] ~= i then wrong = wrong + 1 end
							for k, v in pairs({ x = a }) do local w = v if w ~= i or k ~= 'x' then wrong = wrong + 1 end end
							local u = a .. 'u' do local v = u if v ~= i .. 'u' then wrong = wrong + 1 end end
						end
						return wrong
					end");
				DynValue coroutine = s.CreateCoroutine(body);
				s.Globals["running"] = coroutine;
				Coroutine c = coroutine.Coroutine;
				c.AutoYieldCounter = every;
				DynValue result = c.Resume();

				while (c.State == CoroutineState.ForceSuspended)
				{
					s.MeasureMemory();
					result = c.Resume();
				}

				Assert.AreEqual(0, result.Number, "every " + every);
			}
		}

		[Test]
		public void RegisterVm_AMeasurementInTheLastInstructionOfABlockKeepsItsLocals()
		{
			// So near the limit every few closures or strings measure the memory, before the instruction reads the local.
			foreach (string body in new[] {
				"local f do local t = { i } f = function() return t end end if f()[1] ~= i then return i end",
				"local s do local t = 'x' .. i s = t .. t end if s ~= 'x' .. i .. 'x' .. i then return i end",
			})
			{
				for (int kilobytes = 100; kilobytes < 400; kilobytes += 10)
				{
					Script s = new Script();
					s.Options.RegisterVm = true;
					s.MemoryLimit = kilobytes * 1024;
					Assert.AreEqual(0, s.DoString("for i = 1, 5000 do " + body + " end return 0").Number, body);
				}
			}
		}

		[Test]
		public void RegisterVm_AFreeTemporaryDoesNotCountForTheMemoryLimit()
		{
			// Each fits with stack code. The strings have 2 MB, the sum of those in use is below the limit.
			string[] programs =
			{
				"local s = ('x'):rep(1e6) local n = 0 for i = 1, 30 do local c = s .. s .. s n = n + #c end return n",
				"local s = ('x'):rep(1e6) local function f(a, b, c) return #a + #b + #c end return f(s .. 'a', s .. 'b', s .. 'c') + #(s .. 1) + #(s .. 2) + #(s .. 3)",
				"local s = ('x'):rep(1e6) local t = {} for i = 1, 30 do t.x = nil t.x = s .. i .. s t.y = nil t.y = #(s .. 1) end return t.y",
			};

			foreach (string program in programs)
			{
				int[] least = new int[2];

				for (int k = 0; k < 2; k++)
				{
					for (least[k] = 5000; ; least[k] += 128)
					{
						Script s = new Script();
						s.Options.RegisterVm = k == 1;
						s.MemoryLimit = least[k] * 1024L;

						try
						{
							s.DoString(program);
							s.DoString(program);
							break;
						}
						catch (ScriptRuntimeException)
						{
						}
					}
				}

				Assert.LessOrEqual(least[1], least[0] + 128, program);
			}
		}

		private static void AssertNoObjects(Script s)
		{
			Assert.AreEqual(0, ObjectsInSlots(s).Count);
		}

		private static System.Collections.Generic.List<object> ObjectsInSlots(object owner)
		{
			var fields = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
			object processor = owner.GetType().GetField(owner is Script ? "m_MainProcessor" : "m_Processor", fields).GetValue(owner); // or of a coroutine
			object stack = processor.GetType().GetField("m_ValueStack", fields).GetValue(processor);
			Array items = (Array)stack.GetType().GetField("Items", fields).GetValue(stack);

			var objects = new System.Collections.Generic.List<object>();

			foreach (object item in items)
			{
				object o = item.GetType().GetField("Object").GetValue(item);

				if (o != null)
					objects.Add(o);
			}

			return objects;
		}

		[MoonSharpUserData]
		public class Caller
		{
			public Script Script;
			public int Deep { get { return (int)Script.Call(Script.Globals.Get("deep"), 30).Number; } }
			public DynValue Two { get { return DynValue.NewTuple(DynValue.NewNumber(7), DynValue.NewNumber(8)); } }
			public DynValue None { get { return null; } }
			public Closure Handler;
			public int Fire(object o) { return (int)Handler.Call(o, 2, 3, "x").Number; }
		}

		[Test]
		public void RegisterVm_AMemberGoesToItsRegister()
		{
			// The getter calls Lua 30 levels deep, so the values move to a larger array before the result has its place. (After a long run
			// a checkpoint would hide a loop that goes on with the old one.)
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
				foreach (bool registers in new[] { false, true })
				{
					UserData.RegisterType<Caller>();
					Script s = new Script(CoreModules.Preset_Complete, version);
					s.Options.RegisterVm = registers;
					s.Globals["c"] = new Caller() { Script = s };
					s.DoString("function deep(n) if n == 0 then return 0 end return 1 + deep(n - 1) end");
					Assert.AreEqual(42, s.DoString("local function f(x) local a = c.Deep return a + x end return f(12)").Number);
					Assert.AreEqual("30 1 2 31 7 nil 7 9 30 | 7,nil,1 | false", s.DoString(@"
						local function f(x, y)
							local a = c.Deep
							local b, d = c.Two, c.None
							local e = c
							local g = e.Two + 2
							return a .. ' ' .. x .. ' ' .. y .. ' ' .. a + 1 .. ' ' .. b .. ' ' .. tostring(d) .. ' ' .. e.Two .. ' ' .. g .. ' ' .. c.Deep
						end
						local t = { c.Two, c.None, 1 }
						return f(1, 2) .. ' | ' .. tostring(t[1]) .. ',' .. tostring(t[2]) .. ',' .. t[3] .. ' | ' .. tostring((pcall(function() return c.Missing.x end)))").String);
				}
		}

		public class Unit
		{
			public int Id;
			public string Name;
			public Unit Target;
			public Script Script;
			public double Speed { get { return 2; } set { Id += (int)Script.Call(Script.Globals.Get("deep"), 30).Number; } }
			public int ReadOnly { get { return 1; } }
			public override bool Equals(object obj)
			{
				if (Id == 9)
					throw new ScriptRuntimeException("no equality");

				return obj is Unit && ((Unit)obj).Id == Id;
			}
			public override int GetHashCode() { return Id; }
		}

		// Says with an __eq of its own what is equal.
		public class Tagged
		{
			public int Id;
			[MoonSharpUserDataMetamethod("__eq")]
			public static bool Same(Tagged a, Tagged b) { return a.Id == -b.Id; }
			public override bool Equals(object obj) { throw new InvalidOperationException("not asked"); }
			public override int GetHashCode() { return Id; }
		}

		// Objects are compared and their members read and written without a call set up for it.
		[Test]
		public void RegisterVm_ObjectsAsOnTheStackEngine()
		{
			string[,] cases =
			{
				{ "return a == b, a ~= b, a == c, a ~= c, a == a, a == 1, 1 == a, a == nil", "true\tfalse\tfalse\ttrue\ttrue\tfalse\tfalse\tfalse" },
				{ "return t1 == t2, t1 ~= t2, t1 == t3, a == Unit, Unit == a, Unit == Unit", "true\tfalse\tfalse\tfalse\tfalse\ttrue" },
				{ "a.Target = b if a.Target == b then a.Name = 'hit' end while a.Target ~= b do end return a.Name, a.Target.Id", "hit\t1" },
				{ "a.Target = nil a.Name = nil return a.Target, a.Name, a.Target == nil, a.Name == b", "nil\tnil\ttrue\tfalse" },
				{ "local function f(x) a.Speed = 3 return x + 1 end local r = f(1) return r, a.Id", "2\t31" },
				{ "return bad == a", "c:(1,0-15): no equality" },
				{ "return pcall(function() return bad == a end)", "false\tc:(1,24-39): no equality" },
				{ "return a.Missing", "c:(1,0-16): cannot access field Missing of userdata<Unit>: it has no public member of that name" },
				{ "a.Missing = 1", "c:(1,0-13): cannot access field Missing of userdata<Unit>: it has no public member of that name" },
				{ "a.Id = 'x'", "c:(1,0-10): cannot convert a string to a clr type System.Int32" },
				{ "a.ReadOnly = 1", "c:(1,0-14): userdata member ReadOnly cannot be assigned to." },
			};

			UserData.RegisterType<Unit>();
			UserData.RegisterType<Tagged>();

			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
				foreach (bool registers in new[] { false, true })
					for (int k = 0; k < cases.GetLength(0); k++)
					{
						string code = cases[k, 0];
						Script s = new Script(CoreModules.Preset_Complete, version);
						s.Options.RegisterVm = registers;
						s.DoString("function deep(n) if n == 0 then return 0 end return 1 + deep(n - 1) end");
						s.Globals["a"] = new Unit { Id = 1, Script = s };
						s.Globals["b"] = new Unit { Id = 1 };
						s.Globals["c"] = new Unit { Id = 2 };
						s.Globals["bad"] = new Unit { Id = 9 };
						s.Globals["Unit"] = typeof(Unit);
						s.Globals["t1"] = new Tagged { Id = 5 };
						s.Globals["t2"] = new Tagged { Id = -5 };
						s.Globals["t3"] = new Tagged { Id = 5 };
						string got;

						try
						{
							got = s.DoString(code, null, "c").ToPrintString(s);
						}
						catch (ScriptRuntimeException ex)
						{
							got = ex.DecoratedMessage.Replace(typeof(Unit).FullName, "Unit");
						}

						Assert.AreEqual(cases[k, 1], got, code + " " + version + (registers ? " registers" : " stack"));
					}
		}

		[Test]
		public void RegisterVm_ArgumentsThatAHandlerDoesNotTakeAreLetGo()
		{
			foreach (string handler in new[] { "function() return 5 end", "function(a) return 5 end", "function(...) return 5 end", "function(a, b, c, d, e) return e == nil and 5 end" })
			{
				Script s = new Script(CoreModules.Preset_Complete);
				s.Options.RegisterVm = true;
				var caller = new Caller() { Handler = s.DoString("return " + handler).Function };
				s.Globals["fire"] = (Func<int>)(() => caller.Fire(new Table(s)));
				Assert.AreEqual(5, s.DoString("local a, b = 1, 2 local r = fire() assert(a == 1 and b == 2) return r").Number, handler);
				Assert.AreEqual(5, caller.Fire(new Table(s)), handler);
				AssertNoObjects(s);
			}
		}

		[Test]
		public void RegisterVm_ManyConstants_EachIsFoundAgain()
		{
			// More than the table of the constants begins with, of every type, and each twice.
			var src = new StringBuilder("local t = {}\n");

			for (int pass = 0; pass < 2; pass++)
			{
				src.Append("t[#t + 1] = nil t[#t + 1] = true t[#t + 1] = false t[#t + 1] = 0.0 t[#t + 1] = -0.0 t[#t + 1] = 0 t[#t + 1] = 0/0 ~= 0/0 t[#t + 1] = ''\n");

				for (int i = 1; i <= 100; i++)
					src.Append(string.Format("t[#t + 1] = {0} t[#t + 1] = {0}.0 t[#t + 1] = {0}.5 t[#t + 1] = '{0}'\n", i));
			}

			src.Append("local n = #t / 2 for i = 1, n do assert(rawequal(t[i], t[i + n]) and math.type(t[i]) == math.type(t[i + n])) end\n");
			src.Append("local s = {} for i = 1, n do s[i] = math.type(t[i]) and 1 / t[i] .. math.type(t[i]) or tostring(t[i]) end return table.concat(s, ' ')");
			string[] results = new string[2];

			for (int k = 0; k < 2; k++)
			{
				Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55); // integers and floats
				s.Options.RegisterVm = k == 1;
				results[k] = s.DoString(src.ToString()).String;
			}

			StringAssert.StartsWith("true false inffloat -inffloat infinteger true  1.0integer 1.0float", results[0]);
			Assert.AreEqual(results[0], results[1]);
		}

		[Test]
		public void RegisterVm_RunsFewerInstructionsPerIteration()
		{
			// The interrupt handler first runs after 10000 instructions: the loop has then run 10000 divided
			// by its instructions per iteration. This loop is 2 register instructions, more on the stack VM.
			int[] iterations = new int[2];

			for (int k = 0; k < 2; k++)
			{
				Script s = new Script();
				s.Options.RegisterVm = k == 1;
				s.Options.InterruptHandler = executed => true;
				Assert.Throws<ScriptInterruptedException>(() => s.DoString("for i = 1, 1e9 do c = i end"));
				iterations[k] = (int)s.Globals.Get("c").Number;
			}

			Assert.IsTrue(iterations[1] > iterations[0] * 3 / 2, string.Format("register {0}, stack {1}", iterations[1], iterations[0]));
		}

		[Test]
		public void RegisterVm_AnIntegerAndAFloatNextToEachOther()
		{
			const string Source = @"
				local values = { 0, -0.0, 1, 1.0, 1.5, -1, -1.5, 2^53, 9007199254740991, 9007199254740992, 9007199254740993, 9007199254740994.0, -2^53, -9007199254740993,
					2^63, -2^63, 9223372036854774784.0, 9223372036854775296, 9223372036854775295, math.maxinteger, math.mininteger, math.mininteger + 1, 1e300, math.huge, -math.huge, 0/0 }
				local out = {}
				for _, x in ipairs(values) do
					for _, y in ipairs(values) do
						local bits = ''
						if x < y then bits = bits .. 1 else bits = bits .. 0 end
						if x <= y then bits = bits .. 1 else bits = bits .. 0 end
						if x > y then bits = bits .. 1 else bits = bits .. 0 end
						if x >= y then bits = bits .. 1 else bits = bits .. 0 end
						if x < y or bits == '' then bits = bits .. 1 end
						if x <= y or bits == '' then bits = bits .. 1 end
						local function op(f) local ok, v = pcall(f) return ok and v == v and string.format('%s %q', math.type(v), v) or ok and 'nan' or v end
						out[#out + 1] = table.concat({ bits, op(function() return x + y end), op(function() return x - y end), op(function() return x * y end), op(function() return x / y end),
							op(function() return x % y end), op(function() return x // y end), op(function() return -x end) }, ' ')
					end
				end
				return table.concat(out, '\n')";
			string[] results = new string[2];

			for (int k = 0; k < 2; k++)
			{
				Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				s.Options.RegisterVm = k == 1;
				results[k] = s.DoString(Source).String;
				// What Lua 5.5.1 says where the nearest float of the integer is the float: 2^53 + 1 and 2^53, maxinteger and 2^63.
				Assert.AreEqual("false false true true true true false false", s.DoString(@"
					local i, f, m, g, r = 9007199254740993, 2^53, math.maxinteger, 2^63, {}
					local function p(x) r[#r + 1] = tostring(x) end
					if i < f then p(true) else p(false) end if i <= f then p(true) else p(false) end if f < i then p(true) else p(false) end if f <= i then p(true) else p(false) end
					if m < g then p(true) else p(false) end if m <= g then p(true) else p(false) end if g < m then p(true) else p(false) end if g <= m then p(true) else p(false) end
					return table.concat(r, ' ')").String);
			}

			Assert.AreEqual(results[0], results[1]);
		}

		[Test]
		public void RegisterVm_AnIntegerAndAFloatNeedNoStackCode()
		{
			// The instructions of the stack code take their operands from above the registers. Marks there show whether one ran:
			// for a comparison that took 543 machine instructions instead of 60.
			const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
			Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			s.Options.RegisterVm = true;
			object processor = typeof(Script).GetField("m_MainProcessor", any).GetValue(s);
			object stack = processor.GetType().GetField("m_ValueStack", any).GetValue(processor);
			var itemsOf = stack.GetType().GetField("Items", any);
			var countOf = stack.GetType().GetField("Count", any);
			Type value = itemsOf.FieldType.GetElementType();
			var number = value.GetField("Number", any);

			s.Globals["mark"] = (Action<bool>)(set =>
			{
				Array items = (Array)itemsOf.GetValue(stack);
				object v = Activator.CreateInstance(value);

				if (set)
				{
					number.SetValue(v, -77.5);
					value.GetField("Type", any).SetValue(v, DataType.Number);
				}

				for (int k = (int)countOf.GetValue(stack) + 1; k < items.Length; k++)
					items.SetValue(v, k);
			});

			s.Globals["used"] = (Func<bool, int>)(_ =>
			{
				Array items = (Array)itemsOf.GetValue(stack);
				int used = 0;

				for (int k = (int)countOf.GetValue(stack) + 1; k < items.Length; k++)
					if ((double)number.GetValue(items.GetValue(k)) != -77.5)
						used++;

				return used;
			});

			Func<string, string, string, int> run = (x, y, body) => (int)s.DoString("local x, y = " + x + ", " + y
				+ " local z mark(true) " + body + " local n = used(true) mark(false) return n").Number;

			Assert.AreNotEqual(0, run("'1'", "2", "z = x + y"), "a string takes the way of the stack code");

			foreach (string body in new string[] { "if x < y then z = 1 end", "if x <= y then z = 1 end", "if not (x < y) then z = 1 end", "if x > y or x >= y then z = 1 end",
				"if x < 1 then z = 1 end", "if 1.0 <= x then z = 1 end", "z = x + y", "z = x - y", "z = x * y", "z = x / y", "z = x % y", "z = x // y", "z = x + 1", "z = x * 0.5", "z = -x",
				"for i = x, y do z = i break end", "for i = x, 1, -1 do z = i break end", "for i = y, x, 1 do z = i break end", "for i = 1, x, 2 do z = i break end" })
			{
				Assert.AreEqual(0, run("3", "4", body), body + " with two integers");
				Assert.AreEqual(0, run("3", "2.5", body), body + " with an integer and a float");
				Assert.AreEqual(0, run("2.5", "3", body), body + " with a float and an integer");
				Assert.AreEqual(0, run("3", "3.0", body), body + " with equal numbers");
			}
		}

		// Loops at the ends of the integers, each left after three rounds: r(...) runs one and notes what its variable was.
		const string LoopStarts = @"
			local max, min, out = math.maxinteger, math.mininteger, {}
			local function r(a, b, c)
				local seen = {}
				local ok, e = pcall(function() for i = a, b, c do seen[#seen + 1] = string.format('%s:%q', math.type(i), i) if #seen == 3 then break end end end)
				out[#out + 1] = table.concat(seen, ' ') .. (ok and '' or ' ' .. e:gsub('^.-:%d+: ', ''))
			end
			r(min, max, 1) r(max, min, -1) r(min, max, max) r(max, min, min) r(min, max, min) r(max - 1, max, 1) r(min + 1, min, -1)
			r(max, max, 1) r(min, min, -1) r(max, min, 1) r(min, max, -1) r(max - 1, max, 2) r(min + 1, min, -2) r(1, max, max) r(-1, min, min) r(0, -1, 1) r(0, 1, -1)
			r(5, 1, -2) r(1, 6, 2) r(1, 2.5, 1) r(1, 2^53, 1) r(max - 1, math.huge, 1) r(min + 1, -math.huge, -1) r(1, -math.huge, 1) r(max - 1, 2^63, 1) r(min + 1, -2^63, -1)
			r(1.0, 3, 1) r(1, 3, 1.0) r(2^53, 2^53 + 4, 1) r(1, 2, 0.5) r(3, 1.0, -1) r(1, 0/0, 1) r(0/0, 1, 1) r(1, 2, 0/0) r(1, 2, 0) r(1, 2, 0.0) r(1.0, 2, 0)
			r('1', 2, 1) r(1, '2', 1) r(1, 'x', 1) r(1, 2, {}) r(nil, 2, 1)
			local n = 0 for i = 1, 10, 3 do n = n * 100 + i end out[#out + 1] = tostring(n)
			n = 0 for i = #out, 1, -1 do n = n + i end out[#out + 1] = tostring(n)
			return table.concat(out, '\n')";

		[Test]
		public void RegisterVm_StartsLoopsAtTheEndsOfTheIntegers()
		{
			string[] results = new string[2];

			for (int k = 0; k < 2; k++)
			{
				Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				s.Options.RegisterVm = k == 1;
				results[k] = s.DoString(LoopStarts).String;
			}

			Assert.AreEqual(results[0], results[1]);
			string[] lines = results[1].Split('\n');
			// The first runs 2^64 times, and counts 2^64 - 1 more after its start.
			Assert.AreEqual("integer:0x8000000000000000 integer:-9223372036854775807 integer:-9223372036854775806", lines[0]);
			Assert.AreEqual("integer:9223372036854775807 integer:9223372036854775806 integer:9223372036854775805", lines[1]);
			Assert.AreEqual("integer:0x8000000000000000 integer:-1 integer:9223372036854775806", lines[2]);
			Assert.AreEqual("integer:9223372036854775807 integer:-1", lines[3]);
			Assert.AreEqual("", lines[4]);
			Assert.AreEqual("integer:9223372036854775806 integer:9223372036854775807", lines[5]);
			Assert.AreEqual("integer:5 integer:3 integer:1", lines[17]);
			Assert.AreEqual("1040710", lines[lines.Length - 2]);
		}

		[Test]
		public void RegisterVm_StopsInsideMixedNumbersAndLoopStarts()
		{
			const string Source = @"
				local out, x, y, n = {}, 9007199254740993, 2.0^53, 0/0
				local function p(v) out[#out + 1] = tostring(v) end
				for i = 3, 1, -1 do if i < 1.5 then p(i) end if 2.5 <= i then p(i + 0.5) end end
				for i = 1, 2.5 do p(i % 1.5) end for i = 1, 2, 0.5 do p(i // 1) end for i = 1, 3 do p(-i) end for i = 3, 1 do p('no') end
				if x < y then p(1) end if y < x then p(2) end if x <= y then p(3) end if x > n or x <= n or n >= x then p(4) end
				p(x + 1.0) p(x * 0.5) p(x / 2.0) p(math.mininteger < -2^63) p(math.maxinteger < 2^63) p(-math.mininteger)
				return table.concat(out, ' ')";

			for (int k = 0; k < 2; k++)
			{
				// A limit that ends the script after every number of instructions, and a script in order after it.
				Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				s.Options.RegisterVm = k == 1;
				DynValue f = s.LoadString(Source);
				string expected = s.Call(f).String;
				Assert.AreEqual("3.5 1 1.0 0.5 1.0 1.0 2.0 -1 -2 -3 2 9007199254740992.0 4503599627370496.0 4503599627370496.0 false true -9223372036854775808", expected);

				for (int limit = 1; limit < 400; limit++)
				{
					Coroutine co = s.CreateCoroutine(f).Coroutine;
					co.AutoYieldCounter = limit;
					DynValue v = co.Resume();

					if (limit % 2 == 0) // the others are left where the limit stopped them
						while (v.Type == DataType.YieldRequest)
							v = co.Resume();

					Assert.IsTrue(v.Type == DataType.YieldRequest || v.String == expected, "after " + limit);
				}

				Assert.AreEqual(expected, s.Call(f).String);
			}
		}

		[Test]
		public void RegisterVm_AppendsLikeTheStackVm()
		{
			// The register engine stores t[#t + 1] = v itself when all keys came one after the other (Table.TryAppend).
			const string Source = @"
				local out = {}
				local function p(...) for i = 1, select('#', ...) do out[#out + 1] = tostring((select(i, ...))) end end
				local function show(t) local n = 0 for k, v in pairs(t) do p(k, v) n = n + 1 end p('#' .. #t, n) for i, v in ipairs(t) do p(v) end end
				local function fill(t, n, f) for i = 1, n do t[#t + 1] = f(i) end return t end
				local text, whole, float, mixed = function(i) return 'v' .. i end, function(i) return i end, function(i) return i + 0.5 end, function(i) return i % 3 == 0 and 'x' or i % 3 == 1 and i or i / 2 end
				for _, f in ipairs({ text, whole, float, mixed }) do
					show(fill({}, 9, f)) show(fill({ 1, 2 }, 5, f)) show(fill({ 'a' }, 5, f)) show(fill({ x = 1 }, 5, f)) show(fill({ 1, nil, 3 }, 5, f)) show(fill({ nil, nil, 3 }, 3, f))
					local t = fill({}, 6, f) t[#t] = nil t[#t] = nil show(fill(t, 4, f)) t.name = 'n' show(fill(t, 3, f)) t[3] = nil show(fill(t, 2, f))
					t = fill({}, 6, f) t[2] = nil t[#t + 1] = f(7) p(t[7], #t) show(t) t[2] = f(2) show(t) t = fill({}, 6, f) t[2] = nil t[7] = f(7) t[2] = f(2) show(t)
					t = fill({}, 3, f) t[6] = f(6) t[4] = f(4) p(#t) t[5] = f(5) p(#t) t[7] = f(7) show(t)
					t = {} for i = 1, 5 do t[i] = f(i) end t[0] = 0 t[6] = f(6) show(t) t[7.0] = f(7) t[8] = nil t[9] = nil show(t)
					t = fill({}, 5, f) for k in pairs(t) do t[k] = nil end t[1] = f(1) show(t) table.remove(t) table.insert(t, f(2)) show(fill(t, 2, f))
				end
				local log = {} local m = setmetatable({}, { __newindex = function(t, k, v) log[#log + 1] = k rawset(t, k, v) end }) fill(m, 6, text) p(#log, #m) m[2] = 'again' p(#log)
				local len = setmetatable({ 1, 2, 3 }, { __len = function() return 1 end }) len[#len + 1] = 'two' p(rawlen(len), len[2])
				p(pcall(function() local t = { 1 } t[#t + 1] = nil return #t end)) p(pcall(function() local t = { 1 } t[math.maxinteger] = 1 t[math.mininteger] = 2 t[-1] = 3 return #t, t[math.maxinteger] end))
				return table.concat(out, ' ')";
			string[] results = new string[2];

			for (int k = 0; k < 2; k++)
			{
				Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				s.Options.RegisterVm = k == 1;
				results[k] = s.DoString(Source).String;

				// A table that the host made read-only, and a value of another script.
				s.Globals["fixed"] = new Table(s, DynValue.NewNumber(1), DynValue.NewNumber(2)) { ReadOnly = true };
				Table other = new Table(new Script());
				s.Globals["give"] = (Func<DynValue>)(() => DynValue.NewTable(other));
				results[k] += s.DoString("return tostring(pcall(function() fixed[#fixed + 1] = 3 end)) .. ' ' .. #fixed").String;
				results[k] += s.DoString("local t = { 'a', 'b', 'c' } t[4] = nil return tostring(pcall(function() t[#t] = give() end)) .. #t").String;
				results[k] += s.DoString("local t = {} return tostring(pcall(function() t[#t + 1] = give() end)) .. #t .. tostring(t[1])").String;
				s.Globals["none"] = new Table(s) { ReadOnly = true };
				results[k] += s.DoString("return tostring(pcall(function() none[1] = 3 end)) .. tostring(pcall(function() none[1] = 'a' end)) .. #none").String;
			}

			Assert.AreEqual(results[0], results[1]);
			StringAssert.EndsWith("false0nilfalsefalse0", results[1]);
		}

		// Each constant is there once, however often a function names it: numbers, integers and texts, more than one table of
		// buckets holds. Register code of three rounds over the same constants is smaller by those that the other function has more.
		[Test]
		public void RegisterVm_AFunctionHoldsEachConstantOnce()
		{
			const int Constants = 600, Rounds = 3, ValueBytes = 24;
			long[] sizes = new long[2];

			for (int different = 0; different < 2; different++)
			{
				var code = new System.Text.StringBuilder("function f(x)\n");

				for (int round = 0; round < Rounds; round++)
					for (int k = 0; k < Constants; k++)
					{
						int n = 1000 + k + (different == 1 ? round * Constants : 0);
						code.Append("x = ").Append(k % 3 == 0 ? n.ToString() : k % 3 == 1 ? n + ".5" : "'t" + n + "'").Append('\n');
					}

				code.Append("end");

				foreach (bool registers in new[] { true, false })
				{
					var s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
					s.Options.RegisterVm = registers;
					s.DoString(code.ToString());
					sizes[different] += registers ? s.MeasureMemory() : -s.MeasureMemory();
				}
			}

			Assert.AreEqual((Rounds - 1) * Constants * ValueBytes, sizes[1] - sizes[0]);
		}
	}
}
