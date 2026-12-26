using System;
using System.IO;
using System.Threading;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// A load keeps the locals of a block, the operands of an expression and the items of a list in buffers
	/// instead of an object each. The programs give what Lua 5.2.4 and Lua 5.5.1 print for them.
	/// </summary>
	[TestFixture]
	public class LoadBuffersTests
	{
		static void Check(string code, string lua52, string lua55)
		{
			Script script = new Script(CoreModules.Preset_Complete);
			Assert.AreEqual(script.DoString("return math.type ~= nil").Boolean ? lua55 : lua52, script.DoString(code).String);
		}

		[EveryLuaVersion]
		[Test]
		public void Load_LocalsOfABlockByNameAndInOrder()
		{
			const string expected = "9 29 1111 1018 2 24 11 0 1 12 12 2 7 3 3 2 1 11 21 6 6 120 6 true nil";
			Check(@"
				local out = {}
				local function put(...) for i = 1, select('#', ...) do out[#out + 1] = tostring((select(i, ...))) end end
				-- more locals in one block than are compared one by one, with later ones of earlier names
				local a1, a2, a3, a4, a5, a6, a7, a8 = 1, 2, 3, 4, 5, 6, 7, 8
				local first = function() return a1 + a8 end
				local a1 = a1 + 10
				local b1, b2, b3, b4, b5, b6, b7, b8 = 11, 12, 13, 14, 15, 16, 17, 18
				local second = function() return a1 + b8 end
				local a1 = a1 + 100
				local c1, c2, c3, c4 = 21, 22, 23, 24
				local b8 = b8 + 1000
				local a1 = a1 + 1000
				put(first(), second(), a1, b8, a2, c4, b1)
				-- one name defined again and again: each function keeps its own
				local fs = {}
				local v = 0
				fs[1] = function() return v end
				local v = v + 1
				fs[2] = function() return v end
				local v = v + 1
				fs[3] = function() v = v + 10 return v end
				put(fs[1](), fs[2](), fs[3](), v)
				-- two parameters of one name, and a method with a parameter self
				local function two(p, p) return p end
				local t = {}
				function t:m(self) return self end
				put(two(1, 2), t:m(7), (function(x, y, x) return x end)(1, 2, 3))
				-- blocks inside blocks, each with its locals, and a local of the name in a loop
				do local n = 1 do local n = n + 1 do local n = n + 1 put(n) end put(n) end put(n) end
				for i = 1, 2 do local i = i * 10 local i = i + 1 put(i) end
				for k, k2 in pairs({ 5 }) do local k = k + k2 put(k) end
				-- a local function sees itself, a local does not see itself
				local function fact(n) return n < 2 and 1 or n * fact(n - 1) end
				local g = 5
				do local g = g + 1 put(g, fact(5)) end
				-- a label and goto with locals after them
				do
				  local i = 0
				  ::top::
				  i = i + 1
				  if i < 3 then goto top end
				  local after = i * 2
				  put(after)
				end
				put(load(""goto done; local x = 1; ::done:: return x"") == nil)
				put((load(""do goto done end local x = 1 ::done:: return 5"")))
				return table.concat(out, ' ')", expected, expected);
		}

		// Tree.NameTable knows a name of up to sixteen ASCII characters by two numbers, and any other by its characters.
		[EveryLuaVersion]
		[Test]
		public void Load_NamesThatDifferInOneCharacter()
		{
			var names = new System.Collections.Generic.List<string>();

			// Each length up to 20, each place in it, with a letter of ASCII, another letter and a digit there.
			for (int length = 1; length <= 20; length++)
			{
				string name = "and_whileandlocalend".Substring(0, length);
				names.Add(name == "and" ? "an" + "D" : name);

				for (int place = 0; place < length; place++)
				{
					names.Add(name.Substring(0, place) + "Q" + name.Substring(place + 1));
					names.Add(name.Substring(0, place) + "\u00fc" + name.Substring(place + 1));

					if (place > 0)
						names.Add(name.Substring(0, place) + "7" + name.Substring(place + 1));
				}
			}

			// Two names are compared only when they meet in one chain, and the secret of the hash places them anew in each run. So there
			// are so many with the same first eight characters, and so many of one length above sixteen, that some always meet.
			for (int k = 1000; k < 1400; k++)
			{
				names.Add("and_whil" + k);
				names.Add("and_whileandlocalend" + k);
			}

			var code = new System.Text.StringBuilder("local t = {} ");

			for (int k = 0; k < names.Count; k++)
				code.Append("t.").Append(names[k]).Append(k % 2 == 0 ? " = " : "\n= ").Append(k).Append(' ');

			Script script = new Script(CoreModules.Preset_Complete);
			Table t = script.DoString(code + "return t").Table;

			for (int k = 0; k < names.Count; k++)
				Assert.AreEqual(k, t.Get(names[k]).Number, names[k]);

			// The words of the language, beside names that begin or end with them.
			Assert.AreEqual("1 2 3 4 5", script.DoString(@"local andy, localend, functional, whiled, xnil = 1, 2, 3, 4, 5
				while true do if not nil and andy then break end end
				return table.concat({ andy, localend, functional, whiled, xnil }, ' ')").String);
		}

		// The lexer has a byte for each character, which says of one that is not ASCII only that it is none.
		[EveryLuaVersion]
		[Test]
		public void Load_TextsWithCharactersThatAreNotAscii()
		{
			// Longer than the parts in which a text is looked at (SourceText.ToBytes), with one in the first, the last or no part.
			foreach (int before in new[] { 0, 30, 5000, 20000 })
			{
				string code = new string(' ', before) + "\n" + "local g\u00fcn, s = 5, '\u011f\ud83d\ude00\u20ac' --\u00a0\u2028 end\n\u00a0return g\u00fcn .. s .. [[\u00e4\r\n]]" + new string(' ', 9000);
				Script script = new Script(CoreModules.Preset_Complete);
				DynValue f = script.LoadString(code);
				Assert.AreEqual("5\u011f\ud83d\ude00\u20ac\u00e4\n", script.Call(f).String);
				Assert.AreEqual(code, script.GetSourceCode(script.SourceCodeCount - 1).Code);
				Assert.AreEqual("5\u011f", script.DoString("\ufeff" + "local g\u00fcn = 5 return g\u00fcn .. '\u011f'").String); // with a mark of the byte order

				SyntaxErrorException e = Assert.Throws<SyntaxErrorException>(() => script.LoadString("local \u00fc = 1\n\u20ac = 2", null, "c"));
				Assert.AreEqual("c:(2,0): unexpected symbol near '\u20ac'", e.DecoratedMessage);
			}
		}

		[EveryLuaVersion]
		[Test]
		public void Load_NumeralsWithAFraction()
		{
			Script script = new Script(CoreModules.Preset_Complete);
			Assert.AreEqual(0.5 + 12.75 + 7 + 0.25 + 1500 + 3 + 0.125, script.DoString("return 0.5 + 12.75 + 7. + .25 + 1.5e3 + 3 + 0x.2").Number);
			Assert.AreEqual("3x", script.DoString("local x = 'x' return 3 ..x").String);

			foreach (string wrong in new[] { "return 1..2", "return 1.5.2", "return 1.2.", "return 0.5e" })
				Assert.Throws<SyntaxErrorException>(() => script.LoadString(wrong), wrong);
		}

		[EveryLuaVersion]
		[Test]
		public void Load_OperatorChainsKeepTheirOrder()
		{
			Check(@"
				local out = {}
				local function put(...) for i = 1, select('#', ...) do out[#out + 1] = tostring((select(i, ...))) end end
				local a, b, c, d = 2, 3, 4, 5
				put(a + b * c - d, (a + b) * (c - d), a - b - c, 2 ^ 3 ^ 2, -a ^ 2, a .. b .. c, a + b .. c * d)
				put(a < b == true, a + b < c * d and ""y"" or ""n"", not (a == b) and a ~= b, 1 .. 2 == ""12"", a * b + c * d - a * (b + c * (d - a)))
				put(a + b > c, a + b >= c + 1, a - b <= -1, ""x"" .. a + b, 7 % 3 * 2, 7 - 3 % 2, 2 * 3 ^ 2, 2 ^ -1)
				put(nil or false, false or nil, nil and 1, 1 and nil, 1 and 2 or 3, nil and 2 or 3, 1 or error(""no""), false and error(""no""))
				put(a * b * c * d, a - (b - (c - d)), ((a)), (a + b), a + (b), (a) + b)
				local parts = {}
				for i = 1, 300 do parts[i] = ""1"" end
				put(load(""return "" .. table.concat(parts, "" + ""))(), #load(""return '"" .. table.concat(parts, ""' .. '"", 1, 150) .. ""'"")())
				put(load(""return "" .. table.concat(parts, "" - ""))(), load(""return 2 ^ 1 ^ 1 ^ 1 ^ 1 ^ 1 ^ 1 ^ 1 ^ 1 ^ 3"")())
				local function f(x) return x, (x or 0) + 1 end
				put(f(1) + f(10), (f(1)), f(1) .. f(2), f(1) == f(1), f(1) or f(2), f(nil) == nil, #{f(1), f(1)})
				local m = setmetatable({}, { __add = function(x, y) return ""add"" end, __concat = function(x, y) return ""cat"" end, __lt = function() return true end })
				put(m + 1, 1 + m, m .. ""x"", ""x"" .. m .. ""y"", m < m, 1 + 2 .. m)
				return table.concat(out, ' ')",
				"9 -5 -5 512 -4 234 520 true y true true -4 true true true x5 2 6 18 0.5 false nil nil nil 2 3 1 false 120 -2 2 5 5 5 300 150 -298 2 11 1 12 true 1 true 3 add add cat xcat true cat",
				"9 -5 -5 512.0 -4.0 234 520 true y true true -4 true true true x5 2 6 18.0 0.5 false nil nil nil 2 3 1 false 120 -2 2 5 5 5 300 150 -298 2.0 11 1 12 true 1 true 3 add add cat xcat true cat");
		}

		[EveryLuaVersion]
		// The compiler lets go of a long stack of operators after the expression, and not while the one around it needs it.
		[Test]
		public void Load_AnOperandIsALongChain()
		{
			string chain = "a" + new string('.', 300).Replace(".", " + a");
			string code = "local a = 1 local function id(...) return ... end return 1000 + (" + chain + ") * 2 .. ' x' .. id(" + chain + ") .. 'y'";
			Check(code, "1602 x301y", "1602 x301y");
		}

		[Test]
		public void Load_ListsOfValuesTargetsAndStatements()
		{
			const string expected = "1 2 3 nil 1 nil nil 2 1 1 nil nil 1 2 3 2 1 2 20 nil 0 1 3 4 1 1 1 1 3 4 1 xxx 5 0 1 4 1 1 2 2 1 1 2 3";
			Check(@"
				local out = {}
				local function put(...) for i = 1, select('#', ...) do out[#out + 1] = tostring((select(i, ...))) end end
				local function three() return 1, 2, 3 end
				local function count(...) return select('#', ...) end
				local a, b, c, d = three()
				put(a, b, c, d)
				local e, f = 1
				put(e, f)
				local g
				put(g)
				a, b = b, a
				put(a, b)
				a, b, c = (three())
				put(a, b, c)
				local t = {}
				t.x, t.y, t[1] = three()
				put(t.x, t.y, t[1])
				t.x, t.y = t.y, t.x
				put(t.x, t.y)
				local i = 1
				i, t[i] = i + 1, 20
				put(i, t[1], t[2])
				put(count(), count(nil), count(three()), count(three(), three()), count((three())), count ""s"", count { 1 }, count [[long]])
				put(#{ three() }, #{ three(), three() }, #{ (three()) }, (""x""):rep(3), #(""x""):rep(3, "",""))
				local function r0() return end
				local function r1() return 1 end
				local function r2() return 1, three() end
				put(count(r0()), count(r1()), count(r2()))
				do end
				do ; end
				do local x = 1; ; ; put(x) end
				if a then elseif b then else end
				while false do end
				repeat local done = true until done
				for _ = 1, 0 do end
				local function nested() do do do return 1, 2 end end end end
				put(nested())
				local function args(...) local a, b = ... return b, a, ... end
				put(args(1, 2, 3))
				return table.concat(out, ' ')", expected, expected);
		}

		[EveryLuaVersion]
		[Test]
		public void Load_TableConstructorsWithBothKindsOfFields()
		{
			const string expected = "#0 1,2,3#3 a,b#0 1,10,2,3,4,5,a,b#5 1,2,3,4,a#4 123456 1,a#1 2 5 1,10,2,3,4,5,6,7,8,9,x1,x2,x3,x4,x5,x6#10 1,2#2 1,2#2 1,2,3#3 1,2#2 1,2,3,n#3";
			Check(@"
				local out = {}
				local function put(...) for i = 1, select('#', ...) do out[#out + 1] = tostring((select(i, ...))) end end
				local log = {}
				local function f(x) log[#log + 1] = x return x end
				local function show(t) local keys = {} for k in pairs(t) do keys[#keys + 1] = tostring(k) end table.sort(keys) return table.concat(keys, ',') .. '#' .. #t end
				put(show({}), show({ 1, 2, 3 }), show({ a = 1, b = 2 }), show({ 1, a = 2, 3, b = 4, 5, [10] = 6, 7; 8 }))
				put(show({ f(1), a = f(2), f(3), [f(4)] = f(5), f(6) }), table.concat(log, ''))
				put(show({ a = 1, a = 2, [1] = 9, 5 }), ({ a = 1, a = 2 }).a, ({ [1] = 9, 5 })[1])
				put(show({ 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, x1 = 1, x2 = 2, x3 = 3, x4 = 4, x5 = 5, x6 = 6 }))
				put(show({ { 1, { 2, a = { 3 } } }, { b = { c = { 4 } } } }), show(({ f = function() return { 1, 2 } end }).f()))
				put(show({ (function() return 1, 2, 3 end)() }), show({ (function() return 1, 2, 3 end)(), 10 }), show({ n = 1, (function() return 1, 2, 3 end)() }))
				return table.concat(out, ' ')", expected, expected);
		}

		[EveryLuaVersion]
		[Test]
		public void Load_ParametersAndFunctionStatements()
		{
			const string expected = "0 1 3 3 13 11 3 10 12 1 1 4 6 2 8 7 8 2 55 10";
			Check(@"
				local out = {}
				local function put(...) for i = 1, select('#', ...) do out[#out + 1] = tostring((select(i, ...))) end end
				local function none() return 0 end
				local function one(a) return a end
				local function dup(a, b, a) return a, b end
				local function dup3(a, a, a) return a end
				local function many(a, b, c, d, e, f, g, h, i, j, b, k, a) return a, b, c, j, k end
				local function va(a, ...) return a, select('#', ...), ... end
				local t = { v = 5 }
				function t.plain(a) return a end
				function t:method(a) return self.v + a end
				function t.sub() end
				t.inner = {}
				function t.inner.deep(a, b) return b, a end
				function t.inner:m(self) return self end
				put(none(), one(1), dup(1, 2, 3), dup3(1, 2, 3), many(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13))
				put(va(1), va(1, 2, 3), t.plain(4), t:method(1), t.inner.deep(1, 2), t.inner:m(8))
				local up = 1
				local function outer() local mid = 2 return function() local low = 3 return function() up = up + 1 return up + mid + low end end end
				put(outer()()(), outer()()(), (function(...) return select('#', ...) end)(nil, nil))
				local function rec(n) if n == 0 then return 0 end return n + rec(n - 1) end
				put(rec(10), (function(f, n) return f(n) end)(rec, 4))
				return table.concat(out, ' ')", expected, expected);
		}

		[EveryLuaVersion]
		[Test]
		public void Load_JumpsOfIfAndBreak()
		{
			const string expected = "one two three many a b c none yes else 6 8 10 5 3 25 2";
			Check(@"
				local out = {}
				local function put(...) for i = 1, select('#', ...) do out[#out + 1] = tostring((select(i, ...))) end end
				local function pick(n)
				  if n == 1 then return 'one' elseif n == 2 then return 'two' elseif n == 3 then local x = 'three' return x else return 'many' end
				end
				local function pick2(n) local r = 'none' if n == 1 then r = 'a' elseif n == 2 then r = 'b' elseif n == 3 then r = 'c' end return r end
				put(pick(1), pick(2), pick(3), pick(4), pick2(1), pick2(2), pick2(3), pick2(4))
				if false then put('no') end
				if true then put('yes') else put('no') end
				if nil then elseif false then else put('else') end
				local n = 0
				for i = 1, 10 do if i == 4 then break end n = n + i end
				put(n)
				for i = 1, 3 do for j = 1, 3 do if j == 2 then break end n = n + 1 end if i == 2 then break end end
				put(n)
				for k, v in ipairs({ 5, 6, 7 }) do if v == 6 then n = n + k break end end
				put(n)
				local w = 0
				while true do w = w + 1 if w > 2 then if w > 4 then break end end end
				put(w)
				repeat w = w - 1 if w == 3 then break end until w == 0
				put(w)
				for i = 1, 3 do local c = i while true do c = c + 1 if c > 5 then break end if c > 4 then break end end n = n + c end
				put(n)
				for i = 1, 2 do end
				while false do break end
				put((function() for i = 1, 3 do if i == 2 then return i end end end)())
				return table.concat(out, ' ')", expected, expected);
		}

		[EveryLuaVersion]
		[Test]
		public void Load_NamesAndSingleCharactersOfTheLexer()
		{
			Check(@"
				local out = {}
				local function put(...) for i = 1, select('#', ...) do out[#out + 1] = tostring((select(i, ...))) end end
				-- names of every length up to 17, the same ones again, and names that differ in one character
				local a, ab, abc, abcd, abcde, abcdef, abcdefg, abcdefgh = 1, 2, 3, 4, 5, 6, 7, 8
				local abcdefghi, abcdefghij, abcdefghijk, abcdefghijkl, abcdefghijklm = 9, 10, 11, 12, 13
				local abcdefghijklmn, abcdefghijklmno, abcdefghijklmnop, abcdefghijklmnopq = 14, 15, 16, 17
				local ba, abd, abce, bbcde, abcdeg, _a, a_, a1, A, aB, Ab = 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30
				put(a+ab+abc+abcd+abcde+abcdef+abcdefg+abcdefgh+abcdefghi+abcdefghij+abcdefghijk+abcdefghijkl+abcdefghijklm)
				put(abcdefghijklmn+abcdefghijklmno+abcdefghijklmnop+abcdefghijklmnopq, ba+abd+abce+bbcde+abcdeg+_a+a_+a1+A+aB+Ab)
				-- a reserved word inside a name, and names next to operators without a space
				local ends, iff, nilx, do_, notx, andor = 1, 2, 3, 4, 5, 6
				put(ends+iff+nilx+do_+notx+andor, a<ab, a>ab, a<=ab, a>=ab, a==ab, a~=ab, ab-a, ab*abc, abc/ab, abc%ab, ab^abc, -a, #""xyz"", not a)
				local t={a,ab;abc,[abcd]=abcde,x=abcdef}
				put(#t,t[4],t.x,t[""x""],(t).x,t[1]..t[2],a..ab..abc)
				local function v(...)return select('#',...),...end
				put(v(),v(a),(v(a,ab)))
				put(#[[long]],#[==[lo]]ng]==],""a\tb""==""a	b"",'q""'..'""q',0x10,1e2,.5,3 .. 4,3.5 ..'')
				-- comments of both kinds between tokens
				put(a--[[ in a line ]]+--[==[ over
				two lines ]==]ab-- to the end
				+abc)
				put(load(""return 1"")(),load(""return (1)"")(),load(""x=1 return x"")(),load(""return#'ab'"")(),load(""return 1--"")(),load(""return 2;"")(),load(""  "")==nil,load("""")==nil)
				put(load(""return 1\r\n+2\r+3\n\r+4"")(),load(""local a\rlocal b\r\na,b=1,2\nreturn a+b"")(),(select(2,load(""x=\n\n="")))~=nil)
				return table.concat(out, ' ')",
				"91 62 275 21 true false true false false true 1 6 1.5 1 8 -1 3 false 4 5 6 6 6 12 123 0 1 2 4 6 true q\"\"q 16 100 0.5 34 3.5 6 1 1 1 2 1 2 false false 10 3 true",
				"91 62 275 21 true false true false false true 1 6 1.5 1 8.0 -1 3 false 4 5 6 6 6 12 123 0 1 2 4 6 true q\"\"q 16 100.0 0.5 34 3.5 6 1 1 1 2 1 2 false false 10 3 true");
		}

		static readonly string[] s_Sources =
		{
			"return 1",
			"local t = { x = 1, y = 'long', [3] = 4.5 } function t.f(a, ...) t.x = a print(a, ...) return t end return t.f(t.x).y",
			"local s = 0 for i = 1, 10 do for k, v in pairs({ i }) do s = s + v end if s > 20 then break end end goto done do local a = s end ::done:: return s",
			"return function(a) return function(b) return function(c) x = a + b + c return x, a, b, c end end end",
			"--[[ only a comment ]] -- and a string\nreturn [[" + new string('x', 40000) + "]]",
			Many(1000),
			Many(200),
		};

		static string Many(int statements)
		{
			string code = "local t = {}\n";

			for (int i = 0; i < statements; i++)
				code += "t.a" + i + " = b" + i + "(t, 'c" + i + "', " + i + ".5)\n";

			return code;
		}

		static string DumpOf(string code)
		{
			Script script = new Script(CoreModules.Preset_Complete);

			using (MemoryStream stream = new MemoryStream())
			{
				script.Dump(script.LoadString(code, null, "same"), stream);
				return Convert.ToBase64String(stream.ToArray());
			}
		}

		// The arrays that a load fills go to the next one, which must find nothing in them.
		[EveryLuaVersion]
		[Test]
		public void Load_GivesTheSameCodeAfterAnyOtherLoad()
		{
			string[] expected = Array.ConvertAll(s_Sources, DumpOf);

			for (int i = 0; i < s_Sources.Length; i++)
			{
				for (int j = 0; j < s_Sources.Length; j++)
				{
					Assert.AreEqual(expected[i], DumpOf(s_Sources[i]), "source " + i);
					Assert.AreEqual(expected[j], DumpOf(s_Sources[j]), "source " + j + " after " + i);
				}

				Assert.Throws<SyntaxErrorException>(() => DumpOf(s_Sources[1] + " x ="));
			}
		}

		[Test]
		public void Load_OnThreadsAtTheSameTime()
		{
			string[] expected = Array.ConvertAll(s_Sources, DumpOf);
			string wrong = null;
			Thread[] threads = new Thread[4];

			for (int t = 0; t < threads.Length; t++)
			{
				int first = t;
				threads[t] = new Thread(() =>
				{
					for (int i = 0; i < 40; i++)
					{
						int source = (first + i) % s_Sources.Length;

						if (DumpOf(s_Sources[source]) != expected[source])
							wrong = "source " + source;
					}
				}, 1 << 20);
				threads[t].Start();
			}

			foreach (Thread thread in threads)
				thread.Join();

			Assert.IsNull(wrong);
		}

		// The blocks of a function that is parsed are used again by the functions after it.
		[Test]
		public void Load_ABlockKnowsNothingOfEarlierFunctions()
		{
			Script script = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
			script.Options.LuauFeatures = LuauFeatures.ContinueStatement;

			// Of a declaration of globals, a label, a loop, a closed variable, and more locals than are compared one by one.
			string[] before =
			{
				"local function a() global x; x = 1 do global y; y = 2 end end ",
				"local function a() global <const> *; do global <const> * end end ",
				"local function a() ::l:: do ::m:: end goto l end ",
				"local function a() repeat local q = 1 if q then continue end until true while true do break end end ",
				"local function a() local c <close> = nil do local d <close> = nil end end ",
				"local function a() local v1, v2, v3, v4, v5, v6, v7, v8, v9, v10, v11, v12, v13, v14, v15, v16, v17, v18, b end ",
			};

			foreach (string first in before)
			{
				Assert.AreEqual(12, script.DoString(first + "return (function() b = 5 do ::l:: ::m:: local v = 7 return b + v end end)()").Number, first);
				Assert.IsTrue(script.DoString(first + "return (function() return v1 == nil and q == nil end)()").Boolean, first);

				SyntaxErrorException e = Assert.Throws<SyntaxErrorException>(() => script.LoadString(first + "local function c() do break end end"), first);
				StringAssert.Contains("break", e.Message);
				Assert.Throws<SyntaxErrorException>(() => script.LoadString(first + "local function c() do goto l end end"), first);
				Assert.Throws<SyntaxErrorException>(() => script.LoadString(first + "local function c() do continue end end"), first);

				// A call in tail position leaves no frame, unless something is to be closed.
				Assert.AreEqual(300000, script.DoString(first + "local function c(n) do if n == 300000 then return n end return c(n + 1) end end return c(0)").Number, first);
			}
		}

		// Each use of an upvalue names the same symbol.
		[EveryLuaVersion]
		[Test]
		public void Load_AnUpvalueThatIsUsedOften()
		{
			const string expected = "7 9 16 25 16 25";
			Check(@"
				local a, b = 1, 2
				local function f() a = a + b a = a + b return function() a = a + b b = b + a return a, b end end
				local g = f()
				local out = { g() }
				out[3], out[4] = g()
				out[5], out[6] = a, b
				return table.concat(out, ' ')", expected, expected);
		}
	}
}
