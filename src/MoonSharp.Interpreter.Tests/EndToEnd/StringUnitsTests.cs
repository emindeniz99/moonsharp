using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// string.byte, string.unicode and string.char with characters above 255: a Lua 5.5 script gets the UTF-16 units, a Lua 5.2
	/// script the 63 that it always got, because games have hashes made of it in their saved data.
	/// </summary>
	[TestFixture]
	public class StringUnitsTests
	{
		static string Run(LuaVersion version, string code)
		{
			Script s = new Script(CoreModules.Preset_Complete, version).AllowingDumps();
			return s.DoString(code).ToPrintString(s);
		}

		// A call that is fused, one through a local, a range, one as an argument, a method in pcall, more than fit on the stack.
		const string Bytes = @"
			local s, byte = 'a€上😀', string.byte
			local out = { s:byte(2), byte(s, 3), byte(s, -1), (select(2, s:byte(1, 2))), select(2, pcall(s.byte, s, 2)) }
			local many = { ('€'):rep(300):byte(1, 200) }
			local packed = table.pack(('€'):rep(300):byte(1, -1))
			return table.concat(out, ' ') .. ' ' .. many[200] .. ' ' .. packed.n .. ' ' .. packed[300]";

		[Test]
		public void StringUnits_ByteGivesTheUnitInLua55()
		{
			Assert.AreEqual("8364 19978 56832 8364 8364 8364 300 8364", Run(LuaVersion.Lua55, Bytes));
		}

		[Test]
		public void StringUnits_ByteGives63InLua52()
		{
			Assert.AreEqual("63 63 63 63 63 63 300 63", Run(LuaVersion.Lua52, Bytes));
		}

		[Test]
		public void StringUnits_CharOfByteIsTheText()
		{
			Assert.AreEqual("true\ttrue\ttrue\tfalse\tfalse", Run(LuaVersion.Lua55, @"
				local s = 'a\0é€上😀\u{FFFF}'
				local one = {}
				for i = 1, #s do one[i] = string.char(s:byte(i)) end
				local bytes = string.char(0, 127, 128, 255)
				return string.char(s:byte(1, -1)) == s, table.concat(one) == s, string.char(bytes:byte(1, -1)) == bytes,
					(pcall(string.char, 65536)), (pcall(string.char, -1))"));
		}

		[Test]
		public void StringUnits_UnicodeGivesIntegersInLua55()
		{
			const string code = "local a, b = string.unicode('€x', 1, 2) return string.unicode('€'), a, b, (table.pack(string.unicode(('€'):rep(300), 1, -1))[300])";
			Assert.AreEqual("8364\t8364\t120\t8364", Run(LuaVersion.Lua55, code));
			Assert.AreEqual("8364\t8364\t120\t8364", Run(LuaVersion.Lua52, code));
		}

		[Test]
		public void StringUnits_UnpackRefusesTextThatIsNoBytes()
		{
			Assert.AreEqual("bad argument #2 to 'string.unpack' (contains a character above 255 at position 2)\tfalse\tfalse\t255\t€", Run(LuaVersion.Lua55, @"
				local _, message = pcall(string.unpack, 'BB', 'a€')
				return message, (pcall(string.unpack, '<d', 'abc€efgh')), (pcall(string.unpack, 'i16', ('\0'):rep(15) .. '€')),
					(string.unpack('B', '\xFF')), (string.unpack('z', string.pack('z', '€')))"));
		}

		// A binary file wrote the low byte of the character. A Lua 5.2 script still does.
		[Test]
		public void StringUnits_ABinaryFileRefusesTextThatIsNoBytes()
		{
			// Unity's platform has no io module.
			if ((Script.GlobalOptions.Platform.FilterSupportedCoreModules(CoreModules.IO) & CoreModules.IO) == 0)
				return;

			string name = System.IO.Path.GetTempFileName();

			try
			{
				string code = @"
					local f = io.open([[" + name + @"]], 'wb')
					f:write('\xFF', 1)
					local ok, message = pcall(f.write, f, 'ok', 'a€')
					f:close()
					f = io.open([[" + name + @"]], 'rb')
					local text = f:read('*a')
					f:close()
					return ok, ok or message, #text";
				Assert.AreEqual("false\tbad argument #2 to 'write' (contains a character above 255 at position 2)\t4", Run(LuaVersion.Lua55, code));
				Assert.AreEqual("true\ttrue\t6", Run(LuaVersion.Lua52, code));
				Assert.AreEqual("€", Run(LuaVersion.Lua55, "local f = io.open([[" + name + "]], 'w') f:write('€') f:close() f = io.open([[" + name + "]]) local s = f:read('a') f:close() return s"));
			}
			finally
			{
				System.IO.File.Delete(name);
			}
		}

		// Other ways through the library that could have narrowed a unit.
		[Test]
		public void StringUnits_OtherFunctionsKeepThem()
		{
			Assert.AreEqual("€\ttrue\ttrue\t€€\t8364", Run(LuaVersion.Lua55, @"
				local f = load(string.dump(function() return '€😀' end))
				return string.format('%c', 8364), f() == '€😀', ('€😀'):reverse():reverse() == '€😀', ('€'):rep(2), utf8.codepoint('€')"));
		}
	}
}
