using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using MoonSharp.Interpreter.Loaders;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Script.CreateSandboxed, the one line of docs/safe-scripts.md, and Script.TimeLimitMs.
	/// </summary>
	[TestFixture]
	[EveryLuaVersion]
	public class SandboxedScriptTests
	{
		const CoreModules SoftWithLoad = CoreModules.Preset_SoftSandbox | CoreModules.LoadMethods;

		static void AssertWorks(Script s)
		{
			Assert.AreEqual("3 a", s.DoString("return string.format('%d %s', 1 + 2, 'a')").String);
		}

		[Test]
		public void Sandboxed_HasNothingThatReachesTheMachine()
		{
			Script s = Script.CreateSandboxed();
			Assert.AreEqual("", s.DoString(@"
				local found = ''
				for _, name in ipairs { 'io', 'os', 'debug', 'load', 'loadstring', 'loadfile', 'dofile', 'require', 'dynamic' } do
					if _G[name] ~= nil then found = found .. name .. ' ' end
				end
				return found").String);
			AssertWorks(s);
		}

		[Test]
		public void Sandboxed_StopsAnEndlessLoopAndAGrowingTable()
		{
			Script s = Script.CreateSandboxed();
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("while true do end"));
			AssertWorks(s);

			s.TimeLimitMs = 0;
			ScriptRuntimeException ex = Assert.Throws<ScriptRuntimeException>(() => s.DoString("local t = {} while true do t[#t + 1] = {} end"));
			Assert.AreEqual("not enough memory", ex.Message);
			AssertWorks(s);
		}

		[Test]
		public void Sandboxed_LibrariesAreReadOnlyAndGlobalsAreNot()
		{
			Script s = Script.CreateSandboxed();
			Assert.AreEqual("attempt to modify a read-only table", Assert.Throws<ScriptRuntimeException>(() => s.DoString("string.format = nil")).Message);
			Assert.AreEqual(3, s.DoString("function add(a, b) return a + b end return add(1, 2)").Number);
		}

		[Test]
		public void Sandboxed_NoTextAndNoFileIsBytecode()
		{
			Script s = Script.CreateSandboxed(SoftWithLoad);
			var dump = new MemoryStream();
			var trusted = new Script(CoreModules.None);
			trusted.Dump(trusted.LoadString("return 1"), dump);
			string text = "MoonSharp_dump_b64::" + Convert.ToBase64String(dump.ToArray());

			Assert.Throws<SyntaxErrorException>(() => s.DoString(text));
			s.Globals["text"] = text;
			Assert.IsTrue(s.DoString("return (load(text))").IsNil());
			Assert.Throws<SyntaxErrorException>(() => s.DoStream(new MemoryStream(dump.ToArray())));
		}

		// The loader of DefaultOptions reads the disk of a .NET host. This file exists wherever the test runs.
		[Test]
		public void Sandboxed_LoadMethodsReadNoFileUntilTheHostSetsALoader()
		{
			Script s = Script.CreateSandboxed(SoftWithLoad);
			StringAssert.Contains("module 'mod' not found", s.DoString("return select(2, pcall(require, 'mod'))").String);

			var files = new Dictionary<string, string> { { "mod", "return 7" } };
			s.Options.ScriptLoader = new UnityAssetsScriptLoader(files);
			Assert.AreEqual(7, s.DoString("return (require 'mod')").Number);
			Assert.AreNotSame(Script.DefaultOptions.ScriptLoader, Script.CreateSandboxed().Options.ScriptLoader);
		}

		// A script must not be able to make an exception that a host which catches InterpreterException does not expect.
		[Test]
		public void Sandboxed_AMissingFileIsAnErrorOfTheScript()
		{
			foreach (string code in new[] { "dofile 'x.lua'", "loadfile 'x.lua'", "loadfilesafe 'x.lua'", "require 'x'" })
			{
				Script s = Script.CreateSandboxed(SoftWithLoad);
				Assert.IsTrue(s.DoString("pcall(function() " + code + " end) return true").Boolean, code);
			}
		}

		[Test]
		public void Sandboxed_RefusesTheModulesThatOpenIt()
		{
			foreach (CoreModules module in new[] { CoreModules.IO, CoreModules.OS_System, CoreModules.Debug, CoreModules.Preset_Default })
				Assert.Throws<ArgumentException>(() => Script.CreateSandboxed(module), module.ToString());
		}

		[Test]
		public void Sandboxed_TakesEachLimitByName()
		{
			Script s = Script.CreateSandboxed(timeLimitMs: 7, memoryLimit: 0, languageVersion: LuaVersion.Lua52);
			Assert.AreEqual(7, s.TimeLimitMs);
			Assert.AreEqual(0, s.MemoryLimit);
			Assert.AreEqual(LuaVersion.Lua52, s.Options.LanguageVersion);
			Assert.AreEqual(Script.DefaultOptions.LanguageVersion, Script.CreateSandboxed().Options.LanguageVersion);
			Assert.Throws<ArgumentOutOfRangeException>(() => Script.CreateSandboxed(timeLimitMs: -1));
			Assert.Throws<ArgumentOutOfRangeException>(() => Script.CreateSandboxed(memoryLimit: -1));
		}

		[Test]
		public void TimeLimit_StopsInstructionsAndLongLibraryCalls()
		{
			foreach (string code in new[] { "while true do end", "pcall(function() while true do end end)", "return (('a'):rep(30)):find(('a*'):rep(20) .. 'b')",
				"coroutine.wrap(function() while true do end end)()" })
			{
				var s = new Script(CoreModules.Preset_SoftSandbox) { TimeLimitMs = 20 };
				Assert.Throws<ScriptInterruptedException>(() => s.DoString(code), code);
				AssertWorks(s);
			}
		}

		[Test]
		public void TimeLimit_IsForEachCallOfTheHostAndNotForACallback()
		{
			var s = new Script(CoreModules.Preset_SoftSandbox) { TimeLimitMs = 40 };
			s.Globals["again"] = (Func<ScriptExecutionContext, CallbackArguments, DynValue>)((c, a) => s.Call(a[0]));
			DynValue spin = s.DoString("function spin(ms) local e = os.clock() + ms / 1000 while os.clock() < e do end end return spin");

			// Together longer than the limit.
			for (int i = 0; i < 6; i++)
				s.Call(spin, 10);

			// The same as callbacks of one call.
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("while true do again(function() spin(1) end) end"));
			AssertWorks(s);
		}

		[Test]
		public void TimeLimit_HoldsNextToAHandlerOfTheHost()
		{
			var s = new Script(CoreModules.Preset_SoftSandbox) { TimeLimitMs = 20 };
			int calls = 0;
			s.Options.InterruptHandler = n => { calls++; return false; };
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("while true do end"));
			Assert.Greater(calls, 0);

			s.TimeLimitMs = 0;
			s.Options.InterruptHandler = n => n >= 20000;
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("while true do end"));
			Assert.Throws<ArgumentOutOfRangeException>(() => s.TimeLimitMs = -1);
		}
	}
}
