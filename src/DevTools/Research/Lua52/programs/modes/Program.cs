using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Debugging;
using DynamicExpression = MoonSharp.Interpreter.DynamicExpression;

/// <summary>
/// Runs each program of a file from source and in every other way the VM has, and compares what they print:
///   bytecode    through string.dump
///   unfused     with a debugger attached that never stops, so no fused instruction runs; every other program with
///               Lua's positions, which tell the lines of one statement apart
///   toggle      with that debugger turned on and off at random between instructions, so a statement that starts with
///               its original instructions can go on with a fused one in its middle
///   callback    with the functions that a program prints and counts with behind C# functions that call them back
///   handler     with an interrupt handler that runs Lua and makes the stack grow, before every instruction and wherever
///               a library function reports its work
///   yieldN      in a coroutine that AutoYieldCounter interrupts every N instructions, against one that it does not
///   tight       with the stacks cut to what they hold before every few instructions, so everything that pushes moves them:
///               a reference into one that is kept over a push shows
///   measured    with the memory measured after every one to thirteen instructions, as under a limit
///   poison      with every free slot of the value stack filled with a wrong value: one that is read shows
///   coyield     as yieldN, with a counter on the coroutines of the program too
///   stop        stopped by the interrupt handler at a random instruction: what was printed so far has to be a prefix
/// Positions of errors have columns in these runs, to tell one instruction of a line from another. The output of a run
/// with Lua's positions goes to a file, for compare.py.
/// </summary>
static class Modes
{
	static bool s_Split, s_Mixed, s_Registers;
	const int MaxInstructions = 3000000;
	static readonly Encoding Bytes = Encoding.GetEncoding("iso-8859-1");

	// Stops the script when it has run StopAt instructions, or runs without an end.
	sealed class Host
	{
		public readonly Script Script;
		public long StopAt = MaxInstructions;
		public long Executed;
		readonly DynValue m_Run, m_Partial;
		readonly object m_Debug;
		readonly FieldInfo m_Next;
		readonly MethodInfo m_Rearm;
		readonly Action<int> m_CutStacks;
		readonly int m_Slack;
		readonly Random m_Toggle;
		readonly bool m_Measure;
		readonly Random m_Gap = new Random(1);
		readonly DynValue m_Handler;
		readonly FieldInfo m_Work;
		bool m_InHandler;

		/// <param name="slack">Free slots to leave on the value stack before every instruction, or -1 to leave it alone.</param>
		public Host(string harness, bool unfused = false, int slack = -1, bool columns = true, Random toggle = null, Random callbacks = null, bool luaHandler = false, Random counters = null, bool measure = false)
		{
			m_Toggle = toggle;

			m_Slack = slack;
			m_Measure = measure;
			Script = new Script(CoreModules.Preset_Complete);

			// WATCHED=1: with a time limit that does not end, and the profiler on. Nothing may change.
			if (Environment.GetEnvironmentVariable("WATCHED") == "1")
			{
				Script.TimeLimitMs = 600000;
				new MoonSharp.Interpreter.Diagnostics.ScriptProfiler(Script).Enabled = true;
			}

			Script.Options.UseLuaErrorLocations = !columns;

			if (Environment.GetEnvironmentVariable("LUAU") != null)
				Script.Options.LuauFeatures = LuauFeatures.All;

			Script.Options.InterruptHandler = Interrupt;

			if (callbacks != null)
				Script.Globals["WRAP"] = DynValue.NewCallback((c, a) => Wrap(a[0], callbacks));

			if (luaHandler)
				m_Handler = Script.DoString("local function f(n, ...) if n == 0 then return ... end return (f(n - 1, n, ...)) end return function() return f(12, 1, 2, 3) end");

			if (counters != null)
				Script.Globals["COUNTER"] = DynValue.NewCallback((c, a) => { a[0].Coroutine.AutoYieldCounter = counters.Next(1, 20); return DynValue.Void; });

			Script.Globals["HOST"] = (Action)Arm;
			bool split = s_Split;
			DynValue apart = Script.DoString(@"
				local load, join, get = load, debug.upvaluejoin, debug.getupvalue
				return function(f, text)
					local g, at, i = assert(load(text, '=c'))(), {}, 1
					while get(f, i) do at[get(f, i)] = i i = i + 1 end
					i = 1
					while get(g, i) do if not at[get(g, i)] then return f end i = i + 1 end
					i = 1
					while get(g, i) do join(g, i, f, at[get(g, i)]) i = i + 1 end
					return g
				end");
			DynValue x = DynValue.NewCallback((c, a) =>
			{
				string text = split ? Apart((int)a[0].Number, a[1]) : null;

				// Every other function is stack code, and both kinds call each other everywhere.
				if (text != null && s_Mixed)
					Script.Options.RegisterVm = a[0].Number % 2 == 0;

				return text == null ? a[1] : DynValue.NewTailCallReq(apart, a[1], DynValue.NewString(text));
			});
			Script.Globals["ENVIRONMENT"] = (Action<Table>)(env => { Border.AddTo(env); env["APART"] = x; });
			Table functions = Script.DoString(harness, null, "harness.lua").Table;
			m_Run = functions.Get("run");
			m_Partial = functions.Get("partial");

			// The handler is asked every 10,000 instructions; the programs are shorter than that.
			const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
			object processor = typeof(Script).GetField("m_MainProcessor", any).GetValue(Script);
			m_Debug = processor.GetType().GetField("m_Debug", any).GetValue(processor);
			m_Next = m_Debug.GetType().GetField("NextInterruptCheck", any);
			m_Work = m_Debug.GetType().GetField("LibraryWork", any);
			m_Rearm = m_Debug.GetType().GetMethod("Rearm", any);

			if (slack >= 0)
				m_CutStacks = StackCutter(processor);

			if (unfused || toggle != null)
				Script.AttachDebugger(new Unfused());
		}

		string m_Program;
		public static int s_Apart, s_Whole;

		/// <summary>The text for a chunk with only the function that has this number of split.py, at the same place.</summary>
		string Apart(int number, DynValue function)
		{
			int start = m_Program.IndexOf("APART(" + number + ",function", StringComparison.Ordinal) + number.ToString().Length + 7;
			int end = m_Program.IndexOf("--[[" + number + "]])", start, StringComparison.Ordinal);
			int line = m_Program.LastIndexOf('\n', start) + 1;
			var names = new List<string>();

			for (int k = 0; k < function.Function.GetUpvaluesCount(); k++)
				names.Add(function.Function.GetUpvalueName(k));

			names.Remove("_ENV");

			// The names go on the first line, and two variables of one name cannot be told apart.
			if (line == 0 || names.Distinct().Count() != names.Count)
			{
				s_Whole++;
				return null;
			}

			s_Apart++;
			return (names.Count > 0 ? "local " + string.Join(", ", names) + " " : "") + "return" + new string('\n', m_Program.Take(line).Count(ch => ch == '\n')) + new string(' ', start - line) + m_Program.Substring(start, end - start);
		}

		static DynValue Wrap(DynValue function, Random random)
		{
			return DynValue.NewCallback((context, args) =>
			{
				switch (random.Next(3))
				{
					case 0: return context.Call(function, args.GetArray());
					case 1: return function.Function.Call(args.GetArray());
					default: return DynValue.NewTailCallReq(function, args.GetArray());
				}
			});
		}

		bool Interrupt(long executed)
		{
			Executed = executed;

			// Not between the steps of a library function (NextInterruptCheck is then what this method left): there
			// nothing moves the stacks.
			if (m_CutStacks != null && (long)m_Next.GetValue(m_Debug) > executed)
			{
				m_CutStacks(m_Slack);

				// Not before every instruction: the check itself makes a loop fetch the stack again, which hides an
				// instruction that goes on with the old one.
				if (s_Copied < MaxCopied)
					m_Next.SetValue(m_Debug, executed + m_Gap.Next(1, 4));
			}

			// A measurement lets go of what only the interpreter still holds, the chunk that ran last too.
			if (m_Measure && (long)m_Next.GetValue(m_Debug) > executed && s_Copied++ < MaxSwitches)
			{
				Script.MeasureMemory();
				m_Next.SetValue(m_Debug, executed + m_Gap.Next(1, 14));
			}

			if (m_Handler != null && !m_InHandler && s_Copied++ < MaxSwitches)
			{
				m_InHandler = true;
				Script.Call(m_Handler);
				m_InHandler = false;
				m_Next.SetValue(m_Debug, 0L);
				m_Work.SetValue(m_Debug, 9999); // the next step of a library function calls the handler
			}

			if (m_Toggle != null && s_Copied++ < MaxSwitches)
			{
				Script.DebuggerEnabled = m_Toggle.Next(2) == 0;
				m_Next.SetValue(m_Debug, 0L);
			}

			return executed >= StopAt;
		}

		// Values copied for this program: a deep recursion would copy its whole stack before every instruction. Turning the
		// debugger on takes a time that grows with the depth too.
		const long MaxCopied = 1000000;
		const long MaxSwitches = 5000;
		static long s_Copied;

		static T[] Cut<T>(T[] items, int count, int slack, T filler)
		{
			var cut = new T[Math.Max(1, count + slack)];
			Array.Copy(items, cut, Math.Min(count, items.Length));
			s_Copied += cut.Length;

			for (int k = count; k < cut.Length; k++)
				cut[k] = filler;

			return cut;
		}

		static FieldInfo s_Base, s_Function, s_Register, s_FrameSize;

		// With register code the registers of a caller can go on above the frame that runs.
		static int Used(int count, Array frames, int depth)
		{
			if (!s_Registers)
				return count;

			const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

			if (s_Base == null)
			{
				Type frame = frames.GetType().GetElementType();
				s_Base = frame.GetField("BasePointer", any);
				s_Function = frame.GetField("Function", any);
				s_Register = typeof(Closure).GetField("Register", any);
				s_FrameSize = s_Register.FieldType.GetField("FrameSize", any);
			}

			for (int k = 0; k < depth; k++)
			{
				object frame = frames.GetValue(k), function = s_Function.GetValue(frame);
				object register = function == null ? null : s_Register.GetValue(function);

				if (register != null)
					count = Math.Max(count, (int)s_Base.GetValue(frame) + (int)s_FrameSize.GetValue(register));
			}

			return count;
		}

		// Compiled, because it runs before every instruction.
		static Action<int> StackCutter(object processor)
		{
			const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
			Type type = processor.GetType();
			ParameterExpression p = Expression.Parameter(type), slack = Expression.Parameter(typeof(int));
			Expression values = Expression.Field(p, type.GetField("m_ValueStack", any)), frames = Expression.Field(p, type.GetField("m_ExecutionStack", any));
			Expression items = Expression.Field(values, values.Type.GetField("Items", any)), frameItems = Expression.Field(frames, frames.Type.GetField("m_Items", any));
			MethodInfo cut = typeof(Host).GetMethod("Cut", BindingFlags.Static | BindingFlags.NonPublic);
			Type value = items.Type.GetElementType(), frame = frameItems.Type.GetElementType();
			Expression filler = Expression.Call(value.GetMethod("FromString", BindingFlags.Static | any), Expression.Constant("FREE SLOT"));
			Expression used = Expression.Call(typeof(Host).GetMethod("Used", BindingFlags.Static | BindingFlags.NonPublic),
				Expression.Field(values, values.Type.GetField("Count", any)), Expression.Convert(frameItems, typeof(Array)), Expression.Field(frames, frames.Type.GetField("m_Count", any)));
			Delegate run = Expression.Lambda(Expression.Block(
				Expression.Assign(items, Expression.Call(cut.MakeGenericMethod(value), items, used, slack, filler)),
				Expression.Assign(frameItems, Expression.Call(cut.MakeGenericMethod(frame), frameItems, Expression.Field(frames, frames.Type.GetField("m_Count", any)), Expression.Constant(0), Expression.Default(frame))),
				Expression.Empty()),
				p, slack).Compile();
			object running = type.GetField("m_CoroutinesStack", any).GetValue(processor);
			var all = running.GetType().GetMethod("ToArray");
			MethodInfo invoke = typeof(Host).GetMethod("Typed", BindingFlags.Static | BindingFlags.NonPublic).MakeGenericMethod(type);
			var typed = (Action<object, int>)invoke.Invoke(null, new object[] { run });
			return n => typed(((object[])all.Invoke(running, null)).LastOrDefault() ?? processor, n);
		}

		static Action<object, int> Typed<T>(Delegate run)
		{
			var action = (Action<T, int>)run;
			return (processor, n) => action((T)processor, n);
		}

		void Arm()
		{
			bool always = m_Handler != null || m_CutStacks != null || m_Toggle != null || m_Measure;

			if (StopAt >= MaxInstructions && !always)
				return;

			s_Copied = 0;
			m_Next.SetValue(m_Debug, always ? 0L : StopAt);
			m_Rearm.Invoke(m_Debug, new object[] { 0 });
		}

		public static readonly Dictionary<string, double> Seconds = new Dictionary<string, double>();
		public string Name = "?";

		string Guard(Func<DynValue> body)
		{
			var watch = System.Diagnostics.Stopwatch.StartNew();

			try
			{
				return body().String;
			}
			catch (ScriptInterruptedException)
			{
				return StopAt >= MaxInstructions ? "HOOKTIME\nEND \n" : null;
			}
			catch (Exception e)
			{
				return "HOST " + e.GetType().Name + ": " + e.Message + (e is InterpreterException ? "" : "\n" + e.StackTrace) + "\n";
			}
			finally
			{
				double before;
				Seconds.TryGetValue(Name, out before);
				Seconds[Name] = before + watch.Elapsed.TotalSeconds;
			}
		}

		public string Run(string source, bool bytecode)
		{
			m_Program = source;
			return Guard(() => Script.Call(m_Run, source, bytecode));
		}

		/// <summary>What the program printed before it was stopped.</summary>
		public string Partial()
		{
			return Script.Call(m_Partial).String;
		}

		public string RunAsCoroutine(string source, long yieldEvery)
		{
			m_Program = source;
			return Guard(() =>
			{
				Coroutine co = Script.CreateCoroutine(m_Run).Coroutine;
				co.AutoYieldCounter = yieldEvery;
				DynValue result = co.Resume(source, false);
				long resumes = 0;

				while (co.State == CoroutineState.ForceSuspended)
				{
					if (++resumes * yieldEvery > MaxInstructions)
						return DynValue.NewString("HOOKTIME\nEND \n");

					result = co.Resume();
				}

				return result;
			});
		}
	}

	sealed class Unfused : IDebugger
	{
		static readonly DebuggerAction s_Run = new DebuggerAction { Action = DebuggerAction.ActionType.Run };
		public DebuggerCaps GetDebuggerCaps() { return 0; }
		public void SetDebugService(DebugService debugService) { }
		public void SetSourceCode(SourceCode sourceCode) { }
		public void SetByteCode(string[] byteCode) { }
		public bool IsPauseRequested() { return false; }
		public bool SignalRuntimeException(ScriptRuntimeException ex) { return false; }
		public DebuggerAction GetAction(int ip, SourceRef sourceref) { return s_Run; }
		public void SignalExecutionEnded() { }
		public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { }
		public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); }
		public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }
	}

	// "local 'x' (a nil value)" and Lua 5.5's "a nil value (local 'x')"
	static string WithoutNames(string text)
	{
		text = Regex.Replace(text, @"(?:local|global|upvalue|field|method|constant) '[^']*' \(a (.*?) value\)", "a $1 value");
		return Regex.Replace(text, @" value \((?:local|global|upvalue|field|method|constant) '[^']*'\)", " value");
	}

	static int Main(string[] args)
	{
		PropertyInfo binary = typeof(ScriptOptions).GetProperty("BinaryChunks"); // these programs load what string.dump gives; an older interpreter has no such option
		if (binary != null)
			binary.SetValue(Script.DefaultOptions, Enum.Parse(binary.PropertyType, "Allowed"), null);
		// REGISTER_VM=1 or 0: with register code or without, where this interpreter has that option; unset is its default.
		PropertyInfo registers = typeof(ScriptOptions).GetProperty("RegisterVm");

		if (registers != null && Environment.GetEnvironmentVariable("REGISTER_VM") is string engine)
			registers.SetValue(Script.DefaultOptions, engine == "1", null);

		s_Registers = registers != null && (bool)registers.GetValue(Script.DefaultOptions, null);

		// These programs are compared with the real Lua 5.2.4.
		Script.DefaultOptions.LanguageVersion = Environment.GetEnvironmentVariable("LUA_VERSION") == "5.5" ? LuaVersion.Lua55 : LuaVersion.Lua52;
		UserData.RegisterType<Border>(Environment.GetEnvironmentVariable("REFLECTION") == "1" ? InteropAccessMode.Reflection : InteropAccessMode.LazyOptimized);
		UserData.RegisterType<List<int>>();

		if (args.Length < 3)
		{
			Console.Error.WriteLine("usage: modes harness.lua programs.txt output.txt [differences to show] [seed]");
			return 64;
		}

		string harness = File.ReadAllText(args[0], Bytes);
		string all = File.ReadAllText(args[1], Bytes);
		// Each program ends in a newline, as harness.lua reads it.
		string[] programs = all.Substring(0, all.Length - (all.EndsWith("\n") ? 1 : 0)).Split(new[] { "\n--@@@\n" }, StringSplitOptions.None);
		int show = args.Length > 3 ? int.Parse(args[3]) : 5;
		var random = new Random(args.Length > 4 ? int.Parse(args[4]) : 1);
		var differences = new List<Tuple<int, string, string, string>>();
		int stopped = 0;
		Host source = null, lua = null, bytecode = null, unfused = null, unfusedLines = null, coroutine = null, yields = null, stops = null, tight = null, poison = null, toggle = null, callback = null, handler = null, coyield = null, measured = null;

		using (var output = new StreamWriter(args[2], false, Bytes) { NewLine = "\n" })
		{
			for (int n = 0; n < programs.Length; n++)
			{
				// Code stays in a Script, so take a new one now and then.
				if (n % 200 == 0)
				{
					s_Split = false;
					source = new Host(harness);
					s_Mixed = Environment.GetEnvironmentVariable("SPLIT") == "mixed";
					s_Split = s_Mixed || Environment.GetEnvironmentVariable("SPLIT") == "1";
					measured = new Host(harness, measure: true);
					lua = new Host(harness, columns: false);
					bytecode = new Host(harness);
					unfused = new Host(harness, unfused: true);
					unfusedLines = new Host(harness, unfused: true, columns: false);
					coroutine = new Host(harness);
					yields = new Host(harness);
					stops = new Host(harness);
					tight = new Host(harness, slack: 0);
					poison = new Host(harness, slack: 60);
					callback = new Host(harness, callbacks: random);
					handler = new Host(harness, luaHandler: true);
					coyield = new Host(harness, counters: random);
					toggle = new Host(harness, toggle: random);
					// The instructions of the handler count too, and without fused ones a program has more.
					handler.StopAt = unfused.StopAt = unfusedLines.StopAt = toggle.StopAt = 8L * MaxInstructions;
				}

				if (n % 200 == 0)
				{
					source.Name = "source"; lua.Name = "lines"; bytecode.Name = "bytecode"; unfused.Name = unfusedLines.Name = "unfused";
					coroutine.Name = "coroutine"; yields.Name = "yield"; stops.Name = "stop"; tight.Name = "tight"; poison.Name = "poison"; toggle.Name = "toggle"; callback.Name = "callback"; handler.Name = "handler"; coyield.Name = "coyield"; measured.Name = "measured";
				}

				string program = programs[n] + "\n";
				Action<string, string, string> check = (mode, expected, actual) =>
				{
					// A dump runs as stack code, which has no name where the other operand has a jump. compare.py holds the names against Lua.
					if (mode == "bytecode" && s_Registers)
					{
						expected = WithoutNames(expected);
						actual = WithoutNames(actual);
					}

					// An endless recursion through C# ends at another depth when a mode adds calls of its own, and register
					// code comes further than bytecode, which has none, before the budget is used up.
					if (expected != actual && !expected.Contains("C stack overflow") && !((actual.Contains("HOOKTIME") || expected.Contains("HOOKTIME")) && (s_Split || s_Registers)))
						differences.Add(Tuple.Create(n, mode, expected, actual));
				};

				source.Executed = 0;
				string plain = source.Run(program, false);
				string withLines = lua.Run(program, false);
				output.Write("#" + (n + 1) + "\n" + withLines);

				if (plain.StartsWith("SYNTAX") || plain.StartsWith("HOOKTIME"))
					continue;

				if (plain.StartsWith("HOST"))
				{
					check("source", "no exception", plain);
					source = new Host(harness);
					continue;
				}

				check("bytecode", plain, bytecode.Run(program, true));
				check("unfused", n % 2 == 0 ? plain : withLines, (n % 2 == 0 ? unfused : unfusedLines).Run(program, false));

				check("tight", plain, tight.Run(program, false));
				check("poison", plain, poison.Run(program, false));
				check("callback", plain, callback.Run(program, false));
				check("handler", plain, handler.Run(program, false));
				check("toggle", plain, toggle.Run(program, false));
				check("measured", plain, measured.Run(program, false));

				string inCoroutine = coroutine.RunAsCoroutine(program, 0);
				long every = new[] { 1, 2, 3, 5, 7, 13, 50 }[random.Next(7)];
				string counted = coyield.RunAsCoroutine(program, every);

				// The harness starts what coroutine.wrap gets, and an error with a level can name its line.
				if (!counted.Contains("harness.lua:("))
					check("coyield" + every, inCoroutine, counted);
				check("yield" + every, inCoroutine, yields.RunAsCoroutine(program, every));
				every = random.Next(1, 14);
				check("yield" + every, inCoroutine, yields.RunAsCoroutine(program, every));

				// The harness itself takes a few hundred instructions.
				long stopAt = stops.StopAt = random.Next(1, 1 << random.Next(8, 15));
				string whole = stops.Run(program, false);

				if (whole != null)
				{
					check("stop, not reached", plain, whole);
				}
				else
				{
					stopped++;
					stops.StopAt = MaxInstructions;
					string partial = stops.Partial();

					if (!plain.StartsWith(partial, StringComparison.Ordinal))
						check("stop at " + stopAt, plain, partial);
				}

				stops.StopAt = MaxInstructions;
			}
		}

		Console.WriteLine("{0} programs, {1} stopped halfway, {2} differences between modes, {3} functions apart, {4} whole", programs.Length, stopped, differences.Count, Host.s_Apart, Host.s_Whole);

		if (Environment.GetEnvironmentVariable("TIMES") != null)
			Console.WriteLine(string.Join(", ", Host.Seconds.Select(x => x.Key + " " + x.Value.ToString("0.0") + " s")));

		foreach (var d in differences.OrderBy(x => programs[x.Item1].Length).Take(show))
		{
			string[] a = d.Item3.Split('\n'), b = d.Item4.Split('\n');
			int k = 0;

			while (k < a.Length && k < b.Length && a[k] == b[k])
				k++;

			Console.WriteLine("--- #{0} {1}, {2} characters, line {3}\n  source: {4}\n  other : {5}", d.Item1 + 1, d.Item2, programs[d.Item1].Length, k + 1,
				k < a.Length ? a[k] : "-", k < b.Length ? string.Join(" | ", b.Skip(k).Take(6)) : "-");
		}

		return differences.Count == 0 ? 0 : 1;
	}
}
