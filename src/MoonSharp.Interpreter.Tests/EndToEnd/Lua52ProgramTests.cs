using System.IO;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Differences that random programs showed between MoonSharp and Lua 5.2.4, each cut down to a few lines
	/// (docs/research/2026-12-23-lua52-random-programs.md). Every expected value is what lua5.2 prints for the same script, unless a comment says otherwise. Each
	/// script also runs from its bytecode.
	/// </summary>
	[TestFixture]
	[Lua52]
	public class Lua52ProgramTests
	{
		static void Check(string expected, string code, bool luaErrorLocations = false)
		{
			// put(...) writes its arguments, L(n, ...) writes n and gives the other arguments.
			const string prelude = @"
				local out = {}
				local function put(...)
					local t = table.pack(...)
					for i = 1, t.n do t[i] = tostring(t[i]) end
					out[#out + 1] = table.concat(t, ' ')
				end
				local function L(n, ...) out[#out + 1] = n return ... end
				";

			foreach (bool bytecode in new[] { false, true })
			{
				Script script = new Script(CoreModules.Preset_Complete);
				script.Options.UseLuaErrorLocations = luaErrorLocations;
				DynValue chunk = script.LoadString(prelude + code + "\nreturn table.concat(out, '|')", null, "t");

				if (bytecode)
				{
					using (MemoryStream dump = new MemoryStream())
					{
						script.Dump(chunk, dump);
						dump.Position = 0;
						script = new Script(CoreModules.Preset_Complete);
						script.Options.UseLuaErrorLocations = luaErrorLocations;
						chunk = script.LoadStream(dump, null, "t");
					}
				}

				Assert.AreEqual(expected, script.Call(chunk).String, bytecode ? "from bytecode" : "from source");
			}
		}

		// The closure that 'function t.f() end' made stayed on the value stack. A for loop around it then read that
		// value as its own and ended early; a while loop grew the stack until it overflowed.
		[Test]
		public void FunctionStatement_OfATableField_LeavesNothingOnTheStack()
		{
			Check("1|2|3|1 a|2 b|30|8", @"
				local t = { u = {} }
				for i = 1, 3 do function t.f() return i end put(t.f()) end
				for i, v in ipairs { 'a', 'b' } do function t.u:m() return self, v end put(i, select(2, t.u:m())) end
				local s = 0
				for i = 1, 3 do for j = 1, 4 do function t.g() end function t:h() end s = s + j end end
				put(s)
				local log = setmetatable({}, { __newindex = function(_, k) s = s + 1 end })
				s = 5
				for i = 1, 3 do function log.f() end end
				put(s)");
		}

		// A block entered again by a goto back to a label kept the captured locals of the last round, so every
		// closure saw the last value.
		[Test]
		public void Goto_BackToALabel_GivesClosuresFreshLocals()
		{
			Check("2 4 6|11 11 12|1 1", @"
				local n, fs = 0, {}
				::top::
				n = n + 1
				local z = n * 2
				fs[n] = function() return z end
				if n < 3 then goto top end
				put(fs[1](), fs[2](), fs[3]())
				do
					local i, gs = 0, {}
					local shared = 10
					::again::
					i = i + 1
					local own = shared
					gs[i] = function(d) shared = shared + d own = own + d return own end
					if i < 2 then goto again end
					put(gs[1](1), gs[2](1), shared)
				end
				local i = 0
				local ids = {}
				::loop:: do
					i = i + 1
					local v
					ids[i] = function() v = (v or 0) + 1 return v end
					if i < 2 then goto loop end
				end
				put(ids[1](), ids[2]())");
		}

		// C# calls the function, so level 2 has no position: the message stays the empty string.
		[Test]
		public void Error_WithAnEmptyMessageAndNoPosition_StaysEmpty()
		{
			Check("[]|[t:11: ]", @"
				local function text(...) return '[' .. select(2, ...) .. ']' end
				put(text(pcall(function() error('', 2) end))) put(text(pcall(function() error('') end)))", true);
		}

		// The named fields of a constructor were evaluated before all the positional ones.
		[Test]
		public void TableConstructor_EvaluatesFieldsAsWritten()
		{
			Check("a|b|1 2|c|k|v|d|3 5 4|1 2 3|e|f|3 4", @"
				local t = { L('a', 1), x = L('b', 2) } put(t[1], t.x)
				t = { L('c', 3), [L('k', 'key')] = L('v', 4), L('d', 5) } put(t[1], t[2], t.key)
				local n = 0
				local function nxt() n = n + 1 return n end
				t = { nxt(), x = nxt(), nxt() } put(t[1], t.x, t[2])
				t = { x = L('e', 3), L('f', 4) } put(t.x, t[1])");
		}

		// pairs of a constructor's table gives the named fields first, whichever way it is compiled.
		[Test]
		public void TableConstructor_WithCalls_KeepsTheOrderOfPairs()
		{
			Check("x b 1 2 3 #3", @"
				local keys = {}
				local t = { L('', 1), x = L('', 2), 2, b = 3, L('', 4) }
				out = {}
				for k in pairs(t) do keys[#keys + 1] = tostring(k) end
				put(table.concat(keys, ' '), '#' .. #t)");
		}

		// A numeric for evaluated its limit and step before its start.
		[Test]
		public void NumericFor_EvaluatesStartLimitStep()
		{
			Check("a|b|c|1 3|1 2 3|d|e|'for' initial value must be a number", @"
				local r = {} for i = L('a', 1), L('b', 4), L('c', 2) do r[#r + 1] = i end put(table.concat(r, ' '))
				local n = 0 local function nxt() n = n + 1 return n end
				r = {} for i = nxt(), n + 2 do r[#r + 1] = i end put(table.concat(r, ' '))
				put((select(2, pcall(function() for i = L('d', 'x'), L('e', {}) do end end)):gsub('^.-: ', '')))", true);
		}

		// A last call that returned nothing took the value before it as the last one.
		[Test]
		public void Arguments_BeforeACallWithoutValues()
		{
			Check("1 nil|1 5|2 1|1 1", @"
				local function none() end
				local function two() return 5, 6 end
				local function count(...) return select('#', ...), (...) end
				put(count(none(), none())) put(count(two(), none()))
				put(count(1, none(), none()))
				local o = {} function o:m(...) return count(...) end
				put(o:m(1, none()))");
		}

		[Test]
		public void Return_BeforeACallWithoutValues()
		{
			Check("1 5|1 nil|2 5 nil|3 1 5 5", @"
				local function none() end
				local function two() return 5, 6 end
				local function count(...) return select('#', ...), ... end
				put(count((function() return two(), none() end)()))
				put(count((function(...) return none(), ... end)()))
				put(count((function(...) return two(), none(), ... end)()))
				put(count((function() return 1, two(), (two()) end)()))");
		}

		// #{ nil, 2, f() }: a last f() that returns nothing is not one more element.
		[Test]
		public void TableConstructor_LastCallWithoutValues_AddsNothingToTheLength()
		{
			Check("2|0|2|nil 2", @"
				local function none() end
				local function va(...) return { nil, 2, ... } end
				put(#{ nil, 2, none() }) put(#{ none() }) put(#va())
				put(table.unpack({ nil, 2, none() }))");
		}

		// [f()] = v with an f that returns two values made the pair itself the key.
		[Test]
		public void TableConstructor_KeyIsTheFirstValueOfACall()
		{
			Check("v string|false t:14: table index is nil", @"
				local function two() return 'k', 2 end
				local function none() end
				local t = { [two()] = 'v' }
				put(t.k, type((next(t))))
				put(pcall(function() return { [none()] = 1 } end))", true);
		}

		// __call = the table itself recursed on the C# stack until the process ended.
		[Test]
		public void Call_OfATableWhoseCallMetamethodIsItself_IsAnError()
		{
			Check("false t:12: attempt to call upvalue 'a' (a table value)|false attempt to call a table value|false", @"
				local a = {} setmetatable(a, { __call = a })
				local b, c = {}, {} setmetatable(b, { __call = c }) setmetatable(c, { __call = b })
				put(pcall(function() a() end)) put(pcall(b)) put((pcall(function() return b(1) + 1 end)))", true);
		}

		// The error was about the __call value, "attempt to call a number value", and had no position.
		[Test]
		public void Call_OfATableWhoseCallMetamethodIsNoFunction_NamesTheTable()
		{
			Check("false t:11: attempt to call upvalue 'a' (a table value)|false t:12: attempt to call field 'x' (a table value)"
				+ "|false t:13: attempt to call method 'x' (a table value)|false attempt to call a table value", @"
				local a, b = setmetatable({}, { __call = 5 }), setmetatable({}, { __call = {} }) local t = { x = b }
				put(pcall(function() a() end))
				put(pcall(function() return t.x(1, 2) end))
				put(pcall(function() return (t:x(a)) end))
				put(pcall(b))", true);
		}

		// Any '=' before a '[' started a long comment: "unfinished long comment".
		[Test]
		public void Comment_ThatStartsWithAnEqualsSign_EndsWithItsLine()
		{
			Check("1|2|3|4", @"
				--=[ section ]=--
				put(1)
				--=[[
				put(2)
				--==[=[ a
				put(3) --[==[ ]=]
				]] ]==] put(4)");
		}

		// The library's calls of a value with __call looped forever or raised a NullReferenceException.
		[Test]
		public void LibraryCall_OfAValueWithCallMetamethod()
		{
			Check("called 7|false|false", @"
				local called = setmetatable({}, { __call = function(self, v) return 'called ' .. v.n end })
				put(string.format('%s', setmetatable({ n = 7 }, { __tostring = called })))
				put((pcall(string.format, '%s', setmetatable({}, { __tostring = 5 }))))
				local loop = {} setmetatable(loop, { __call = loop })
				put((pcall(string.format, '%s', setmetatable({}, { __tostring = loop }))))");
		}

		// The message had the debug text of the token: near 'Op_Assignment     - 1:7-1:8    - '=''. Lua says
		// "syntax error near '='".
		[Test]
		public void SyntaxError_OfAValueThatIsNoTarget_NamesTheToken()
		{
			Check("t:1: unexpected symbol near '=' - not a l-value|t:1: unexpected symbol near 'end' - not a l-value", @"
				put((select(2, load('a, (b) = 1', '=t')))) put((select(2, load('do (a) end', '=t'))))", true);
		}
	}
}
