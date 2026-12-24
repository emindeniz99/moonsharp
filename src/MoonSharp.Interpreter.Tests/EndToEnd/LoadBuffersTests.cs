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
	}
}
