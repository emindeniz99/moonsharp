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
	}
}
