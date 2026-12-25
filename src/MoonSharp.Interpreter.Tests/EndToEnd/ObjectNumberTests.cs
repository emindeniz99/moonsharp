using System.Collections.Generic;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// The numbers in the text of tables, functions, coroutines and C# objects: each script counts its own, so that two equal
	/// runs in one process print the same.
	/// </summary>
	[TestFixture]
	public class ObjectNumberTests
	{
		public class Hero
		{
			public void Hit() { }
		}

		static Script WithHero(Hero hero)
		{
			UserData.RegisterType<Hero>();
			Script s = new Script(CoreModules.Preset_Complete);
			s.Globals["hero"] = hero;
			return s;
		}

		const string ShowAll = @"
			local out = {}
			local function show(v) out[#out + 1] = tostring(v) end
			for i = 1, 100 do local garbage = {} end
			show({}) show(show) show(print) show(coroutine.create(print)) show(hero.Hit) show((pairs({}))) if io then show(io.stdout) end
			return table.concat(out, '|')";

		[Test]
		public void ObjectNumbers_AreTheSameInEqualRuns()
		{
			Hero hero = new Hero();
			string first = WithHero(hero).DoString(ShowAll).String;

			// objects that nobody shows take no number; a seventh comes only where there is io
			StringAssert.StartsWith("table: 0x00000001|function: 0x00000002|function: 0x00000003|thread: 0x00000004|function: 0x00000005|function: 0x00000006", first);
			Assert.AreEqual(first, WithHero(hero).DoString(ShowAll).String);
		}

		[Test]
		public void ObjectNumbers_StayAndAreUniqueInAScript()
		{
			Hero hero = new Hero();
			Script other = WithHero(hero);
			other.DoString("for i = 1, 3 do tostring({}) end tostring(hero.Hit) tostring(print)");

			Script s = WithHero(hero);
			s.DoString("t = {} number = tostring(t) hit = tostring(hero.Hit)");

			DynValue r = s.DoString(@"
				local seen, count = {}, 0
				for _, v in ipairs({ t, hero.Hit, print, pairs, function() end, {}, coroutine.create(print), io and io.stdout }) do
					local n = tostring(v):match('0x%x+')
					assert(not seen[n], n) seen[n] = true count = count + 1
				end
				return count == (io and 8 or 7), tostring(t) == number, tostring(hero.Hit) == hit");

			Assert.AreEqual("true\ttrue\ttrue", r.ToPrintString()); // Unity has no io
			Assert.AreEqual(s.Globals.Get("number").String, s.Globals.Get("t").Table.FormatTypeString("table"));
			Assert.AreEqual(1, s.Globals.Get("t").Table.ReferenceID);
		}

		[Test]
		public void ObjectNumbers_WithoutAScript()
		{
			var seen = new HashSet<int>();

			for (int i = 0; i < 10; i++)
				Assert.IsTrue(seen.Add(new Table(null).ReferenceID));
		}

		[Test]
		public void ObjectNumbers_OfPercentP()
		{
			Assert.AreEqual("0x00000001 table: 0x00000001", new Script(LuaVersion.Lua55).DoString("local t = {} return string.format('%p ', t) .. tostring(t)").String);
			// the same in every process
			Assert.AreEqual("0x0000e40c292c", new Script(LuaVersion.Lua55).DoString("return string.format('%p', 'a')").String);
			// a C# object has a number too, whatever its ToString says
			Script s = new Script(LuaVersion.Lua55);
			UserData.RegisterType<Hero>();
			s.Globals["hero"] = new Hero();
			Assert.AreEqual("0x00000001", s.DoString("return string.format('%p', hero)").String);
		}
	}
}
