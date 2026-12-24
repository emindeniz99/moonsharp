using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter.Debugging;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// What the VM does for an attached IDebugger. The debug server itself is tested over TCP in
	/// DotNetCoreTestRunner/Dap.
	/// </summary>
	[TestFixture]
	public class DebuggerTests
	{
		sealed class TestDebugger : IDebugger
		{
			public DebuggerCaps Caps = DebuggerCaps.CanDebugSourceCode | DebuggerCaps.HasLineBasedBreakpoints;
			public DebugService Service;
			public List<SourceCode> Sources = new List<SourceCode>();
			public int ByteCodeCount;
			public List<int> Lines = new List<int>();
			public Func<DebuggerAction.ActionType> OnStop = () => DebuggerAction.ActionType.Run;
			public Func<bool> OnError = () => false;

			public DebuggerCaps GetDebuggerCaps() { return Caps; }
			public void SetDebugService(DebugService debugService) { Service = debugService ?? Service; }
			public void SetSourceCode(SourceCode sourceCode) { Sources.Add(sourceCode); }
			public void SetByteCode(string[] byteCode) { ++ByteCodeCount; }
			public bool IsPauseRequested() { return false; }
			public Action<ScriptRuntimeException> OnException = ex => { };
			public bool SignalRuntimeException(ScriptRuntimeException ex) { OnException(ex); return OnError(); }
			public int EndedCount;
			public void SignalExecutionEnded() { ++EndedCount; }
			public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { }
			public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); }
			public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }

			public DebuggerAction GetAction(int ip, SourceRef sourceref)
			{
				Lines.Add(sourceref.FromLine);
				return new DebuggerAction() { Action = OnStop() };
			}

			/// <summary>Runs code to its first statement and sets a breakpoint, with an optional condition, on a line of it.</summary>
			public DynValue Run(Script script, string code, int line, string condition = null)
			{
				DynValue chunk = script.LoadString(code);
				Service.ResetBreakPoints(Sources.Last(), new Dictionary<int, DynamicExpression>()
				{
					{ line, condition == null ? null : script.CreateDynamicExpression(condition) }
				});
				DynValue result = script.Call(chunk);
				Lines.RemoveAt(0); // the first statement after the debugger was attached
				return result;
			}
		}

		static Script ScriptWith(TestDebugger debugger)
		{
			Script script = new Script(CoreModules.Preset_Complete);
			script.AttachDebugger(debugger);
			return script;
		}

		static string Lines(DebuggerAction.ActionType step, DebuggerCaps caps, string code)
		{
			var debugger = new TestDebugger() { Caps = caps, OnStop = () => step };
			ScriptWith(debugger).DoString(code);
			return string.Join(",", debugger.Lines.Select(l => l.ToString()).ToArray());
		}

		const DebuggerCaps ByStatement = DebuggerCaps.CanDebugSourceCode;
		const DebuggerCaps ByLine = DebuggerCaps.CanDebugSourceCode | DebuggerCaps.HasLineBasedBreakpoints;

		[Test]
		public void Debugger_DebuggerEnabled_TurnsStopsAndErrorsOffForSomeCalls()
		{
			int errors = 0;
			var debugger = new TestDebugger() { OnError = () => { ++errors; return false; } };
			Script script = ScriptWith(debugger);
			Assert.IsTrue(script.DebuggerEnabled, "attaching a debugger turns it on");
			debugger.Run(script, "function f()\n\tlocal x = 1\n\terror('e')\nend", 2);

			Func<string> call = () =>
			{
				debugger.Lines.Clear();
				errors = debugger.EndedCount = 0;
				Assert.Throws<ScriptRuntimeException>(() => script.Call(script.Globals["f"]));
				return debugger.Lines.Count + " stops, " + errors + " errors, " + debugger.EndedCount + " ends";
			};

			Assert.AreEqual("1 stops, 1 errors, 1 ends", call());
			script.DebuggerEnabled = false;
			Assert.AreEqual("0 stops, 0 errors, 0 ends", call());
			script.DebuggerEnabled = true;
			Assert.AreEqual("1 stops, 1 errors, 1 ends", call());

			script.DetachDebugger();
			Assert.IsFalse(script.DebuggerEnabled);
		}

		[Test]
		public void Debugger_ExecutionEndsOncePerCallOfTheHost()
		{
			var debugger = new TestDebugger();
			Script script = ScriptWith(debugger);
			script.DoString(@"
				function body(n) for i = 1, n do coroutine.yield(i) end end
				function loop() for i = 1, 100 do last = i end end
				local step = coroutine.wrap(body)
				step(3) step() step()
				table.sort({ 3, 1, 2 }, function(a, b) return a < b end)
				pcall(error)");
			Assert.AreEqual(1, debugger.EndedCount, "yields, callbacks and caught errors go back to Lua");

			// A coroutine that the host resumes ends when it is dead.
			Coroutine coroutine = script.CreateCoroutine(script.Globals["body"]).Coroutine;
			coroutine.Resume(1);
			Assert.AreEqual(1, debugger.EndedCount);
			coroutine.Resume();
			Assert.AreEqual(2, debugger.EndedCount);

			coroutine = script.CreateCoroutine(script.Globals["loop"]).Coroutine;
			coroutine.AutoYieldCounter = 10;
			coroutine.Resume();
			Assert.AreEqual(CoroutineState.ForceSuspended, coroutine.State);
			Assert.AreEqual(2, debugger.EndedCount);

			while (coroutine.State != CoroutineState.Dead)
				coroutine.Resume();

			Assert.AreEqual(3, debugger.EndedCount);
		}

		[Test]
		public void Debugger_DebuggerEnabled_CanChangeWhileTheScriptRuns()
		{
			var debugger = new TestDebugger();
			Script script = ScriptWith(debugger);
			script.Globals["enable"] = (Action<bool>)(on => script.DebuggerEnabled = on);
			debugger.OnStop = () => DebuggerAction.ActionType.StepOver;

			debugger.Run(script, "local x = 1\nenable(false)\nx = 3\nfor i = 1, 3000 do x = i end\nenable(true)\nx = 6\nx = 7", 7);

			// What is left of line 5 is the first thing the debugger sees again, as after attaching it there.
			Assert.AreEqual("2,5,6,7", string.Join(",", debugger.Lines.Distinct().Select(l => l.ToString()).ToArray()));
		}

		[Test]
		public void Debugger_StepIn_EntersAFunctionAtItsFirstStatement()
		{
			const string Code = @"local function f(x)
	local y = x; y = y + 1
	return y
end
return f(1)";

			// Never 1 again: the instructions that set the frame up have the function's own line.
			Assert.AreEqual("1,5,2,3,5", Lines(DebuggerAction.ActionType.StepIn, ByLine, Code));

			// A debugger without line-based breakpoints steps by statement.
			Assert.AreEqual("1,1,5,2,2,3,5", Lines(DebuggerAction.ActionType.StepIn, ByStatement, Code));
		}

		[Test]
		public void Debugger_StepOver_StaysInItsCoroutine()
		{
			Assert.AreEqual("1,5,6,7,8,9", Lines(DebuggerAction.ActionType.StepOver, ByLine, @"local co = coroutine.wrap(function()
	coroutine.yield(1)
	return 2
end)
local a = co()
local b = co()
local ok = pcall(error)
local t = { 2, 1 } table.sort(t, function(x, y) return x < y end)
return a + b"));
		}

		[Test]
		public void Debugger_StepOver_ALoopOnOneLineStopsInEveryRound()
		{
			Assert.AreEqual("1,2,2,2,3", Lines(DebuggerAction.ActionType.StepOver, ByLine, "local n = 0\nwhile n < 2 do n = n + 1 end\nreturn n"));
		}

		[Test]
		public void Debugger_StepOver_NestedBlocksDoNotGoBackToTheOuterLine()
		{
			// The jumps that end the inner blocks had the line of the block around them.
			Assert.AreEqual("1,2,3,4,5,6,7,8,4,5,6,7,8,4,9,10", Lines(DebuggerAction.ActionType.StepOver, ByLine, @"local n = 0
if n == 0 then
	n = 1
	while n < 3 do
		if n > 0 then
			n = n + 1
		end
	end
end
return n"));
		}

		[Test]
		public void Debugger_BreakpointIsHitOncePerExecutionOfItsLine()
		{
			var debugger = new TestDebugger();
			Script script = ScriptWith(debugger);
			debugger.Run(script, "local function f() return 1 end\nfor i = 1, 2 do\n\tlocal x = f() + f()\nend", 3);
			Assert.AreEqual("3,3", string.Join(",", debugger.Lines.Select(l => l.ToString()).ToArray()));
		}

		[Test]
		public void Debugger_BreakpointConditions()
		{
			// Every value but nil and false is true, as in Lua. A condition that fails stops, and is no error of the script.
			foreach (var expected in new Dictionary<string, int>() { { "i == 2", 1 }, { "0", 3 }, { "nothing", 0 }, { "i < nothing", 3 } })
			{
				var debugger = new TestDebugger();
				DynValue result = debugger.Run(ScriptWith(debugger), "for i = 1, 3 do\n\tlocal x = i\nend\nreturn 'done'", 2, expected.Key);
				Assert.AreEqual(expected.Value, debugger.Lines.Count, expected.Key);
				Assert.AreEqual("done", result.String);
			}
		}

		[Test]
		public void Debugger_BreakpointFilterDecidesWithoutEndingAStep()
		{
			var debugger = new TestDebugger() { OnStop = () => DebuggerAction.ActionType.StepOver };
			Script script = ScriptWith(debugger);
			int asked = 0;
			debugger.Service.BreakpointFilter = b => { ++asked; return false; };
			debugger.Run(script, "local function f()\n\treturn 1\nend\nlocal x = f()\nreturn x", 2);
			Assert.AreEqual(1, asked);
			Assert.AreEqual("4,5", string.Join(",", debugger.Lines.Select(l => l.ToString()).ToArray()));
		}

		[Test]
		public void Debugger_StopsAtAGoto()
		{
			var debugger = new TestDebugger();
			Script script = ScriptWith(debugger);
			debugger.Run(script, "local n = 0\n::again::\nn = n + 1\nif n > 2 then return end\ngoto again", 5);
			Assert.AreEqual("5,5", string.Join(",", debugger.Lines.Select(l => l.ToString()).ToArray()));
		}

		[Test]
		public void Debugger_LocalsAndUpvaluesOfACoroutine()
		{
			var debugger = new TestDebugger();
			Script script = ScriptWith(debugger);
			string seen = "";
			debugger.OnStop = () =>
			{
				if (debugger.Lines.Count > 1)
				{
					List<WatchItem> locals = debugger.Service.GetLocals(0);
					seen = string.Join(" ", locals.Concat(debugger.Service.GetUpvalues(0)).Where(i => i.Name != "_ENV")
						.Select(i => i.Name + "=" + (i.Value == null ? "?" : i.Value.ToString())).ToArray());
					debugger.Service.SetVariable(locals[0].LValue, DynValue.NewNumber(5), 0);
				}

				return DebuggerAction.ActionType.Run;
			};
			DynValue result = debugger.Run(script, @"local up = 1
return coroutine.wrap(function(a)
	local b = a
	local c = up
	return a + b + c
end)(10)", 4);
			Assert.AreEqual("a=10 b=10 c=? up=1", seen);
			Assert.AreEqual(16, result.Number); // 5 + 10 + 1
		}

		[Test]
		public void Debugger_KnowsWhetherAnErrorIsCaught()
		{
			foreach (var expected in new Dictionary<string, bool>()
			{
				{ "error('x')", false },
				{ "pcall(function() error('x') end)", true },
				{ "xpcall(function() error('x') end, print)", true },
				{ "coroutine.resume(coroutine.create(function() error('x') end))", true },
				{ "coroutine.wrap(function() error('x') end)()", false },
				{ "pcall(coroutine.wrap(function() error('x') end))", true },
				{ "table.sort({ 1, 2 }, function() error('x') end)", false },
				{ "pcall(table.sort, { 1, 2 }, function() error('x') end)", true },
			})
			{
				var debugger = new TestDebugger();
				var caught = new List<bool>();
				debugger.OnError = () => { caught.Add(debugger.Service.IsErrorCaught()); return false; };

				try
				{
					ScriptWith(debugger).DoString(expected.Key);
				}
				catch (ScriptRuntimeException)
				{
					Assert.IsFalse(expected.Value, expected.Key);
				}

				// One signal per error, however many C# functions it passes.
				Assert.AreEqual(1, caught.Count, expected.Key);
				Assert.AreEqual(expected.Value, caught[0], expected.Key);
			}
		}

		[Test]
		public void Debugger_StopsWhereAnErrorIsRaised()
		{
			var debugger = new TestDebugger() { OnError = () => true };
			Script script = ScriptWith(debugger);
			script.DoString("local ok = pcall(function(t)\n\treturn t.x.y\nend, {})\nreturn ok");
			Assert.AreEqual("1,2", string.Join(",", debugger.Lines.Select(l => l.ToString()).ToArray()));
		}

		[Test]
		public void Debugger_CanBeDetachedWhileTheScriptIsStopped()
		{
			var debugger = new TestDebugger();
			Script script = ScriptWith(debugger);
			debugger.OnStop = () => { script.DetachDebugger(); return DebuggerAction.ActionType.StepIn; };
			Assert.AreEqual(3, script.DoString("local a = 1\nlocal b = 2\nreturn a + b").Number);
			Assert.AreEqual(1, debugger.Lines.Count);
		}

		[Test]
		public void Debugger_GetsSourceAndBytecodeOnlyWhenItAsks()
		{
			// Every load writes the whole bytecode out as text for a debugger that wants it (upstream #261).
			foreach (var caps in new[] { DebuggerCaps.CanDebugSourceCode, DebuggerCaps.CanDebugByteCode })
			{
				var debugger = new TestDebugger() { Caps = caps };
				Script script = ScriptWith(debugger);
				int sources = debugger.Sources.Count, byteCodes = debugger.ByteCodeCount;
				script.LoadString("return 1");
				Assert.AreEqual(caps == DebuggerCaps.CanDebugSourceCode ? 1 : 0, debugger.Sources.Count - sources);
				Assert.AreEqual(caps == DebuggerCaps.CanDebugByteCode ? 1 : 0, debugger.ByteCodeCount - byteCodes);
			}
		}

		[Test]
		public void Debugger_SeesAnExceptionOfACSharpFunctionAndTheHostGetsItAsBefore()
		{
			foreach (string code in new[]
			{
				"local x = 1\nboom()",
				"local x = 1\nlocal ok = pcall(boom)",
				"local x = 1\nlocal ok = pcall(function() boom() end)",
				"table.sort({ 1, 2 },\nfunction() boom() end)", // through two loops of the VM
				"local co = coroutine.create(\nfunction() boom() end)\ncoroutine.resume(co)",
				"local t = setmetatable({}, { __index = function() again() end })\nreturn t.x",
			})
			{
				var thrown = new NullReferenceException("nothing there");
				var seen = new List<ScriptRuntimeException>();
				bool caught = true;
				var debugger = new TestDebugger() { OnException = seen.Add };
				debugger.OnError = () => { caught = debugger.Service.IsErrorCaught(); return true; };
				Script script = ScriptWith(debugger);
				script.Globals["boom"] = (Action)(() => { throw thrown; });
				script.Globals["again"] = (Action)(() => { try { script.DoString("boom()"); } catch (NullReferenceException) { throw; } });
				debugger.OnStop = () => DebuggerAction.ActionType.Run;

				Assert.AreSame(thrown, Assert.Throws<NullReferenceException>(() => script.DoString(code)), code);
				Assert.AreEqual(1, seen.Count, "one signal, however many loops it passes: " + code);
				Assert.AreSame(thrown, seen[0].InnerException);
				Assert.AreEqual("NullReferenceException: nothing there", seen[0].Message);
				Assert.IsFalse(caught, "no pcall catches it: " + code);
				Assert.IsTrue(debugger.Lines.Last() == (code.Contains("again") ? 1 : 2), code + ": " + debugger.Lines.Last());

				// The script goes on as after any other exception.
				Assert.AreEqual(3, script.DoString("return 1 + 2").Number);
			}
		}
	}
}
