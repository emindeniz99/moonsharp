using System;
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
		public void TextFunction_NumeralIsTheNearestNumber(LuaVersion version)
		{
			// The bits of the nearest double, computed with whole fractions. Mono's double.Parse gives another one for the first
			// fourteen. The last six have too many digits for one division, which would give another one.
			string[] numerals =
			{
				"0.000000909957", "4516697527873171723",
				"14.680144485834", "4624453804709276780",
				"286069.759865", "4688658253517294834",
				"0.0009433752", "4561840323711513737",
				"0.00748958337", "4575284923881501763",
				"0.0000236791", "4537610061896251389",
				"0.00005258894", "4542885582500390809",
				"5.7186805208", "4618124680293019352",
				"72586541e-13", "4530183532088124066",
				"7495177332993e-5", "4724802337847236907",
				"642201e-20", "4394646901890034795",
				"10540418064e17", "5011168349515564789",
				"877191169e-13", "4546100952788764409",
				"1324169e-14", "4489085739701809939",
				"91670.036056846743", "4681035930120771609",
				"98759327047.813364", "4771280697015390265",
				"0.90568801125628408", "4606332931925291869",
				"5.2201535982165564", "4617563388877324113",
				"0.0032100559225355575", "4569548307534476078",
				"922.48154036157810", "4651325449259271541"
			};
			var script = new Script(CoreModules.Preset_Complete, version);

			for (int i = 0; i < numerals.Length; i += 2)
			{
				DynValue read = script.DoString("return tonumber('" + numerals[i] + "'), " + numerals[i] + ", tonumber('-" + numerals[i] + "')");

				Assert.AreEqual(numerals[i + 1], BitConverter.DoubleToInt64Bits(read.Tuple[0].Number).ToString(), numerals[i]);
				Assert.AreEqual(numerals[i + 1], BitConverter.DoubleToInt64Bits(read.Tuple[1].Number).ToString(), numerals[i]);
				Assert.AreEqual(numerals[i + 1], BitConverter.DoubleToInt64Bits(-read.Tuple[2].Number).ToString(), numerals[i]);
			}
		}

		[TestCase(LuaVersion.Lua52)]
		[TestCase(LuaVersion.Lua55)]
		public void TextFunction_Numerals(LuaVersion version)
		{
			IsSame(@"
				assert(1 / tonumber('-0.0') == -1/0 and 1 / tonumber('0.0') == 1/0 and 1 / tonumber('-0e5') == -1/0 and tonumber('.') == nil)
				assert(tonumber('5.') == 5 and tonumber('.5') == 0.5 and tonumber('12.5e-1') == 1.25 and tonumber('1.5e3') == 1500 and tonumber('1e22') == 10^22)
				assert(tonumber('1.5x') == nil and tonumber(' 1.5 ') == 1.5 and tonumber('1.5 2') == nil and tonumber('1e') == nil and tonumber('1e400') == 1/0)
				assert(tonumber('0.00000000000000000000000001') == 1e-26 and tonumber('0.' .. ('0'):rep(400) .. '1e401') == 1)", version);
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
