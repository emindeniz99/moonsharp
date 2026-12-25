using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter.Debugging;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// What the ported tests of each feature leave open. The expected results are those of the luau program, release of
	/// 2026-12-18, unless a test says otherwise.
	/// </summary>
	[TestFixture]
	public class LuauSyntaxTests
	{
		static Script NewScript(StringBuilder output = null)
		{
			Script script = new Script();
			script.Options.LuauFeatures = LuauFeatures.All;

			if (output != null)
				script.Options.DebugPrint = s => output.Append(s).Append('\n');

			return script;
		}

		// Runs the code from source and from a dump.
		static void Prints(string expected, string code)
		{
			var output = new StringBuilder();
			Script script = NewScript(output);
			DynValue chunk = script.LoadString(code);
			var dump = new MemoryStream();
			script.Dump(chunk, dump);
			script.Call(chunk);
			Assert.AreEqual(expected, output.ToString().Replace('\t', ' ').TrimEnd('\n'));

			output.Length = 0;
			dump.Position = 0;
			script = NewScript(output);
			script.Call(script.LoadStream(dump));
			Assert.AreEqual(expected, output.ToString().Replace('\t', ' ').TrimEnd('\n'), "from the dump");
		}

		static string ErrorOf(string code)
		{
			Script script = NewScript();
			script.Options.UseLuaErrorLocations = true;

			try
			{
				script.DoString(code, null, "t");
				return "no error";
			}
			catch (InterpreterException ex)
			{
				return ex.DecoratedMessage;
			}
		}

		[Test]
		public void Luau_CompoundAssignment_ReadsALocalAfterTheValueExceptForConcat()
		{
			Prints("11\n12\nac\n2", @"
				local x = 1 local function f() x = 10 return 1 end
				x += f() print(x)
				x += (f() + 1) print(x)
				local s = 'a' local function g() s = 'b' return 'c' end
				s ..= g() print(s)
				g1 = 1 local function h() g1 = 10 return 1 end
				g1 += h() print(g1)");
		}

		[Test]
		public void Luau_CompoundAssignment_ReadsAnUpvalueBeforeTheValue()
		{
			Prints("2", @"
				local x = 1
				local function run()
					local function f() x = 10 return 1 end
					x += f()
				end
				run() print(x)");
		}

		[Test]
		public void Luau_CompoundAssignment_StoresInTheLocalTableOfTheMoment()
		{
			Prints("1 2\n1 6\n10 1\n8 1", @"
				local t = { v = 1 } local o = t
				local function f() t = { v = 100 } return 1 end
				t.v += f() print(o.v, t.v)

				local a, k = { 1, 2 }, 1
				local function g() k = 2 return 5 end
				a[k] += g() print(a[1], a[2])

				local n = 0
				local function key() n += 1 return 'k' end
				local q = { k = 2 }
				q[key()] *= 5 print(q.k, n)
				local m = 0
				local function tab() m += 1 return q end
				tab().k -= 2 print(q.k, m)");
		}

		[Test]
		public void Luau_CompoundAssignment_CallsEachMetamethodOnce()
		{
			Prints("get a\nadd 3 1\nset a 7\nget k\nconcat 3 s\nset k 8\n0", @"
				local log = {}
				local V = {}
				local function value(n)
					return setmetatable({ n = n }, V)
				end
				V.__add = function(l, r) print('add', l.n, r) return 7 end
				V.__concat = function(l, r) print('concat', l.n, r) return 8 end
				local m = setmetatable({}, {
					__index = function(_, k) print('get', k) return value(3) end,
					__newindex = function(_, k, v) print('set', k, v) end })
				local function key() return 'k' end
				m.a += 1
				m[key()] ..= 's'
				print(select('#', next(m)) - 1)");
		}

		[Lua52]
		[Test]
		public void Luau_CompoundAssignment_NamesTheVariableOfAnError()
		{
			Assert.AreEqual("t:2: attempt to index field 'b' (a nil value)", ErrorOf("local a = {}\na.b.c += 1"));
			Assert.AreEqual("t:2: attempt to perform arithmetic on field 'b' (a nil value)", ErrorOf("local a = {}\na.b += 1"));
			Assert.AreEqual("t:2: attempt to perform arithmetic on local 'a' (a nil value)", ErrorOf("local a\na += 1 * #'x'"));
			Assert.AreEqual("t:3: attempt to concatenate global 'g' (a nil value)", ErrorOf("local a =\n''\na ..= g"));
		}

		[Test]
		public void Luau_Continue_EndsTheLocalsOfTheIteration()
		{
			Prints("11 1 21 2 31 3 41 4\n1 2 4 5", @"
				local fs = {}
				for i = 1, 4 do
					local a = i
					do
						local b = i * 10
						fs[#fs + 1] = function() b += 1 return b, a end
						if i % 2 == 0 then continue end
					end
					a = a + 0
				end
				local out = {}
				for _, f in ipairs(fs) do local b, a = f() out[#out + 1] = b .. ' ' .. a end
				print(table.concat(out, ' '))

				local i, seen = 0, {}
				while i < 5 do
					i += 1
					if i == 3 then continue end
					seen[#seen + 1] = i
				end
				print(table.concat(seen, ' '))");
		}

		[Test]
		public void Luau_Continue_InRepeatChecksTheCondition()
		{
			Prints("4", @"
				local n = 0
				repeat
					n += 1
					local stop = n >= 4
					if not stop then continue end
					local unused = 1
				until stop
				print(n)");

			// Also in a function, at any depth: it would read nil, and luau refuses it. (With optimizations luau
			// lets a local through that it can replace by a constant, with the constant as the value.)
			foreach (string condition in new string[] {
				"(function() print(x) return n >= 4 end)()",
				"(function() return (function() return x end)() end)()",
				"(function() repeat local y = 1 until x >= 0 return n > 3 end)()" })
				Assert.AreEqual("t:3: <continue> at line 3 jumps over the local 'x' that the condition of the loop uses",
					ErrorOf("local n = 0\nrepeat n = n + 1\nif n == 2 then continue end\nlocal x = n\nuntil " + condition));

			// A local of the function itself, and a loop in it, are its own.
			Prints("4", @"
				local n = 0
				repeat n += 1 if n == 2 then continue end local x = n
				until (function() local x = 1 repeat local y = 1 if y then continue end until y return (function() return x + n >= 5 end)() end)()
				print(n)");

			Assert.AreEqual("t:3: <continue> at line 3 jumps over the local 'y' that the condition of the loop uses",
				ErrorOf("local y = 1\nrepeat\nif y then continue end\nlocal y = 2\nuntil y"));
			Assert.AreEqual("t:2: <continue> at line 2 not inside a loop", ErrorOf("for i = 1, 2 do local f = function()\ncontinue end end"));
			Assert.AreEqual("t:1: 'end' expected near 'print'", ErrorOf("for i = 1, 2 do continue print(i) end"));
		}

		[Test]
		public void Luau_Continue_IsANameElsewhere()
		{
			Prints("called 1\ncalled x\n7 3", @"
				local continue = function(a) print('called', a) end
				for i = 1, 1 do continue(1) continue'x' end
				continue = { f = 7 }
				continue.f += 0
				local type, export = 1, 2
				type += export
				print(continue.f, type)");
		}

		[Test]
		public void Luau_Interpolation_EvaluatesEveryExpressionBeforeTheFirstToString()
		{
			Prints("f2\nts1\nts3\nA12-A3\nts4\nts5\nA4|A5", @"
				local function A(n) return setmetatable({}, { __tostring = function() print('ts' .. n) return 'A' .. n end }) end
				local function f(x) print('f' .. x) return x, 9 end
				print(`{A(1)}{f(2)}-{A(3)}`)
				local a, b = A(4), A(5)
				print(`{a}|{b}`)");
		}

		[Lua52]
		[Test]
		public void Luau_Interpolation_ReadsNestedStringsCommentsAndEscapes()
		{
			Prints("a{b}c}`HAAz\ny in deep 1 x 32\n5 0 X1Y nil", @"
				print(`a\{b\}c}\`\u{48}\x41\65\z
					z\
y {`in {`deep {1}`} x`} {({ a = { b = 3 } }).a.b}{ ({ 1, 2 })[2] }`)
				print(`{--[[ } ]] 5}`, #``, (`x{1}y`):upper(), `{nil}`)");

			Assert.AreEqual("t:1: '{{' in an interpolated string, use '\\{' for a brace", ErrorOf("return `{{1}}`"));
			Assert.AreEqual("t:1: expression expected inside '{}' of a string", ErrorOf("return `a{}`"));
			Assert.AreEqual("t:2: '}' expected near '2'", ErrorOf("return `a{1\n2}`"));
			Assert.AreEqual("t:1: unfinished string near 'b'", ErrorOf("return `a{1}b\n`"));
			Assert.AreEqual("t:1: invalid escape sequence near '\\q'", ErrorOf("return `\\q`")); // Luau reads a q
			Assert.AreEqual("t:1: '__tostring' must return a string",
				ErrorOf("return `{setmetatable({}, { __tostring = function() return {} end })}`"));
			Assert.AreEqual("t:1: attempt to index global 'x' (a nil value)", ErrorOf("return `{1}{x.y}`"));
		}

		[Test]
		public void Luau_UnfinishedCodeAsksForMore()
		{
			foreach (string code in new string[] { "return `a{", "return `a{1", "return `a{1}b", "return if x then 1", "local x: ", "local x: {", "local x: (number)->", "x +=" })
			{
				SyntaxErrorException ex = Assert.Throws<SyntaxErrorException>(() => NewScript().LoadString(code));
				Assert.IsTrue(ex.IsPrematureStreamTermination, code);
			}
		}

		[Lua52]
		[Test]
		public void Luau_Interpolation_ErrorsHaveTheLineOfTheirExpression()
		{
			const string start = "local x\nlocal s = `a {1} {\n";
			Assert.AreEqual("t:4: attempt to index local 'x' (a nil value)", ErrorOf(start + "2} {\nx.y} {\n3}`"));
			Assert.AreEqual("t:5: attempt to perform arithmetic on local 'x' (a nil value)", ErrorOf(start + "2} {\n1\n+ x} {\n3}`"));
			Assert.AreEqual("t:4: attempt to call local 'x' (a nil value)", ErrorOf(start + "2} {\nx()} {\n3}`"));
			Assert.AreEqual("t:4: attempt to call a number value", ErrorOf(start + "2} {\nsetmetatable({}, { __tostring = 5 })} {\n3}`"));
			Assert.AreEqual("t:4: ')' expected (to close '(' at line 3) near '}'", ErrorOf(start + "(2\n} {3}`"));

			// Without the option an error has the range of its statement, as every other one.
			Script script = NewScript();
			ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => script.DoString(start + "x.y}` print(s)", null, "t"));
			Assert.AreEqual("t:(2,0-3,5): attempt to index local 'x' (a nil value)", ex.DecoratedMessage);
		}

		// An annotation of LuaCATS is a comment, which can stand in a string's expression and beside types.
		[Test]
		public void Luau_AnnotationsOfLuaCatsStayComments()
		{
			Prints("a1 2", @"
				---@class Item
				---@field name string
				---@param x number?
				---@return string `{x}`
				local function f(x: number?): string --[[@as string]]
					---@type string
					local s: string = `a{ ---@diagnostic disable-line: undefined-global
						x --[[@as number]] }`
					return s
				end
				print(f(1), 0b10 --[[@as integer]])");
		}

		[Test]
		public void Luau_GeneralizedIteration_GoesOver1ToTheLengthFirst()
		{
			Prints("1=1 2=2 3=3 x=9 \n1=5 2=6 n=1 \n1=b 2=a \n1=1 2=2 4=4 5=5 \n10=10 11=11 ", @"
				local function show(t) local s = '' for k, v in t do s ..= `{k}={v} ` end print(s) end
				show({ x = 9, 1, 2, 3 })
				local t = { n = 1 } t[2] = 6 t[1] = 5 show(t)
				t = {} t[2] = 'a' t[1] = 'b' show(t)
				t = { 1, 2, 3, 4, 5 } t[3] = nil show(t)
				t = {} t[10] = 10 t[11] = 11 show(t)");
		}

		[Test]
		public void Luau_GeneralizedIteration_LetsTheLoopChangeTheTable()
		{
			Prints("1 1\n2 2\n4 4\n5 5\ntrue\n8 80\n3 true\n3", @"
				local t = { 1, 2, 3, 4, 5 }
				for k, v in t do if v == 2 then t[3] = nil end t[k] = nil print(k, v) end
				print(next(t) == nil)
				t = { 1, 2, 3 }
				local last for k, v in t do if k < 6 then t[#t + 1] = k * 10 end last = `{k} {v}` end
				print((string.gsub(last, '50', '80')))
				t = { a = 1, b = 2, c = 3 }
				local n = 0 for k in t do t[k] = nil n += 1 end print(n, next(t) == nil)
				t = { 1, 2, 3 }
				n = 0 for k in t do t = nil n += 1 end print(n)");
		}

		[Test]
		public void Luau_GeneralizedIteration_CallsIterAndCall()
		{
			Prints("1\n1 7\n2 8\n1 call\n2 call\n1 5\n1 5\na 1", @"
				local t = setmetatable({ 1, 2 }, { __call = print,
					__iter = function(self, ...) print(select('#', self, ...)) return next, { 7, 8 } end })
				for k, v in t do print(k, v) end
				local c = setmetatable({ 1 }, { __call = function(self, s, i) i = (i or 0) + 1 if i < 3 then return i, 'call' end end })
				for k, v in c do print(k, v) end
				local p = setmetatable({ 5 }, { __pairs = function() error('no') end, __index = { 6, 7 } })
				for k, v in p do print(k, v) end
				for k, v in { 5 }, 1, 2 do print(k, v) end
				for k, v in pairs({ a = 1 }) do print(k, v) end");

			Assert.AreEqual("t:1: attempt to iterate over a number value", ErrorOf("for k in 5 do end"));
			Assert.AreEqual("t:1: attempt to iterate over a nil value", ErrorOf("for k in nil do end"));
			Assert.AreEqual("attempt to call a number value", ErrorOf("for k in setmetatable({}, { __iter = 5 }) do end"));
		}

		public class Numbers : List<int> { }

		[Test]
		public void Luau_GeneralizedIteration_OffGivesTheValues()
		{
			const string code = "local s = '' for k, v in { 5, 6 } do s = s .. tostring(k) .. tostring(v) end return s";
			Script script = new Script();
			script.Options.LuauFeatures = LuauFeatures.All & ~LuauFeatures.GeneralizedIteration;
			Assert.AreEqual("5nil6nil", script.DoString(code).String);
			Assert.AreEqual("5nil6nil", new Script().DoString(code).String);
			Assert.AreEqual("1526", NewScript().DoString(code).String);

			// An object of C# goes on as before.
			script = NewScript();
			UserData.RegisterType<Numbers>();
			script.Globals["list"] = new Numbers { 4, 5 };
			Assert.AreEqual(9, script.DoString("local n = 0 for v in list do n += v end return n").Number);
		}

		[Lua52]
		[Test]
		public void Luau_IfExpression_TakesTheRestOfTheExpressionAndGivesOneValue()
		{
			Prints("3 -4 false 9\n1 2\n1 7 1", @"
				local a, b
				print(1 + if true then 2 else 3 * 4, -if a then 1 else 2 ^ 2, not if a then true else 5, if a then 1 elseif b then 2 else 9)
				local function f() return 1, 2 end
				print(if true then f() else 0, 2)
				local t = { if a then 0 else f() }
				print(#t, if f() then 7 else 8, select('#', if a then 1 else f()))");
		}

		// The name of the variable of the other branch would be wrong.
		[Lua52]
		[Test]
		public void Luau_IfExpression_ErrorsDoNotNameTheWrongVariable()
		{
			Assert.AreEqual("t:1: attempt to index a nil value", ErrorOf("local c, a, b = 1; return (if c then a else b).x"));
			// Register code knows that the left operand is the local; stack code loses it behind the jumps of the right one.
			Assert.AreEqual(Script.DefaultOptions.RegisterVm ? "t:1: attempt to perform arithmetic on local 'a' (a nil value)" : "t:1: attempt to perform arithmetic on a nil value",
				ErrorOf("local c, a, b = 1; return a + (if c then 2 else b)"));
			Assert.AreEqual("t:1: attempt to perform arithmetic on a nil value", ErrorOf("local c, a, b = 1; return (if c then b else 2) + 1"));
			Assert.AreEqual("t:1: attempt to index local 'a' (a nil value)", ErrorOf("local c, a, b = 1; return if c then a.x else b"));
		}

		[Lua52]
		[Test]
		public void Luau_FloorDivision_RoundsDownAndDividesByZero()
		{
			Prints("-4 -4 inf -inf 3 -8 2\n-4 -1 -inf 0 -3 4\n8 numbertable", @"
				print(-7 // 2, 7 // -2, 1 // 0, -1 // 0, 7 // 1 / 2 // 1, -7 // 2 * 2, 2 ^ 3 // 3)
				local a, b, inf = -7, 2, math.huge
				print(a // b, b // a, a // 0, b // inf, a // 3, '9' // b)
				local c = -4 c //= -0.5
				local m = setmetatable({}, { __idiv = function(l, r) return type(l) .. type(r) end })
				print(c, 1 // m)");

			Assert.IsTrue(double.IsNaN(NewScript().DoString("return 0 // 0").Number));
			Assert.IsTrue(double.IsNaN(NewScript().DoString("local z = 0 return z // z").Number));
			Assert.AreEqual("t:2: attempt to perform arithmetic on local 'q' (a nil value)", ErrorOf("local q\nreturn 1 // q"));
		}

		static readonly string[] s_Types =
		{
			"number", "number?", "{number}", "{}", "{read}", "{[string]: number, a: string; b: number?,}", "{read a: number, write [number]: any, read: any}",
			"() -> ()", "(number)", "(number)?", "(a: number, b: string?, ...any) -> ...any", "(number) -> (string) -> ()", "(number) -> string | nil",
			"((number) -> string) | nil", "<T>(T) -> T", "<T, U...>(T, U...) -> U...", "| \"a\" | 'b' | true | nil", "& {a: number} & {b: number}",
			"a.b<number>", "Foo<>", "Foo<number, (number, string), ...any, T...>", "Foo<Foo<number>>", "typeof(function() return 1 end)", "(number | string) & string",
		};

		static readonly string[] s_NoTypes =
		{
			"{a: number, number}", "{number, string}", "()", "(number, string)", "(...number)", "(a: number)", "(number,) -> ()", "<T>T", "1", "a.b.c", "typeof(x, y)",
			"number | string & nil", "?number", "", "function", "number...", "`a`", "(number -> number)",
		};

		[Lua52]
		[Test]
		public void Luau_Types_AreReadAsLuauReadsThem()
		{
			foreach (string type in s_Types)
			{
				Assert.AreEqual(3, NewScript().DoString("local x: " + type + " = 1 local y = 2 :: " + type + " return x + y").Number, type);
				Assert.AreEqual(1, NewScript().DoString("type A = " + type + "\nexport type B<T, U... = ...number> = {T}\nreturn (function<T>(x: T, ...: " + type + "): " + type + " return x end)(1)").Number, type);
			}

			foreach (string type in s_NoTypes)
				Assert.Throws<SyntaxErrorException>(() => NewScript().LoadString("local x: " + type + " = 1"), type);
		}

		[Lua52]
		[Test]
		public void Luau_Types_LeaveLabelsAndLambdasAlone()
		{
			Prints("3 6\n1", @"
				local i = 0
				::top::
				i += 1
				local copy = i ::here::
				if i < 3 then goto top end
				local double = |x| x * 2
				print(i, double(i))
				local function f() return 1, 2 end
				print(f() :: any)");
		}

		// typeof(...) never runs, so the function in it adds no line to stop at.
		[Test]
		public void Luau_Types_AddNoBreakpointLines()
		{
			var debugger = new StepDebugger();
			Script script = NewScript();
			script.AttachDebugger(debugger);
			script.LoadString("local a = 1\nlocal b: typeof(function()\nreturn 1\nend) = 2");
			Assert.AreEqual("1,2", string.Join(",", debugger.Service.GetBreakpointLines(debugger.Source).Select(l => l.ToString()).ToArray()));
		}

		// Only a dump with an opcode of its own has a format of its own.
		[Lua52]
		[Test]
		public void Luau_Dump_SaysSoOnlyWithItsOwnOpcodes()
		{
			Assert.AreEqual(Luau | Locations, DumpFlags("for k, v in pairs({}) do end", true));
			Assert.AreEqual(Locations, DumpFlags("local x: number = 0b11 x += 1_0 for i = 1, 2 do if i == x then continue end end return if x then `a` else 4 // 2", true));
			Assert.AreEqual(Luau | Locations, DumpFlags("local x = 1 return x // 2", true));
			Assert.AreEqual(Luau | Locations, DumpFlags("local x = 1 return `{x}`", true));
			Assert.AreEqual(Luau, DumpFlags("local x = 1 return function() x //= 2 end", false));
		}

		// The flags of a dump (the byte after its version), without the one of Lua 5.5.
		const int Locations = 1, Luau = 2;

		static int DumpFlags(string code, bool locations)
		{
			Script script = NewScript();
			var dump = new MemoryStream();
			script.Dump(script.LoadString(code), dump, locations);
			dump.Position = 0;
int flags = dump.ToArray()[11] & ~(4 | 8); // without the marks of Lua 5.5 and of register code

			// A Script without the option loads what its own compiler could have written.
			if ((flags & Luau) == 0)
				Assert.AreEqual(DataType.Function, new Script().LoadStream(dump).Type);
			else
				StringAssert.Contains("the chunk was compiled with Luau syntax", Assert.Throws<SyntaxErrorException>(() => new Script().LoadStream(dump)).Message);

			return flags;
		}

		// Code of Lua 5.2 compiles to the same instructions and locations with the option, but for its generic for loops.
		[Lua52]
		[Test]
		public void Luau_Option_ChangesNothingForLua52()
		{
			const string code = @"
				local t = { a = 1, continue = 2, [3] = '`{x}`' }
				local type, x = type, 10 - -1
				for i = 1, 3 do if i == 2 then goto next end t.a = t.a + i * 2 / 4 % 5 ^ 1 ::next:: end
				repeat local done = t.a > 1 until done
				function t.f(...) return select('#', ...) .. '..' .. 0x1F end
				function t:g() return self.continue end
				return t.f(1, 2), t:g(), type(t), x, #t, -x ^ 2, not x == nil, |a, b| a + b";

			var dumps = new List<string>();

			foreach (LuauFeatures features in new LuauFeatures[] { LuauFeatures.None, LuauFeatures.All })
			{
				Script script = new Script();
				script.Options.LuauFeatures = features;
				var dump = new MemoryStream();
				script.Dump(script.LoadString(code), dump);
				dumps.Add(Convert.ToBase64String(dump.ToArray()));
			}

			Assert.AreEqual(dumps[0], dumps[1]);
		}

		[Lua52]
		[Test]
		public void Luau_Option_HoldsForLoadAndDynamicExpressions()
		{
			Script script = NewScript();
			script.Globals["n"] = 7;
			Assert.AreEqual(3, script.DoString("return load('local x = n x //= 2 return x')()").Number);
			Assert.AreEqual("odd 3", script.CreateDynamicExpression("`{if n % 2 == 1 then 'odd' else 'even'} {n // 0b10 :: number}`").Evaluate().String);

			// A dynamic expression runs no metamethods.
			script.DoString("plain = {} T = setmetatable({}, { __tostring = function() return 'T' end })");
			StringAssert.StartsWith("table: ", script.CreateDynamicExpression("`{plain}`").Evaluate().String);
			Assert.Throws<DynamicExpressionException>(() => script.CreateDynamicExpression("`{T}`").Evaluate());

			script.Options.LuauFeatures = LuauFeatures.None;
			Assert.Throws<SyntaxErrorException>(() => script.CreateDynamicExpression("n // 2"));
			Assert.AreEqual(LuauFeatures.None, new Script().Options.LuauFeatures);
		}

		[Lua52]
		[Test]
		public void Luau_NestedSyntaxIsLimited()
		{
			foreach (string[] nested in new string[][] {
				new string[] { "local x: ", "{", "number", "}" },
				new string[] { "local x: ", "(", "number", ")" },
				new string[] { "local x: ", "() -> ", "number", "" },
				new string[] { "local x: ", "Foo<", "number", ">" },
				new string[] { "return ", "`{", "1", "}`" },
				new string[] { "return ", "if 1 then 2 else ", "1", "" } })
			{
				Func<int, string> code = n => nested[0] + string.Concat(Enumerable.Repeat(nested[1], n).ToArray()) + nested[2] + string.Concat(Enumerable.Repeat(nested[3], n).ToArray());

				NewScript().DoString(code(50));
				string message = Assert.Throws<SyntaxErrorException>(() => NewScript().LoadString(code(100000))).Message;
				Assert.AreEqual("chunk has too many syntax levels", message);
			}
		}

		public class Named
		{
			public override string ToString() { return new string('n', 20); } // a new string each time
		}

		[Test]
		public void Luau_LimitsStopTheNewSyntax()
		{
			// The work of long strings counts, so 10,000 of them do not run between two looks at the clock.
			int calls = 0;
			Script script = NewScript();
			script.Options.InterruptHandler = executed => ++calls > 50;
			Assert.Throws<ScriptInterruptedException>(() => script.DoString("local s = string.rep('x', 100000) while true do local r = `{s}{s}` end"));

			script = NewScript();
			script.Options.InterruptHandler = executed => executed >= 100000;
			Assert.Throws<ScriptInterruptedException>(() => script.DoString("for i = 1, 1e9 do if i // 2 then continue end end"));
			Assert.Throws<ScriptInterruptedException>(() => script.DoString("local n = 0 repeat n += 1 continue until false"));

			script = NewScript();
			script.MemoryLimit = 1000000;
			string message = Assert.Throws<ScriptRuntimeException>(() => script.DoString("local s = 'x' while true do s = `{s}{s}` end")).Message;
			Assert.AreEqual("not enough memory", message);
			message = Assert.Throws<ScriptRuntimeException>(() => script.DoString("local s = 'x' while true do s ..= s end")).Message;
			Assert.AreEqual("not enough memory", message);

			// The text of one value alone is a new string too. The table without the strings has room.
			const string fill = "local t = {} for i = 1, 40000 do t[(i - 1) % 16000 + 1] = ";
			script = NewScript();
			script.MemoryLimit = 1000000;
			script.DoString(fill + "true end");

			UserData.RegisterType<Named>();
			foreach (string value in new string[] { "i + 0.123456789", "({})", "function() end", "object" })
			{
				script = NewScript();
				script.Globals["object"] = new Named();
				script.MemoryLimit = 1000000;
				message = Assert.Throws<ScriptRuntimeException>(() => script.DoString(fill + "`{" + value + "}` end")).Message;
				Assert.AreEqual("not enough memory", message);
			}

			script = NewScript();
			message = Assert.Throws<ScriptRuntimeException>(() => script.DoString("local s = string.rep('x', 2 ^ 20) local t = {} s = `{s}{s}{s}{s}` s = `{s}{s}{s}{s}` s = `{s}{s}{s}{s}` for i = 1, 40 do t[i] = '{s}' end return load('local s = ... return `' .. table.concat(t) .. '`')(s)")).Message;
			Assert.AreEqual("string length overflow", message);
		}

		[Test]
		public void Luau_AMetamethodThatNestsEndsWithAnError()
		{
			Assert.AreEqual("t:2: C stack overflow", ErrorOf("local t = {} setmetatable(t, { __tostring = function(v)\nreturn `{v}!`\nend })\nreturn `{t}`"));
		}

		sealed class StepDebugger : IDebugger
		{
			public List<int> Lines = new List<int>();
			public DebugService Service;
			public SourceCode Source;
			public DebuggerAction.ActionType Action = DebuggerAction.ActionType.StepIn;

			public DebuggerCaps GetDebuggerCaps() { return DebuggerCaps.CanDebugSourceCode | DebuggerCaps.HasLineBasedBreakpoints; }
			public void SetDebugService(DebugService debugService) { Service = debugService; }
			public void SetSourceCode(SourceCode sourceCode) { Source = sourceCode; }
			public void SetByteCode(string[] byteCode) { }
			public bool IsPauseRequested() { return false; }
			public bool SignalRuntimeException(ScriptRuntimeException ex) { return false; }
			public void SignalExecutionEnded() { }
			public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { }
			public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); }
			public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }

			public DebuggerAction GetAction(int ip, SourceRef sourceref)
			{
				Lines.Add(sourceref.FromLine);
				return new DebuggerAction() { Action = Action };
			}
		}

		const string Stepped =
			"local n, s = 0, ''\n" +      // 1
			"for i = 1, 2 do\n" +         // 2
			"  if i == 1 then\n" +        // 3
			"    continue\n" +            // 4
			"  end\n" +                   // 5, where an if that ran ends
			"  n += i\n" +                // 6
			"  s ..= `{\n" +              // 7
			"    n // 2}`\n" +            // 8
			"end\n" +                     // 9
			"type A = number\n" +         // 10
			"return if n > 1 then s else\n" + // 11
			"  'none'\n";                 // 12

		[Test]
		public void Luau_Debugger_StepsAndStopsOnTheNewStatements()
		{
			var debugger = new StepDebugger();
			Script script = NewScript();
			script.AttachDebugger(debugger);
			Assert.AreEqual("1", script.DoString(Stepped).String);
			Assert.AreEqual("1,2,3,4,9,3,6,7,9,11", string.Join(",", debugger.Lines.Select(l => l.ToString()).ToArray()));

			debugger = new StepDebugger() { Action = DebuggerAction.ActionType.Run };
			script = NewScript();
			script.AttachDebugger(debugger);
			DynValue chunk = script.LoadString(Stepped);
			debugger.Service.ResetBreakPoints(debugger.Source, new Dictionary<int, DynamicExpression>()
			{
				{ 4, script.CreateDynamicExpression("i // 1 == 1") }, { 6, null }, { 11, null },
			});
			Assert.AreEqual("1", script.Call(chunk).String);
			debugger.Lines.RemoveAt(0); // where a debugger that was just attached stops
			Assert.AreEqual("4,6,11", string.Join(",", debugger.Lines.Select(l => l.ToString()).ToArray()));
		}
	}
}
