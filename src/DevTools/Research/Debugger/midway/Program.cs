using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Debugging;

/// <summary>
/// Attaches a debugger in the middle of random programs, on the stack engine and on register code (ScriptOptions.RegisterVm),
/// steps, reads the variables of all frames, assigns some, and detaches. Both have to show the same at every stop and
/// print the same. Programs: ../../Lua52/programs/programs.py and kinds.py (5.2), ../../Lua55/programs/numbers.py (5.5).
/// </summary>
static class Midway
{
	static readonly Encoding Bytes = Encoding.GetEncoding("iso-8859-1");

	const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

	static object Running(Script script)
	{
		object main = typeof(Script).GetField("m_MainProcessor", Any).GetValue(script);
		return main.GetType().GetProperty("Debugger_Running", Any).GetValue(main);
	}

	static int Depth(object processor)
	{
		object stack = processor.GetType().GetField("m_ExecutionStack", Any).GetValue(processor);
		return (int)stack.GetType().GetProperty("Count", Any).GetValue(stack);
	}

	sealed class Stepper : IDebugger
	{
		readonly Script m_Script;
		readonly Random m_Random;
		readonly StringBuilder m_Trace;
		readonly Func<int, bool> m_Statements;
		DebugService m_Service;
		List<WatchItem> m_CallStack = new List<WatchItem>();
		readonly object m_Processor;
		readonly int m_Base;
		int m_Left;
		bool m_Pause;

		public Stepper(Script script, Random random, StringBuilder trace, Func<int, bool> statements)
		{
			m_Script = script;
			m_Random = random;
			m_Trace = trace;
			m_Statements = statements;
			m_Left = random.Next(1, 60);
			m_Processor = Running(script);
			m_Base = Depth(m_Processor);
		}

		public DebuggerCaps GetDebuggerCaps() { return DebuggerCaps.CanDebugSourceCode; }
		public void SetDebugService(DebugService debugService) { m_Service = debugService; }
		public void SetSourceCode(SourceCode sourceCode) { }
		public void SetByteCode(string[] byteCode) { }
		public bool IsPauseRequested() { return m_Pause; }
		public void SignalExecutionEnded() { m_Trace.AppendLine("ended"); }
		public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); }
		public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }

		public bool SignalRuntimeException(ScriptRuntimeException ex)
		{
			if (Environment.GetEnvironmentVariable("CLR_ERRORS") == "1" && ex.InnerException != null)
				Console.WriteLine(ex.InnerException);

			m_Trace.AppendLine("error " + ex.Message + (m_Service.IsErrorCaught() ? " caught" : ""));
			return m_Left > 0 && m_Random.Next(2) == 0;
		}

		public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex)
		{
			if (watchType == WatchType.CallStack)
				m_CallStack = items.ToList();
		}

		public DebuggerAction GetAction(int ip, SourceRef sourceref)
		{
			m_Pause = false;

			// A function that runs when the debugger comes stays in register code until its next statement, and the stack
			// engine also stops in the rest of the statement: compare at the beginning of statements.
			if (!m_Statements(ip))
				return new DebuggerAction { Action = DebuggerAction.ActionType.StepIn };

			m_Trace.Append("stop ").AppendLine(sourceref == null ? "?" : sourceref.ToString());

			for (int k = 0; k < m_CallStack.Count && k < 6; k++)
			{
				WatchItem frame = m_CallStack[k];
				m_Trace.Append("  ").Append(frame.Name).Append(" at ").Append(frame.Location == null ? "?" : frame.Location.ToString());
				List<WatchItem> locals = m_Service.GetLocals(frame.FrameIndex);
				Show(locals);
				List<WatchItem> upvalues = m_Service.GetUpvalues(frame.FrameIndex);
				Show(upvalues);
				m_Trace.AppendLine();

				// Not the harness, whose variables end the test. Not a caller either: the statement it is in may have read
				// the variable already, or not.
				if (k == 0 && m_Random.Next(3) == 0 && frame.Location != null && m_Script.GetSourceCode(frame.Location.SourceIdx).Name != "harness.lua")
				{
					List<WatchItem> numbers = locals.Where(i => i.LValue != null && i.Value != null && i.Value.Type == DataType.Number).ToList();

					if (numbers.Count > 0)
					{
						WatchItem item = numbers[m_Random.Next(numbers.Count)];
						DynValue value = m_Random.Next(3) == 0 ? DynValue.NewString("7") : DynValue.NewNumber(item.Value.Number + 1);
						m_Trace.AppendLine("  set " + item.Name);
						m_Service.SetVariable(item.LValue, value, frame.FrameIndex);
					}
				}
			}

			if (--m_Left <= 0)
				return new DebuggerAction { Action = DebuggerAction.ActionType.Run };

			int action = m_Random.Next(8);

			if (action < 5 && action != 1 && !HasNewCaller())
				action = 5;

			switch (action)
			{
				case 0:
					return new DebuggerAction { Action = DebuggerAction.ActionType.StepOut };
				case 1:
					m_Pause = true;
					return new DebuggerAction { Action = DebuggerAction.ActionType.Run };
				case 2:
				case 3:
				case 4:
					return new DebuggerAction { Action = DebuggerAction.ActionType.StepOver };
				default:
					return new DebuggerAction { Action = DebuggerAction.ActionType.StepIn };
			}
		}

		// Not a step that can end in a function that ran when the debugger came: it ends where the next statement begins,
		// in the function or in one that the rest of its statement calls.
		bool HasNewCaller()
		{
			if (Running(m_Script) != m_Processor)
				return false;

			int k = 1;

			while (k < m_CallStack.Count && m_CallStack[k].BasePtr < 0)
				k++;

			return Depth(m_Processor) - k > m_Base;
		}

		void Show(List<WatchItem> items)
		{
			m_Trace.Append(" |");

			foreach (WatchItem item in items.Take(12))
			{
				DynValue v = item.Value;
				string text = v == null ? "?" : v.Type == DataType.String || v.Type == DataType.Number || v.Type == DataType.Boolean ? v.ToString() : v.Type.ToString();
				m_Trace.Append(' ').Append(item.Name).Append('=').Append(text.Length > 40 ? text.Substring(0, 40) : text);
			}
		}
	}

	// Lets everything run: the script then runs as stack code from its first instruction.
	sealed class Passive : IDebugger
	{
		public DebuggerCaps GetDebuggerCaps() { return 0; }
		public void SetDebugService(DebugService debugService) { }
		public void SetSourceCode(SourceCode sourceCode) { }
		public void SetByteCode(string[] byteCode) { }
		public bool IsPauseRequested() { return false; }
		public bool SignalRuntimeException(ScriptRuntimeException ex) { return false; }
		public DebuggerAction GetAction(int ip, SourceRef sourceref) { return new DebuggerAction { Action = DebuggerAction.ActionType.Run }; }
		public void SignalExecutionEnded() { }
		public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { }
		public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); }
		public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }
	}

	// Whether an address is the beginning of a statement, which only register code knows.
	static Func<int, bool> Statements(Script script)
	{
		object code = typeof(Script).GetField("m_ByteCode", Any).GetValue(script);
		FieldInfo registers = code.GetType().GetField("Registers", Any);
		var known = new HashSet<int>();
		int count = 0;

		return address =>
		{
			var protos = (Array)registers.GetValue(code);

			for (; count < protos.Length && protos.GetValue(count) != null; count++)
				foreach (object statement in (Array)protos.GetValue(count).GetType().GetField("Statements", Any).GetValue(protos.GetValue(count)))
					known.Add((int)statement.GetType().GetField("Address", Any).GetValue(statement));

			return known.Contains(address);
		};
	}

	static string Program(string harness, string source, LuaVersion version, bool register, int seed)
	{
		var random = new Random(seed);
		var trace = new StringBuilder();
		var script = new Script(CoreModules.Preset_Complete, version);
		script.Options.RegisterVm = true;
		script.Options.UseLuaErrorLocations = true;
		script.DoString("math.randomseed(1)");
		script.Globals["HOST"] = (Action)(() => { });
		Func<int, bool> statements = Statements(script);

		if (!register)
			script.AttachDebugger(new Passive());

		int calls = 0, attach = random.Next(1, 12), detach = attach + random.Next(1, 8);
		long limit = 0;
		script.Options.InterruptHandler = n => n > (limit == 0 ? 40000000 : limit);

		script.Globals["HOOK"] = (Action)(() =>
		{
			if (++calls == attach)
				script.AttachDebugger(new Stepper(script, random, trace, statements));
			else if (calls == detach)
			{
				trace.AppendLine("detached");

				if (register)
					script.DetachDebugger();
				else
					script.AttachDebugger(new Passive());

				attach = calls + random.Next(1, 20);
				detach = attach + random.Next(1, 8);
			}
		});

		DynValue run = script.DoString(harness, null, "harness.lua");

		if (run.Type == DataType.Table)
			run = run.Table.Get("run");

		try
		{
			return trace.Append(script.Call(run, source).ToString()).ToString();
		}
		catch (Exception e)
		{
			return trace.Append("HOST " + e.GetType().Name + " " + e.Message).ToString();
		}
	}

	static int Main(string[] args)
	{
		if (args.Length != 4)
		{
			Console.Error.WriteLine("usage: midway 5.2|5.5 harness.lua programs.txt seed");
			return 64;
		}

		LuaVersion version = args[0] == "5.5" ? LuaVersion.Lua55 : LuaVersion.Lua52;
		string harness = File.ReadAllText(args[1], Bytes), changed = harness.Replace("  if #out", "  HOOK() if #out").Replace("local function B() ", "local function B() HOOK() ").Replace("local HOST=HOST", "local HOOK=HOOK local HOST=HOST");

		if (changed == harness || !changed.Contains("HOOK()"))
			throw new InvalidOperationException("the harness has another form: no place to attach");

		string[] programs = File.ReadAllText(args[2], Bytes).TrimEnd('\n').Split(new[] { "\n--@@@\n" }, StringSplitOptions.None);
		int seed = int.Parse(args[3]), differences = 0, stops = 0, assigned = 0;

		for (int n = 0; n < programs.Length; n++)
		{
			string stack = Program(changed, programs[n], version, false, seed + n), register = Program(changed, programs[n], version, true, seed + n);
			string[] a = stack.Split('\n'), b = register.Split('\n');
			stops += a.Count(l => l.StartsWith("stop "));
			assigned += a.Count(l => l.StartsWith("  set "));

			if (stack == register)
				continue;

			if (Environment.GetEnvironmentVariable("TRACES") is string folder)
			{
				File.WriteAllText(Path.Combine(folder, (n + 1) + ".stack.txt"), stack);
				File.WriteAllText(Path.Combine(folder, (n + 1) + ".register.txt"), register);
			}

			if (++differences <= 5)
			{
				int k = 0;

				while (k < a.Length && k < b.Length && a[k] == b[k])
					k++;

				Console.WriteLine("--- #{0} line {1}\n{2}\n  after {3}\n  stack    {4}\n  register {5}", n + 1, k, programs[n], k > 0 ? a[k - 1] : "", k < a.Length ? a[k] : "", k < b.Length ? b[k] : "");
			}
		}

		Console.WriteLine("{0} programs, {1} stops, {2} assignments, {3} differences", programs.Length, stops, assigned, differences);
		return differences == 0 ? 0 : 1;
	}
}
