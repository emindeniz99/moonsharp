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
				for _, name in ipairs { 'io', 'debug', 'load', 'loadstring', 'loadfile', 'dofile', 'require', 'dynamic' } do
					if _G[name] ~= nil then found = found .. name .. ' ' end
				end
				for _, name in ipairs { 'execute', 'exit', 'getenv', 'remove', 'rename', 'setlocale', 'tmpname' } do
					if os[name] ~= nil then found = found .. name .. ' ' end
				end
				return found").String);
			AssertWorks(s);
		}

		// A script that misses one of these makes its host leave the safe call.
		[Test]
		public void Sandboxed_HasWhatScriptsUseAndTheHardListIsOneArgument()
		{
			const string count = @"
				local n = 0
				for _, f in pairs { pcall or 0, error or 0, setmetatable or 0, coroutine or 0, os and os.time or 0, json or 0 } do
					if f ~= 0 then n = n + 1 end
				end
				return n";
			Assert.AreEqual(6, Script.CreateSandboxed().DoString(count).Number);

			Script hard = Script.CreateSandboxed(CoreModules.Preset_HardSandbox);
			Assert.AreEqual(1, hard.DoString(count).Number, "error is a basic function");
			AssertWorks(hard);
		}

		// What docs/safe-scripts.md says about a C# function that gets a table.
		[Test]
		public void Sandboxed_ReadingATableFromCSharpRunsNoCodeOfTheScript()
		{
			Script s = Script.CreateSandboxed();
			int ran = 0;
			s.Globals["ran"] = (Action)(() => ran++);
			DynValue v = s.DoString(@"
				local function f(result) return function() ran() return result end end
				return setmetatable({ 1, 2 }, { __index = f(7), __len = f(99), __pairs = f(nil), __eq = f(true), __tostring = f('x'), __call = f(1) })");
			DynValue other = s.DoString("return setmetatable({}, { __eq = function() ran() return true end })");
			int pairs = 0;

			Assert.IsTrue(v.Table.Get("missing").IsNil());
			Assert.IsNull(v.Table["missing"]);
			Assert.IsNull(v.Table.RawGet("missing"));
			Assert.AreEqual(2, v.Table.Length);

			foreach (TablePair pair in v.Table.Pairs)
				pairs++;

			Assert.AreEqual(2, pairs);
			Assert.AreEqual(2, v.ToObject<List<int>>().Count);
			Assert.IsFalse(v.Equals(other));
			v.ToPrintString();
			Assert.AreEqual(0, ran);

			Assert.AreEqual(1, s.Call(v).Number);
			Assert.AreEqual(1, ran);
			s.Globals["show"] = (Func<ScriptExecutionContext, CallbackArguments, DynValue>)((c, a) => DynValue.NewString(a.AsStringUsingMeta(c, 0, "show")));
			s.Globals["v"] = v;
			Assert.AreEqual("x", s.DoString("return show(v)").String);
			Assert.AreEqual(2, ran);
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
			var s = new Script(CoreModules.Preset_SoftSandbox) { TimeLimitMs = 200 };
			s.Globals["again"] = (Func<ScriptExecutionContext, CallbackArguments, DynValue>)((c, a) => s.Call(a[0]));
			DynValue spin = s.DoString("function spin(ms) local e = os.clock() + ms / 1000 while os.clock() < e do end end return spin");

			// Together longer than the limit.
			for (int i = 0; i < 6; i++)
				s.Call(spin, 50);

			// The same as callbacks of one call.
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("while true do again(function() spin(1) end) end"));
			AssertWorks(s);
		}

		// The host compiles the text of a stranger outside a call. The handler of the host does not hear of it.
		[Test]
		public void TimeLimit_StopsALoadOfTheHost()
		{
			string text = new System.Text.StringBuilder().Insert(0, "a = b + f(1, 'x') ", 200000).ToString();

			foreach (bool registers in new[] { true, false })
			{
				var s = new Script(CoreModules.Preset_SoftSandbox) { TimeLimitMs = 1 };
				s.Options.RegisterVm = registers;
				s.Options.InterruptHandler = n => { throw new Exception("not for a load of the host"); };
				Assert.Throws<ScriptInterruptedException>(() => s.LoadString(text));
				Assert.Throws<ScriptInterruptedException>(() => s.CreateDynamicExpression("1" + new string(' ', 1) + new System.Text.StringBuilder().Insert(0, "+ 1 ", 300000)));
				s.TimeLimitMs = 0;
				s.Options.InterruptHandler = null;
				int sources = s.SourceCodeCount;
				AssertWorks(s);
				Assert.AreEqual(sources + 1, s.SourceCodeCount, "the stopped load left a source");

				// A deadline of a call or a load that is over does not hold for the next one.
				s.TimeLimitMs = 10000;
				s.DoString("x = 1");
				s.TimeLimitMs = 0;
				s.LoadString(text.Substring(0, text.Length / 10));
			}
		}

		// .NET compiles the loop and the parser at their first use, which took the whole time of the first script of a process.
		[Test]
		public void TimeLimit_TheFirstCallOfAProcessGetsItOnceMore()
		{
			Type processor = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Execution.VM.Processor");
			var s = new Script(CoreModules.Preset_SoftSandbox);
			s.Globals["wait"] = (Action)(() => System.Threading.Thread.Sleep(100));
			DynValue work = s.DoString("return function() wait() local x = 0 for i = 1, 30000 do x = x + i end return x end");
			s.Call(work); // so that the engine is compiled, and only wait takes time
			s.TimeLimitMs = 60;

			foreach (bool first in new[] { true, false })
			{
				processor.GetField("s_CallHadMore", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, !first);

				if (first)
					Assert.AreEqual(450015000, s.Call(work).Number);
				else
					Assert.Throws<ScriptInterruptedException>(() => s.Call(work));
			}

			// Once, and not for good.
			processor.GetField("s_CallHadMore", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, false);
			Assert.Throws<ScriptInterruptedException>(() => s.DoString("while true do end"));
		}

		// The second chance of a process's first call read the limit again: a 0 from then on let that call run for good.
		[Test]
		public void TimeLimit_ANewOneIsNotForTheRunningCall()
		{
			Type processor = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Execution.VM.Processor");
			var s = new Script(CoreModules.Preset_SoftSandbox) { TimeLimitMs = 50 };
			s.Globals["off"] = (Action)(() => s.TimeLimitMs = 0);
			var clock = System.Diagnostics.Stopwatch.StartNew();
			bool tooLong = false;
			s.Options.InterruptHandler = n => tooLong |= clock.ElapsedMilliseconds > 3000;
			processor.GetField("s_CallHadMore", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, false);

			Assert.Throws<ScriptInterruptedException>(() => s.DoString("off() while true do end"));
			Assert.IsFalse(tooLong);
		}

		// The limit was read twice at the start of a call. When it became 0 between the two, the call had no time at all.
		[Test]
		public void TimeLimit_AnotherThreadMaySetIt()
		{
			var s = new Script(CoreModules.Preset_SoftSandbox);
			DynValue work = s.DoString("return function() local x = 0 for i = 1, 6000 do x = x + i end return x end");
			bool done = false;
			var other = new System.Threading.Thread(() =>
			{
				while (!System.Threading.Volatile.Read(ref done))
				{
					s.TimeLimitMs = 0;
					s.TimeLimitMs = 60000;
				}

				s.TimeLimitMs = 20;
			});
			other.Start();

			try
			{
				// No limit or a minute: no call may be stopped.
				for (int i = 0; i < 2000; i++)
					Assert.AreEqual(18003000, s.Call(work).Number);
			}
			finally
			{
				System.Threading.Volatile.Write(ref done, true);
				other.Join();
			}

			Assert.Throws<ScriptInterruptedException>(() => s.DoString("while true do end"));
			AssertWorks(s);
		}

		[Test]
		public void TimeLimit_HoldsNextToAHandlerOfTheHost()
		{
			var s = new Script(CoreModules.Preset_SoftSandbox) { TimeLimitMs = 200 }; // a busy machine can take 20 ms before the first look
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
