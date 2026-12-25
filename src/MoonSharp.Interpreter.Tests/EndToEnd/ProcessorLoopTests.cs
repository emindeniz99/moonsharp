using System.Collections.Generic;
using System;
using System.Reflection;
using System.Runtime.Serialization;
using MoonSharp.Interpreter.Debugging;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// What the processor loop must keep doing however it fetches instructions: run code that load()
	/// adds while it runs, notice a debugger attached mid-run on the next instruction, and auto-yield
	/// after exactly the same number of instructions.
	/// </summary>
	[TestFixture]
	public class ProcessorLoopTests
	{
		[Test]
		public void ProcessorLoop_RunsCodeLoadedWhileRunning()
		{
			// Each load() appends a chunk to the bytecode while this loop runs; 400 of them grow it past
			// several sizes. The loop calls new and old functions alike.
			DynValue r = new Script().DoString(@"
				local fs, s = {}, 0
				for i = 1, 400 do
					fs[i] = load('return function(x) local y = x * 2 return y + ' .. i .. ' end')()
					s = s + fs[i](1) + fs[i > 50 and i - 50 or 1](0)
				end
				return s, fs[1](10), fs[400](10)");

			double expected = 0;
			for (int i = 1; i <= 400; i++)
				expected += 2 + i + (i > 50 ? i - 50 : 1);

			Assert.AreEqual(expected, r.Tuple[0].Number);
			Assert.AreEqual(21, r.Tuple[1].Number);
			Assert.AreEqual(420, r.Tuple[2].Number);
		}

		[Test]
		public void ProcessorLoop_RunsCodeLoadedByTheHostFromACallback()
		{
			Script s = new Script();
			int n = 0;
			s.Globals["make"] = DynValue.NewCallback((ctx, args) => s.LoadString("return " + (++n) + " * ..."));

			DynValue r = s.DoString(@"
				local total = 0
				for i = 1, 200 do total = total + make()(i) end
				return total");

			double expected = 0;
			for (int i = 1; i <= 200; i++)
				expected += i * i;

			Assert.AreEqual(expected, r.Number);
		}

		sealed class RecordingDebugger : IDebugger
		{
			public int Actions;
			public bool MarkedBeforeFirstAction;
			public bool Marked;

			public DebuggerCaps GetDebuggerCaps() { return DebuggerCaps.CanDebugSourceCode; }
			public void SetDebugService(DebugService debugService) { }
			public void SetSourceCode(SourceCode sourceCode) { }
			public void SetByteCode(string[] byteCode) { }
			public bool IsPauseRequested() { return false; }
			public bool SignalRuntimeException(ScriptRuntimeException ex) { return false; }
			public void SignalExecutionEnded() { }
			public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { }
			public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); }
			public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }

			public DebuggerAction GetAction(int ip, SourceRef sourceref)
			{
				if (Actions++ == 0)
					MarkedBeforeFirstAction = Marked;

				return new DebuggerAction() { Action = DebuggerAction.ActionType.Run };
			}
		}

		[Test]
		public void ProcessorLoop_DebuggerAttachedMidRunStopsAtTheNextInstruction()
		{
			Script s = new Script();
			var debugger = new RecordingDebugger();
			s.Globals["attach"] = DynValue.NewCallback((ctx, args) => { s.AttachDebugger(debugger); return DynValue.Nil; });
			s.Globals["mark"] = DynValue.NewCallback((ctx, args) => { debugger.Marked = true; return DynValue.Nil; });

			s.DoString(@"
				local x = 0
				for i = 1, 10 do x = x + i end
				attach()
				mark()
				for i = 1, 10 do x = x + i end
				return x");

			Assert.Greater(debugger.Actions, 0, "the debugger was never asked for an action");
			Assert.IsFalse(debugger.MarkedBeforeFirstAction, "the next statement ran before the debugger was consulted");
		}

		const string AutoYieldCode = @"
			local function fib(n) if n < 2 then return n end return fib(n - 1) + fib(n - 2) end
			return function() local s = 0 for i = 1, 3 do s = s + fib(10) end return s end";

		static int AutoYieldCycles(long counter)
		{
			Script s = new Script(CoreModules.None);
			s.Options.RegisterVm = false; // this counts instructions of the stack code
			DynValue fn = s.DoString(AutoYieldCode);
			DynValue co = s.CreateCoroutine(fn);
			co.Coroutine.AutoYieldCounter = counter;

			int cycles = 0;
			DynValue r = co.Coroutine.Resume();

			while (r.Type == DataType.YieldRequest)
			{
				cycles++;
				r = co.Coroutine.Resume();
			}

			Assert.AreEqual(165, r.Number);
			return cycles;
		}

		[Test]
		public void ProcessorLoop_AutoYieldCountsEveryInstruction()
		{
			// A yield comes after exactly AutoYieldCounter instructions, so the totals are the same however
			// the loop fetches. 8270 with the List-based loop; 2 fewer since the for loop clears its block
			// once before its 3 iterations instead of at the start of each; 8257 since the ForLoop opcode
			// ends an iteration in one instruction instead of five; 6133 since `n < 2` and its branch are one
			// fused instruction instead of five; 5071 since `n - 1` and `n - 2` are one instruction each;
			// 3477 since a call starts the function it calls; 3208 since jumps go to the instruction that runs
			// next; 2937 since `return n` is one instruction.
			Assert.AreEqual(2937, AutoYieldCycles(1));
			Assert.AreEqual(419, AutoYieldCycles(7));
			Assert.AreEqual(29, AutoYieldCycles(100));
		}

		[Test]
		public void ProcessorLoop_AutoYieldCountsAfterAnInnerLoop()
		{
			// The comparator runs in a loop of its own, which counts no yields and shares the countdown of the
			// script. Every instruction of the coroutine after it still counts.
			Func<int, int> yields = n =>
			{
				Script s = new Script();
				DynValue co = s.CreateCoroutine(s.DoString(@"return function(n)
					local t = { 3, 1, 2 }
					table.sort(t, function(a, b) return a < b end)
					local s = 0
					for i = 1, n do s = s + t[1] end
					return s
				end"));
				co.Coroutine.AutoYieldCounter = 1;

				int count = 0;

				for (DynValue r = co.Coroutine.Resume(n); r.Type == DataType.YieldRequest; r = co.Coroutine.Resume())
					count++;

				return count;
			};

			int hundredIterations = yields(101) - yields(1);
			Assert.IsTrue(hundredIterations >= 100);
			Assert.AreEqual(hundredIterations, yields(201) - yields(101));
		}

		[Test]
		public void ProcessorLoop_InterruptsComeWhenAutoYieldingCoroutinesRun()
		{
			// The handler is called every 10,000 instructions of the script, however they are divided between
			// a coroutine that yields by itself and the code that resumes it.
			Script s = new Script();
			var seen = new List<long>();
			// After a slow C# function, as step() can be the first time, it gets its last count again.
			s.Options.InterruptHandler = n => { if (seen.Count == 0 ? n > 1 : n != seen[seen.Count - 1]) seen.Add(n); return false; };
			DynValue co = s.CreateCoroutine(s.DoString("return function() while true do end end"));
			co.Coroutine.AutoYieldCounter = 100;
			s.Globals["step"] = DynValue.NewCallback((ctx, args) => { co.Coroutine.Resume(); return DynValue.Nil; });
			s.DoString("for i = 1, 1000 do step() end");

			Assert.Greater(seen.Count, 9);

			for (int i = 1; i < seen.Count; i++)
				Assert.AreEqual(10000, seen[i] - seen[i - 1]);
		}

		[Test]
		public void ProcessorLoop_OneValueIsTakenFromTheResultsOfACall()
		{
			// A single value is copied as it is; no result is nil, and of several results the first counts.
			DynValue r = new Script().DoString(@"
				local function none() end
				local function two() return 'a', 'b' end
				local function falseFirst() return false, true end
				local function kind(x) return type(x) end
				local function count(x) return select('#', x) end
				local function truth(f) if f() then return 'yes' end return 'no' end

				local a, b = none(), two()
				local c = none()
				local out = { type(a), b, type(c) }
				a = two() b = none()
				out[#out + 1] = a
				out[#out + 1] = type(b)
				out[#out + 1] = kind(none())
				out[#out + 1] = kind(two())
				out[#out + 1] = count(none()) .. count(none(), 1) .. count(two(), 1) .. count(two())
				out[#out + 1] = truth(none) .. truth(two) .. truth(falseFirst)
				out[#out + 1] = tostring(not none()) .. tostring(not two()) .. tostring(not falseFirst())
				out[#out + 1] = tostring(none() or 'or') .. tostring(two() and 'and') .. tostring(falseFirst() or 'or')
				while falseFirst() do error('a list of results is not its first one') end
				repeat until two()
				return table.concat(out, ' ')");

			Assert.AreEqual("nil a nil a nil nil string 1111 noyesno truefalsetrue orandor", r.String);
		}

		[Test]
		public void ProcessorLoop_ANilIsANilWhateverItsSlotHeldBefore()
		{
			// The slot of a local that is not declared yet holds a nil the debugger can tell from others. No
			// comparison, key or library function may see a difference.
			DynValue r = new Script().DoString(@"
				local out, n = {}, 0
				local function late() return nothing end
				local function none() end
				do local x, y = 5, 'text' end
				do
					::again::
					local a
					local b = nil
					local c = late()
					local d = none()
					local e = select(1, a)
					local t = {}
					for _, v in ipairs({ 'a == b', 'a == c', 'a == d', 'b == nil', 'a == nil' }) do t[#t + 1] = dynamic.eval(v) and 'T' or 'F' end
					t[#t + 1] = (a == b and a == c and a == d and a == e and nil == a) and 'T' or 'F'
					t[#t + 1] = rawequal(a, c) and rawequal(nil, a) and 'T' or 'F'
					if a ~= b or b ~= d or a ~= nil then t[#t + 1] = 'different' end
					t[#t + 1] = type(a) .. tostring(b) .. select('#', a, b, c, d, e)
					t[#t + 1] = tostring(pcall(function() local u = {} u[a] = 1 end)) .. tostring(({})[a])
					t[#t + 1] = tostring(dynamic.eval('notDeclaredYet'))
					out[#out + 1] = table.concat(t)
					n = n + 1
					local notDeclaredYet = n
					a, b, c, d, e = n, {}, 'x', true, n
					if n < 3 then goto again end
				end
				local i = 0
				repeat local p, q i = i + 1 out[#out + 1] = tostring(p == q and p == nil) p, q = i, 'q' until i == 2
				return table.concat(out, ' ')");

			const string round = "TTTTTTTnilnil5falsenilnil";
			Assert.AreEqual(round + " " + round + " " + round + " true true", r.String);
		}

		[Test]
		public void ProcessorLoop_LeavesNoObjectInAFreeSlot()
		{
			// A slot is not always wiped when its value goes, so the object in it must be: the stack would keep
			// it alive. The same holds for a slot that changes from an object to a number.
			Script s = new Script();
			s.Options.RegisterVm = false; // registers: RegisterVm_LetsGoOfObjectsWhileTheCallRuns
			int checks = 0;

			s.Globals["check"] = (System.Action)(() =>
			{
				checks++;
				CheckValueStack(s);
			});

			s.DoString(@"
				local function deep(n, t) if n == 0 then check() return t end return (deep(n - 1, { t })) end
				local t = { x = {}, 'a', {} }
				for i = 1, 3 do
					local v = { i }
					v = i
					v = v + 1
					local w, u = t.x, t[2]
					w = 'a' .. i < 'b'
					u = not u
					t.x = { deep(i * 20, v) }
					t[2] = { v }
					if t.x and t[1] == 'a' then check() end
				end
				pcall(function() local e = {} error(e) end)
				check()");

			CheckValueStack(s);
			Assert.AreEqual(7, checks);
		}

		static void CheckValueStack(Script script)
		{
			object stack = Field(Field(script, "m_MainProcessor"), "m_ValueStack");
			System.Array items = (System.Array)Field(stack, "Items");
			int count = (int)Field(stack, "Count");

			for (int i = 0; i < items.Length; i++)
			{
				object item = items.GetValue(i);

				if (i >= count || (DataType)Field(item, "Type") == DataType.Number)
					Assert.IsNull(Field(item, "Object"), "slot " + i + " of " + count);
			}
		}

		static object Field(object o, string name)
		{
			return o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(o);
		}

		[Test]
		public void ProcessorLoop_ClearResetsEveryFieldOfACallFrame()
		{
			// CallStackItem.Clear lists the fields, so a field added later must be added there too.
			System.Type type = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Execution.VM.CallStackItem", true);
			object frame = System.Activator.CreateInstance(type);
			FieldInfo[] fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			Assert.IsTrue(fields.Length > 0);

			foreach (FieldInfo f in fields)
			{
				object value;

				if (f.FieldType.IsEnum)
					value = System.Enum.ToObject(f.FieldType, 1);
				else if (f.FieldType.IsValueType)
					value = System.Convert.ChangeType(1, f.FieldType);
				else if (f.FieldType.IsArray)
					value = System.Array.CreateInstance(f.FieldType.GetElementType(), 1);
				else
					value = FormatterServices.GetUninitializedObject(f.FieldType);

				f.SetValue(frame, value);
			}

			type.GetMethod("Clear").Invoke(frame, null);
			object fresh = System.Activator.CreateInstance(type);

			foreach (FieldInfo f in fields)
				Assert.AreEqual(f.GetValue(fresh), f.GetValue(frame), f.Name);
		}
	}
}
