using System;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// os.time reads a date table as local time, as os.date writes it. The expected numbers are those of
	/// Lua 5.2.4 with TZ=America/New_York.
	/// </summary>
	[TestFixture]
	public class OsTimeTests
	{
		// Runs the test in a zone with daylight saving where the runtime takes the zone from TZ (.NET and Mono
		// on Linux and macOS). Elsewhere it runs in the zone of the machine, and reports false.
		static bool InNewYork(Action test)
		{
			string before = Environment.GetEnvironmentVariable("TZ");
			bool switched = false;

			try
			{
				Environment.SetEnvironmentVariable("TZ", "America/New_York");
				TimeZoneInfo.ClearCachedData();
				switched = TimeZoneInfo.Local.GetUtcOffset(new DateTime(2020, 1, 1, 12, 0, 0)) == TimeSpan.FromHours(-5)
					&& TimeZoneInfo.Local.GetUtcOffset(new DateTime(2020, 7, 1, 12, 0, 0)) == TimeSpan.FromHours(-4);
			}
			catch (Exception)
			{
			}

			try
			{
				test();
			}
			finally
			{
				Environment.SetEnvironmentVariable("TZ", before);
				TimeZoneInfo.ClearCachedData();
			}

			return switched;
		}

		[Test]
		public void OsTime_GivesBackTheSecondThatOsDateTookApart()
		{
			InNewYork(() =>
			{
				// Every half hour of 2020 and 2021, and of 1965: both changes of the clock, in every zone.
				DynValue r = new Script(CoreModules.Preset_Complete).DoString(@"
					local bad, n = {}, 0
					local function check(from, to)
						for t = from, to, 1800 do
							n = n + 1
							local back = os.time(os.date('*t', t))
							if back ~= t and #bad < 5 then bad[#bad + 1] = t .. ' -> ' .. tostring(back) end
						end
					end
					check(1577836800, 1640995200)
					check(-157766400, -126230400)
					return table.concat(bad, ', '), n");

				Assert.AreEqual("", r.Tuple[0].String);
				Assert.Greater(r.Tuple[1].Number, 50000);
			});
		}

		[Test]
		public void OsTime_IsWholeSecondsAndReadsDatesBefore1970()
		{
			Script script = new Script(CoreModules.Preset_Complete);

			Assert.AreEqual(true, script.DoString("local t = os.time() return t == math.floor(t)").Boolean);
			Assert.AreEqual(true, script.DoString("return os.time({ year = 1965, month = 6, day = 1 }) < 0").Boolean);
			Assert.AreEqual(86400.0, script.DoString("return os.time({ year = 1965, month = 6, day = 2 }) - os.time({ year = 1965, month = 6, day = 1 })").Number);
			Assert.AreEqual("1965-06-01 12:00:00", script.DoString("return os.date('%Y-%m-%d %H:%M:%S', os.time({ year = 1965, month = 6, day = 1 }))").String);
		}

		[Test]
		public void OsTime_ReadsLocalTimeAsLua()
		{
			string result = null;

			bool inNewYork = InNewYork(() =>
			{
				result = new Script(CoreModules.Preset_Complete).DoString(@"
					local function at(month, day, hour, min, isdst) return os.time({ year = 2020, month = month, day = day, hour = hour, min = min, isdst = isdst }) end
					return table.concat({
						at(1, 1, 12, 0),             -- winter
						at(7, 1, 12, 0),             -- summer
						at(3, 8, 2, 30),             -- the hour the clock skips
						at(11, 1, 1, 30),            -- the hour the clock repeats
						at(11, 1, 1, 30, true),      -- its first time
						at(11, 1, 1, 30, false),     -- its second time
						os.time({ year = 1965, month = 6, day = 1 }),
					}, ' ') .. ' ' .. os.date('%Y-%m-%d %H:%M:%S', at(3, 15, 8, 30))").String;
			});

			if (inNewYork)
				Assert.AreEqual("1577898000 1593619200 1583652600 1604212200 1604208600 1604212200 -144662400 2020-03-15 08:30:00", result);
			else
				StringAssert.EndsWith(" 2020-03-15 08:30:00", result);
		}
	}
}
