using MoonSharp.Interpreter.Interop;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// debug.setuservalue checked its first argument as the table, so every call with a userdata failed. The
	/// values are those of Lua 5.2.4 for the same calls on io.stdout, which names the function
	/// 'debug.setuservalue' in the two messages when pcall calls it directly.
	/// </summary>
	[TestFixture]
	public class DebugUserValueTests
	{
		public class Thing { }

		static string Run(string code)
		{
			using (new RegistrySnapshot(typeof(Thing)))
			{
				UserData.RegisterType<Thing>();
				Script s = new Script(CoreModules.Preset_Complete);
				s.Globals["u"] = new Thing();
				return s.DoString(code).ToPrintString();
			}
		}

		[Test]
		public void SetUserValue_StoresTheTableAndReturnsTheUserData()
		{
			Assert.AreEqual("true\ttrue", Run("local t = {} return debug.setuservalue(u, t) == u, debug.getuservalue(u) == t"));
		}

		[Test]
		public void SetUserValue_NilOrNoValueRemovesIt()
		{
			Assert.AreEqual("nil", Run("debug.setuservalue(u, {}) debug.setuservalue(u, nil) return debug.getuservalue(u)"));
			Assert.AreEqual("nil", Run("debug.setuservalue(u, {}) debug.setuservalue(u) return debug.getuservalue(u)"));
		}

		[Test]
		public void SetUserValue_RefusesOtherTypes()
		{
			Assert.AreEqual("false\tbad argument #1 to 'debug.setuservalue' (userdata expected, got table)",
				Run("return pcall(debug.setuservalue, {}, {})"));
			Assert.AreEqual("false\tbad argument #2 to 'debug.setuservalue' (table expected, got boolean)",
				Run("return pcall(debug.setuservalue, u, true)"));
		}
	}
}
