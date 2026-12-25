using System;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// What new Script() contains: the same on every platform, no files and no system functions; and what the error says.
	/// </summary>
	[TestFixture]
	public class DefaultModulesTests
	{
		const string Files = ": this script was created without files; the host can give them with new Script(CoreModules.Preset_Default)";
		const string System = ": this script was created without system functions; the host can give them with new Script(CoreModules.Preset_Default)";

		static bool PlatformHasFiles { get { return Script.GlobalOptions.Platform.FilterSupportedCoreModules(CoreModules.IO) != 0; } }

		static string Error(Script s, string code)
		{
			return Assert.Throws<ScriptRuntimeException>(() => s.DoString(code), code).Message;
		}

		[Test]
		public void Default_HasNoFilesAndNoSystemFunctions()
		{
			foreach (Script s in new[] { new Script(), new Script(LuaVersion.Lua52), new Script(LuaVersion.Lua55) })
			{
				Assert.IsTrue(s.DoString("return io == nil and os.exit == nil and os.getenv == nil and os.remove == nil and os.execute == nil").Boolean);
				Assert.IsTrue(s.DoString("return os.time ~= nil and require ~= nil and json ~= nil and pcall ~= nil and coroutine ~= nil").Boolean);
			}
		}

		[Test]
		public void Default_ThePresetByNameHasThemWhereThePlatformDoes()
		{
			Assert.AreEqual(PlatformHasFiles, new Script(CoreModules.Preset_Default).DoString("return io ~= nil and os.exit ~= nil").Boolean);
		}

		[Test]
		public void Default_TheErrorSaysWhatTheHostCanDo()
		{
			if (!PlatformHasFiles)
			{
				StringAssert.EndsWith("on this platform", Error(new Script(), "io.open('x')"));
				return;
			}

			foreach (bool registers in new[] { true, false })
			{
				Script s = new Script(LuaVersion.Lua55), old = new Script(LuaVersion.Lua52);
				s.Options.RegisterVm = old.Options.RegisterVm = registers;
				Assert.AreEqual("attempt to index a nil value (global 'io')" + Files, Error(s, "return io.open('x')"));
				Assert.AreEqual("attempt to index global 'io' (a nil value)" + Files, Error(old, "local f = function() io.write('x') end f()"));

				foreach (string name in new[] { "execute", "exit", "getenv", "remove", "rename", "tmpname", "setlocale" })
				{
					Assert.AreEqual("attempt to call a nil value (field '" + name + "')" + System, Error(s, "os." + name + "('x')"));
					Assert.AreEqual("attempt to call field '" + name + "' (a nil value)" + System, Error(old, "os." + name + "('x')"));
				}

				Assert.AreEqual("attempt to index a nil value (global 'os')" + System, Error(new Script(CoreModules.Preset_HardSandbox, LuaVersion.Lua55), "os.time()"));
			}
		}

		// Nothing is said about a name that is not the library's, or that the script has taken away itself.
		[Test]
		public void Default_OtherErrorsStayAsTheyAre()
		{
			Script s = new Script(LuaVersion.Lua55);
			Assert.AreEqual("attempt to call a nil value (field 'exits')", Error(s, "os.exits()"));
			Assert.AreEqual("attempt to call a nil value (field 'exit')", Error(s, "local my = {} my.exit()"));
			Assert.AreEqual("attempt to call a nil value (field 'exit')", Error(s, "my = {} my.exit()"));
			Assert.AreEqual("attempt to index a nil value (local 'io')", Error(s, "local io io.open()"));

			if (PlatformHasFiles)
				Assert.AreEqual("attempt to index a nil value (global 'io')", Error(new Script(CoreModules.Preset_Default, LuaVersion.Lua55), "io = nil io.open()"));
		}
	}
}
