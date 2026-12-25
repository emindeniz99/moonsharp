using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// string.format writes the start of a text in one pass (LuaFormatter.FormatShort) and the rest, from the first conversion that
	/// this does not know, as always. "%.0s" is one of those: a format that begins with it takes the other way from its start.
	/// </summary>
	[TestFixture]
	public class StringFormatShortTests
	{
		[Test]
		public void FormatShort_WritesWhatTheOtherWayWrites()
		{
			DynValue result = new Script(CoreModules.Preset_Complete).DoString(@"
				local values = { 0, 1, -1, 7, 42, 100, -98765, 2^31, 1e12, -1e14, 1e15, 2^53, 0.5, -0.5, 0.05, -0.04, 1.005, 2.5, 9.95, 99.95, 1/3, 123.456, 999999999999.96,
					1e100, 1/0, -1/0, '', 'Hero', '10', 'a\0b', ('x'):rep(99), ('y'):rep(130), ('z'):rep(230), true, {} }
				local formats = { '%d', '%02d', '%6d', '%99d', '%099d', '%s', '%.1f', '%.0f', '%.f', '%f', '%6.1f', '%06.1f', '%.6f', '%.7f', '%.12f', '%5s', '%-5s|', '%99s', '%05s', '%.3s', '%-4d', '%-07.2f|', '%--4d', '%0-4d', '%-99d', '%+d',
					'%i', '%x', '%%', '%00d', '%100d', '%', '%5', '%0', '%.', '%y', 'HP %d/%d', '%s: %s', ('long '):rep(24) .. '%d %s', ('long '):rep(60) .. '%d' }
				local compared = 0
				if math.type then values[#values + 1] = math.maxinteger values[#values + 1] = math.mininteger values[#values + 1] = -0.0 end
				for _, f in ipairs(formats) do
					for _, v in ipairs(values) do
						if type(v) ~= 'table' then
							local ok, text = pcall(string.format, f, v, v)
							local ok2, text2 = pcall(string.format, '%.0s' .. f, '', v, v)
							if not ok then text, text2 = text:gsub('#%d+', '#'), text2:gsub('#%d+', '#') end
							if ok ~= ok2 or text ~= text2 then return f .. ' of ' .. tostring(v) .. ': ' .. text .. ' or ' .. text2 end
							compared = compared + 1
						end
					end
				end
				return compared > 1000 and 'same' or compared");

			Assert.AreEqual("same", result.String);
		}

		[Test]
		public void FormatShort_ALineOfAGame()
		{
			// As Lua 5.2.4 and 5.5.1 write them.
			Assert.AreEqual("Score: 000420|01:07|Hero  HP 7/100|-3.3 m/s|100%| -5|-0005.3|-0.0|0", new Script().DoString(@"
				return table.concat({ string.format('Score: %06d', 420), string.format('%02d:%02d', 1, 7), string.format('%s  HP %d/%d', 'Hero', 7, 100),
					string.format('%.1f m/s', -3.25 - 0.01), string.format('%d%%', 100), string.format('%3d', -5), string.format('%07.1f', -5.3),
					string.format('%.1f', -0.04), string.format('%.0f', 0.5) }, '|')").String);
		}

		[Test]
		public void FormatShort_ANumberWithATostringIsAsked()
		{
			Assert.AreEqual("<5> 5", new Script(CoreModules.Preset_Complete).DoString(@"
				debug.setmetatable(0, { __tostring = function(n) return '<' .. string.format('%d', n) .. '>' end })
				local text = string.format('%s %d', 5, 5)
				debug.setmetatable(0, nil)
				return text").String);
		}
	}
}
