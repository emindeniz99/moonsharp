using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// The text functions that register code calls without a frame, against the general call: a second argument takes that one.
	/// </summary>
	[TestFixture]
	public class TextFunctionTests
	{
		const string Values = @"
			local values = { 0, -0.0, 1, -1, 1.5, 65, 65.0, 97.5, 255, 256, 1023, 1024, 65535, 65536, 1e15, 1e100, 0.1, 1/3, 2^53, 2^63, -2^63, 1/0, -1/0, 0/0,
				'', 'a', 'Az[`{@', 'Hello World', ('Ab'):rep(150), ('x'):rep(300), 'h\195\169Llo', 'x\0Y', '12', '0x10', ' 65 ', true, false, {}, print }
			if math.type then values[#values + 1] = math.maxinteger values[#values + 1] = math.mininteger end
			local function same(name, ok, a, ok2, b)
				if not ok then a, b = a:gsub('^[^ ]* ', ''), b:gsub('^[^ ]* ', '') end
				if ok ~= ok2 or a ~= b then error(name .. ': ' .. tostring(a) .. ' or ' .. tostring(b), 0) end
			end
			";

		static void IsSame(string code, LuaVersion version)
		{
			var script = new Script(CoreModules.Preset_Complete, version);
			Assert.AreEqual("same", script.DoString(Values + code + " return 'same'").String);
		}

		[TestCase(LuaVersion.Lua52)]
		[TestCase(LuaVersion.Lua55)]
		public void TextFunction_GivesWhatTheGeneralCallGives(LuaVersion version)
		{
			IsSame(@"
				local tostring, char, upper, lower = tostring, string.char, string.upper, string.lower
				for _, v in ipairs(values) do
					local ok, a = pcall(function() local r = tostring(v) return r end)
					same('tostring', ok, a, pcall(function() local r = tostring(v, nil) return r end))
					ok, a = pcall(function() local r = upper(v) return r end)
					same('upper', ok, a, pcall(function() local r = upper(v, nil) return r end))
					ok, a = pcall(function() local r = lower(v) return r end)
					same('lower', ok, a, pcall(function() local r = lower(v, nil) return r end))
					ok, a = pcall(function() local r = char(v) return r end)
					local ok2, b = pcall(function() local r = char(v, 65) return r end)
					same('char', ok, a, ok2, ok2 and b:sub(1, -2) or b)
				end", version);
		}

		[TestCase(LuaVersion.Lua52)]
		[TestCase(LuaVersion.Lua55)]
		public void TextFunction_TextsInOrder(LuaVersion version)
		{
			IsSame(@"
				local texts = { '', '\0', '\0a', 'A', 'B', 'Z', 'Za', 'a', 'a\0', 'aa', 'ab', 'b', '\200' }
				for i, a in ipairs(texts) do
					for j, b in ipairs(texts) do
						local less, atMost = false, false
						if a < b then less = true end
						if a <= b then atMost = true end
						assert(less == (i < j) and atMost == (i <= j) and (a < b) == less and (a <= b) == atMost, i .. ' ' .. j)
						if not (a < b) then less = false end
						if not (a <= b) then atMost = false end
						assert(less == (i < j) and atMost == (i <= j) and (a > b) == (i > j) and (a >= b) == (i >= j), i .. ' ' .. j)
					end
				end
				for _, v in ipairs { 1, true, {}, print } do
					assert(not pcall(function() return 'a' < v end) and not pcall(function() if v <= 'a' then return 1 end end))
				end", version);
		}

		[TestCase(LuaVersion.Lua52)]
		[TestCase(LuaVersion.Lua55)]
		public void TextFunction_DecimalNumeralIsTheNearestNumber(LuaVersion version)
		{
			// With an exponent the runtime reads the numeral.
			IsSame(@"
				local seed = 7
				local function random(n) seed = (seed * 16807) % 2147483647 return seed % n end
				for i = 1, 5000 do
					local digits, places = {}, 1 + random(26)
					for k = 1, places + random(8) do digits[k] = ('%d'):format(random(k < 9 and 3 or 10)) end
					local text = table.concat(digits)
					local numeral = text:sub(1, -places - 1) .. '.' .. text:sub(-places)
					local a, b = tonumber(numeral), tonumber(text .. 'e-' .. places)
					assert(a == b and tonumber('-' .. numeral) == -b, numeral)
				end
				assert(1 / tonumber('-0.0') == -1/0 and 1 / tonumber('0.0') == 1/0 and tonumber('.') == nil and tonumber('5.') == 5 and tonumber('.5') == 0.5)
				assert(tonumber('1.5x') == nil and tonumber(' 1.5 ') == 1.5 and tonumber('1.5 2') == nil)", version);
		}

		[TestCase(LuaVersion.Lua52)]
		[TestCase(LuaVersion.Lua55)]
		public void TextFunction_PlainReplacement(LuaVersion version)
		{
			// %0 for nothing takes the other way.
			IsSame(@"
				for _, s in ipairs { '', 'o', 'hello world', ('n'):rep(20) .. 'o' .. ('n'):rep(3) .. 'oo', ('lo'):rep(3000) } do
					for _, p in ipairs { 'o', 'lo', '', '^h', 'x', '.', 'o*' } do
						for _, r in ipairs { '', 'XY' } do
							local a, n = s:gsub(p, r)
							local b, m = s:gsub(p, function() return r end)
							assert(a == b and n == m, p)
						end
					end
				end", version);
		}

		[TestCase("string.format('%s%d', part, i)")]
		[TestCase("string.upper(part)")]
		public void TextFunction_TheMemoryLimitSeesTheText(string call)
		{
			// 5 MB of texts that the script keeps, in a table that has its size before.
			var script = new Script { MemoryLimit = 2 << 20 };
			DynValue result = script.DoString("local part, kept = ('x'):rep(110), {} for i = 1, 20000 do kept[i] = false end return pcall(function() for i = 1, 20000 do local text = " + call + " kept[i] = text end end)");

			Assert.IsFalse(result.Tuple[0].Boolean);
			StringAssert.Contains("not enough memory", result.Tuple[1].String);
		}
	}
}
