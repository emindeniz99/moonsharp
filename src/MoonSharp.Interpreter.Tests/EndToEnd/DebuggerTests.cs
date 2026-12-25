using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
			public Queue<DebuggerAction> Requests = new Queue<DebuggerAction>(); // carried out before OnStop is asked
			public Dictionary<WatchType, List<WatchItem>> Shown = new Dictionary<WatchType, List<WatchItem>>();
			public Func<bool> OnError = () => false;

			public DebuggerCaps GetDebuggerCaps() { return Caps; }
			public void SetDebugService(DebugService debugService) { Service = debugService ?? Service; }
			public void SetSourceCode(SourceCode sourceCode) { Sources.Add(sourceCode); }
			public string[] ByteCode;
			public void SetByteCode(string[] byteCode) { ++ByteCodeCount; ByteCode = byteCode; }
			public int PauseAsked;
			public Func<bool> OnPause = () => false;
			public bool IsPauseRequested() { ++PauseAsked; return OnPause(); }
			public Action<ScriptRuntimeException> OnException = ex => { };
			public bool SignalRuntimeException(ScriptRuntimeException ex) { OnException(ex); return OnError(); }
			public int EndedCount;
			public void SignalExecutionEnded() { ++EndedCount; }
			public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { Shown[watchType] = items.ToList(); }
			public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); }
			public List<int> Breakpoints = new List<int>(); // the lines, as last refreshed
			public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { Breakpoints = refs.Select(r => r.FromLine).ToList(); }

			public DebuggerAction GetAction(int ip, SourceRef sourceref)
			{
				if (Requests.Count > 0)
					return Requests.Dequeue();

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

		// ---- a debugger with nothing to look for (no breakpoint, no step, no pause) does not look ----------------

		const string LongLoop = "local n = 0\nfor i = 1, 100000 do\n  n = n + i % 7\nend\nreturn n";

		[Test]
		public void Debugger_WithNothingToLookFor_IsNotAskedAtEachInstruction()
		{
			var debugger = new TestDebugger();
			DynValue result = ScriptWith(debugger).DoString(LongLoop);

			Assert.AreEqual(300000, result.Number);
			Assert.AreEqual("1", string.Join(",", debugger.Lines)); // the first statement after it was attached
			// It was asked for a pause before each of 300,000 instructions; now when the call begins and every 10,000.
			Assert.Less(debugger.PauseAsked, 200);
		}

		[Test]
		public void Debugger_APauseThatComesWhileItRests_StopsTheLoop()
		{
			var debugger = new TestDebugger();
			// The pause comes the second time the running loop asks, as from another thread; the stop takes it back.
			bool running = false, pause = false;
			int asked = 0;
			debugger.OnPause = () => pause || (pause = running && ++asked == 2);
			debugger.OnStop = () => { running = !running; pause = false; return DebuggerAction.ActionType.Run; };

			DynValue result = ScriptWith(debugger).DoString(LongLoop);

			Assert.AreEqual(300000, result.Number);
			Assert.AreEqual("1,3", string.Join(",", debugger.Lines));
			Assert.Less(debugger.PauseAsked, 200); // and it rests again after the stop
		}

		[Test]
		public void Debugger_ABreakpointSetWhileItRests_IsHitInTheNextLine()
		{
			var debugger = new TestDebugger();
			Script script = ScriptWith(debugger);
			script.Globals["mark"] = (Action)(() => debugger.Service.ResetBreakPoints(debugger.Sources.Last(), new Dictionary<int, DynamicExpression>() { { 4, null } }));
			// Without breakpoints again from the stop on.
			debugger.OnStop = () =>
			{
				if (debugger.Lines.Count > 1)
					debugger.Service.ResetBreakPoints(debugger.Sources.Last(), new Dictionary<int, DynamicExpression>());

				return DebuggerAction.ActionType.Run;
			};

			DynValue result = script.DoString("local n = 0\nfor i = 1, 100000 do n = n + i % 7 end\nmark()\nn = n + 1\nfor i = 1, 100000 do n = n + i % 7 end\nreturn n");

			Assert.AreEqual(600001, result.Number);
			Assert.AreEqual("1,4", string.Join(",", debugger.Lines));
			Assert.Less(debugger.PauseAsked, 200);
		}

		static void TrapsInRegisterCode(Script script)
		{
			object processor = typeof(Script).GetField("m_MainProcessor", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(script);
			object context = processor.GetType().GetField("m_Debug", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(processor);
			context.GetType().GetField("RegisterTraps").SetValue(context, true);
		}

		// Steps from a stop at a trap go on in stack code from the next statement.
		[Test]
		public void Debugger_AStepFromABreakpointInRegisterCode_StopsWhereStackCodeDoes()
		{
			var lines = new string[2];

			for (int k = 0; k < 2; k++)
			{
				var debugger = new TestDebugger();
				Script script = ScriptWith(debugger);
				script.DoString("local function g(x)\n  return x + 1\nend\nfunction f(n)\n  local sum = 0\n  for i = 1, n do\n    sum = g(sum)\n    sum = sum + i\n  end\n  return sum\nend");

				if (k == 1)
					TrapsInRegisterCode(script);

				debugger.Service.ResetBreakPoints(debugger.Sources.Last(), new Dictionary<int, DynamicExpression>() { { 7, null } });
				debugger.Lines.Clear();
				int stops = 0;
				debugger.OnStop = () =>
				{
					// From the second stop on only steps stop it.
					if (++stops == 2)
						debugger.Service.ResetBreakPoints(debugger.Sources.Last(), new Dictionary<int, DynamicExpression>());

					return stops == 1 || stops > 8 ? DebuggerAction.ActionType.Run : stops < 6 ? DebuggerAction.ActionType.StepIn : DebuggerAction.ActionType.StepOver;
				};
				Assert.AreEqual(1325.0, script.Call(script.Globals["f"], 50).Number);
				lines[k] = string.Join(",", debugger.Lines);
			}

			Assert.AreEqual("7,7,2,7,8,9,7,8,9", lines[0]);
			// One difference: after the return of g the step ends at the next statement. Stack code can stop in the rest of
			// line 7, where the result is stored.
			Assert.AreEqual("7,7,2,8,9,7,8,9,7", lines[1]);
		}

		// A proof for docs/research/2026-12-24-debugger-registers.md: the breakpoint is a trap in the register code of f,
		// the debugger does not look at the instructions, and f is register code before and after each stop.
		[Test]
		public void Debugger_ABreakpointInRegisterCode_IsHitWhileTheDebuggerRests()
		{
			var debugger = new TestDebugger();
			Script script = ScriptWith(debugger);
			script.DoString("function f(n)\n  local sum = 0\n  for i = 1, n do\n    local twice = i * 2\n    sum = sum + twice\n  end\n  return sum\nend");

			TrapsInRegisterCode(script);

			debugger.Service.ResetBreakPoints(debugger.Sources.Last(), new Dictionary<int, DynamicExpression>() { { 5, null } });
			var seen = new List<string>();
			debugger.PauseAsked = 0;
			debugger.Lines.Clear();
			debugger.OnStop = () =>
			{
				seen.Add(string.Join(" ", debugger.Service.GetLocals(0).Where(l => l.Value != null).Select(l => l.Name + "=" + l.Value.ToPrintString()))
					+ " in " + string.Join("<", debugger.Shown[WatchType.CallStack].Select(c => c.Name)));

				// The third stop changes a local, the fourth takes the breakpoint away.
				if (seen.Count == 3)
					debugger.Service.SetVariable(debugger.Service.GetLocals(0).First(l => l.Name == "sum").LValue, DynValue.NewNumber(1000), 0);

				if (seen.Count == 4)
					debugger.Service.ResetBreakPoints(debugger.Sources.Last(), new Dictionary<int, DynamicExpression>());

				return DebuggerAction.ActionType.Run;
			};

			DynValue result = script.Call(script.Globals["f"], 100000);

			Assert.AreEqual("n=100000 sum=0 i=1 twice=2 in f|n=100000 sum=2 i=2 twice=4 in f|n=100000 sum=6 i=3 twice=6 in f|n=100000 sum=1006 i=4 twice=8 in f",
				string.Join("|", seen.Select(s => s.Substring(0, s.IndexOf("<") < 0 ? s.Length : s.IndexOf("<")))));
			Assert.AreEqual("5,5,5,5", string.Join(",", debugger.Lines));
			Assert.AreEqual(100000.0 * 100001 + 1000 - 6, result.Number);
			// 300,000 instructions of register code: the debugger was asked every 10,000, not before each.
			Assert.Less(debugger.PauseAsked, 100);
		}

		[Test]
		public void Debugger_AStepFromAnErrorStopWhileItRests_StopsInTheNextLine()
		{
			var debugger = new TestDebugger() { OnError = () => true };
			int stops = 0;
			debugger.OnStop = () => ++stops == 2 ? DebuggerAction.ActionType.StepOver : DebuggerAction.ActionType.Run;

			DynValue result = ScriptWith(debugger).DoString("local n = 0\nfor i = 1, 30000 do n = n + 1 end\nlocal ok = pcall(function()\n  error('x')\nend)\nn = n + 1\nreturn n");

			Assert.AreEqual(30001, result.Number);
			Assert.AreEqual("1,4,3", string.Join(",", debugger.Lines)); // the error, then the rest of the line with pcall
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

		// DynValue.NewNumber(5) is an integer, which a Lua 5.2 script does not have (NumberEntryTests).
		[Test]
		public void Debugger_SetVariableGivesALua52ScriptAFloat()
		{
			foreach (LuaVersion version in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				var debugger = new TestDebugger();
				var script = new Script(CoreModules.Preset_Complete, version);
				script.AttachDebugger(debugger);
				debugger.OnStop = () =>
				{
					foreach (WatchItem item in debugger.Service.GetLocals(0).Concat(debugger.Service.GetUpvalues(0)).Where(i => i.Name == "a" || i.Name == "up"))
						debugger.Service.SetVariable(item.LValue, DynValue.NewNumber(5), 0);

					return DebuggerAction.ActionType.Run;
				};
				DynValue result = debugger.Run(script, @"local up = 1
local function f(a)
	return a, up
end
return f(1)", 3);
				Assert.AreEqual("5 5", string.Join(" ", result.Tuple.Select(v => v.Number.ToString()).ToArray()), version.ToString());
				Assert.IsTrue(result.Tuple.All(v => v.IsInteger == (version == LuaVersion.Lua55)), version.ToString());
			}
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
		public void Debugger_GetsTheBytecodeOfALoopInLuausSyntax()
		{
			// The name of the instruction that starts the loop is longer than the column of the names, and it has
			// an operand to print after it.
			var debugger = new TestDebugger() { Caps = DebuggerCaps.CanDebugByteCode };
			Script script = ScriptWith(debugger);
			script.Options.LuauFeatures = LuauFeatures.GeneralizedIteration;

			Assert.AreEqual(3, script.DoString("local n = 0 for k, v in { 1, 2 } do n = n + v end return n").Number);
			Assert.IsTrue(debugger.ByteCode.Contains("ITERPREPLUAU 1"));
			Assert.AreEqual(3, script.DoString("local n = 0 for k, v in next, { 1, 2 } do n = n + v end return n").Number);
			Assert.IsTrue(debugger.ByteCode.Contains("ITERPREPLUAU 3"));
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

		[Test]
		public void Debugger_IsToldOfEverySourceOnce()
		{
			// A debugger can only show and stop in code it was told of: what was loaded before it came, a chunk,
			// and a function the host compiles from text.
			var debugger = new TestDebugger() { Caps = DebuggerCaps.CanDebugSourceCode | DebuggerCaps.CanDebugByteCode };
			Script script = new Script(CoreModules.Preset_Complete);
			script.DoString("return 1", null, "before");
			script.AttachDebugger(debugger);
			Assert.AreEqual("before", debugger.Sources.Last().Name);
			Assert.AreEqual(1, debugger.ByteCodeCount, "attaching sends the bytecode there is");

			script.LoadString("return 2", null, "chunk");
			Assert.AreEqual("chunk", debugger.Sources.Last().Name);
			Assert.AreEqual(2, debugger.ByteCodeCount);

			script.LoadFunction("function() return 3 end", null, "function");
			StringAssert.EndsWith("function", debugger.Sources.Last().Name);
			Assert.AreEqual(3, debugger.ByteCodeCount);
			Assert.AreEqual(debugger.Sources.Count, debugger.Sources.Distinct().Count());
		}

		static DebuggerAction Request(DebuggerAction.ActionType type, SourceCode source, int line, int column)
		{
			return new DebuggerAction() { Action = type, SourceID = source.SourceID, SourceLine = line, SourceCol = column };
		}

		[Test]
		public void Debugger_ABreakpointSetAtAPlaceIsInTheStatementsThere()
		{
			// The remote debugger names a line and a column. A place inside a statement means that statement;
			// a place in none means the nearest one, never both.
			const string code = "local a = 1\n\n\nlocal b = 2\nlocal c = 3";

			foreach (var place in new[] { new[] { 4, 3, 4 }, new[] { 5, 3, 5 }, new[] { 3, 0, 4 } })
			{
				var debugger = new TestDebugger();
				Script script = ScriptWith(debugger);
				DynValue chunk = script.LoadString(code);
				SourceCode source = debugger.Sources.Last();
				Func<string> breakpoints = () => string.Join(",", debugger.Breakpoints.Distinct().Select(l => l.ToString()).ToArray());

				debugger.Requests.Enqueue(Request(DebuggerAction.ActionType.SetBreakpoint, source, place[0], place[1]));
				script.Call(chunk);
				Assert.AreEqual(place[2].ToString(), breakpoints(), "at " + place[0]);
				Assert.AreEqual("1," + place[2], string.Join(",", debugger.Lines.Select(l => l.ToString()).ToArray()), "stops for " + place[0]);

				debugger.Requests.Enqueue(Request(DebuggerAction.ActionType.ToggleBreakpoint, source, place[0], place[1]));
				script.Call(chunk);
				Assert.AreEqual("", breakpoints(), "toggled off at " + place[0]);
			}
		}

		[Test]
		public void Debugger_ShowsTheCoroutinesThatRunAndTheFrameAskedFor()
		{
			var debugger = new TestDebugger();
			Script script = ScriptWith(debugger);
			DynValue chunk = script.LoadString(@"
				local function inner()
					local deep = 1
					deep = 2
				end
				local function outer()
					local high = 1
					inner()
				end
				co = coroutine.create(outer)
				coroutine.resume(co)");
			debugger.Service.ResetBreakPoints(debugger.Sources.Last(), new Dictionary<int, DynamicExpression>() { { 4, null } });
			Func<string> locals = () => string.Join(",", debugger.Shown[WatchType.Locals].Select(i => i.Name).ToArray());
			var shown = new List<string>();
			int stops = 0;

			debugger.OnStop = () =>
			{
				if (++stops == 2)
				{
					foreach (int frame in new[] { 0, 1, -1, debugger.Shown[WatchType.CallStack].Count })
					{
						int asked = frame;
						debugger.Requests.Enqueue(new DebuggerAction() { Action = DebuggerAction.ActionType.ViewFrame, StackFrame = asked });
					}

					Assert.Less(0, debugger.Shown[WatchType.VStack].Count, "the function called is on the stack");
					shown.Add(locals());
					shown.Add(string.Join(",", debugger.Shown[WatchType.Threads].Select(i => i.Name).ToArray()));
					return DebuggerAction.ActionType.Refresh;
				}

				if (stops == 3)
					shown.Add(locals());

				return DebuggerAction.ActionType.Run;
			};

			script.Call(chunk);
			Assert.AreEqual(3, stops);
			Assert.AreEqual("deep", shown[0]);
			Assert.AreEqual("coroutine #" + script.Globals.Get("co").Coroutine.ReferenceID, shown[1], "the threads that run");
			Assert.AreEqual("high", shown[2], "a frame there is not leaves the last one on show");
		}

		[Test]
		public void Debugger_ADumpHasThePlacesForBreakpointsOfItsSource()
		{
			// Every kind of statement, a function and an end on a line of its own.
			const string code = "local function f(a)\n\tlocal b = a\n\tif b then\n\t\tb = 2\n\telse\n\t\tb = 3\n\tend\n\n\treturn b\nend\n" +
				"for i = 1, 2 do\n\tf(i)\nend\nwhile not f(1) do\n\tf(2)\nend\nrepeat\n\tlocal x = f(3)\nuntil x\ngoto out\ndo local t = {\n\t1,\n\t2,\n} end\n::out::\nreturn f(\n\tf(1)\n\t+ f(2))";
			var stops = new List<string>();

			// Lua's error locations give single instructions a line of their own, which is no place to stop.
			foreach (bool dumped in new[] { false, true, false, true })
			{
				var debugger = new TestDebugger() { OnStop = () => DebuggerAction.ActionType.StepIn };
				Script script = ScriptWith(debugger);
				script.Options.UseLuaErrorLocations = stops.Count >= 2;
				DynValue chunk = script.LoadString(code);

				if (dumped)
				{
					var stream = new System.IO.MemoryStream();
					script.Dump(chunk, stream);
					stream.Position = 0;
					chunk = script.LoadStream(stream);
				}

				string places = string.Join(",", debugger.Service.GetBreakpointLines(debugger.Sources.Last()).Select(l => l.ToString()).ToArray());
				script.Call(chunk);
				stops.Add(places + " | " + string.Join(",", debugger.Lines.Select(l => l.ToString()).ToArray()));
			}

			Assert.AreEqual(stops[0], stops[1]);
			Assert.AreEqual(stops[2], stops[3]);
			Assert.AreEqual(stops[0], stops[2]);
		}

		[Test]
		public void Debugger_ALocalOfTheLastIterationIsNotShownBeforeItIsDeclaredAgain()
		{
			foreach (string head in new[] { "for i = 1, 2 do", "for _, i in ipairs({ 1, 2 }) do", "local i = 0 while i < 2 do i = i + 1" })
			{
				var debugger = new TestDebugger();
				Script script = ScriptWith(debugger);
				var seen = new List<string>();
				int stops = 0;

				// A step stops, then the values are asked for.
				debugger.OnStop = () =>
				{
					if (stops++ % 2 == 0)
						return DebuggerAction.ActionType.Refresh;

					if (debugger.Lines.Last() == 2)
						seen.Add(string.Join(",", debugger.Shown[WatchType.Locals].Where(w => w.Value != null && (w.Name == "x" || w.Name == "y")).Select(w => w.Name).ToArray()));

					return DebuggerAction.ActionType.StepIn;
				};

				script.DoString(head + "\n\tlocal x = i\n\tlocal y = x\nend");
				Assert.AreEqual(2, seen.Count, head);
				Assert.AreEqual("|", string.Join("|", seen.ToArray()), head);
			}
		}

		[Test]
		public void Debugger_ResetBreakPointsTakesTheOnesBeforeAway()
		{
			var debugger = new TestDebugger();
			Script script = ScriptWith(debugger);
			DynValue chunk = script.LoadString("local a = 1\nlocal b = 2\nlocal c = 3");
			var stops = new List<string>();

			foreach (int[] lines in new[] { new[] { 2, 3 }, new[] { 3 }, new int[0] })
			{
				debugger.Service.ResetBreakPoints(debugger.Sources.Last(), lines.ToDictionary(l => l, l => (DynamicExpression)null));
				debugger.Lines.Clear();
				script.Call(chunk);
				stops.Add(string.Join(",", debugger.Lines.Select(l => l.ToString()).ToArray()));
			}

			// The first run also stops at its first statement, as the debugger has just been attached.
			Assert.AreEqual("1,2,3|3|", string.Join("|", stops.ToArray()));
		}
	}
}
