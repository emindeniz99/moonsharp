using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonSharp.Interpreter;

/// <summary>
/// Runs each program of a file (deep.py, limits.py) with functions of C# behind the names it uses, once without a wait and then
/// in many ways where each of these calls may wait (docs/await.md), and compares what they print:
///   waits        CallAsync; the work ends at once, later, in any order, on this thread or another
///   loop         a coroutine that the host resumes, also before the work is done, some with AutoYieldCounter
///   stop         stopped by the interrupt handler at a random instruction, with waits and without: the same output
///   cancel       cancelled at a random wait: a prefix, no Lua code after it, and the Script runs the next program
///   memory       under a random memory limit: the same up to the first "not enough memory"
///   two          two programs at the same time on one Script, half of them stopped at an instruction of their own
/// Some calls fail, with an exception or with a task that fails: the same error. A call waits only where a script can.
/// </summary>
static class Awaits
{
	const long MaxInstructions = 3000000;
	// load counts 1,024 steps at each 1,024th address of the code, and the addresses differ from Script to Script.
	static int[] Near = Offsets(-20);

	static int[] Offsets(int least)
	{
		return new[] { 0, 1024, -1024, 2048, -2048 }.SelectMany(x => Enumerable.Range(least, 21 - least).OrderBy(Math.Abs).Select(y => x + y)).Skip(1).ToArray();
	}

	static readonly Encoding Bytes = Encoding.GetEncoding("iso-8859-1");
	const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

	/// <summary>The thread of the scripts: what other threads post runs when Main asks for it.</summary>
	sealed class Loop : SynchronizationContext
	{
		readonly Queue<Action> m_Posted = new Queue<Action>();
		public readonly List<Action> Work = new List<Action>();

		public override void Post(SendOrPostCallback d, object state)
		{
			lock (m_Posted)
				m_Posted.Enqueue(() => d(state));
		}

		public override void Send(SendOrPostCallback d, object state) { throw new NotSupportedException(); }

		public bool RunPosted()
		{
			Action next;

			lock (m_Posted)
			{
				if (m_Posted.Count == 0)
					return false;

				next = m_Posted.Dequeue();
			}

			next();
			return true;
		}

		/// <summary>One thing that can happen: a post, or the end of one of the works, whichever it is.</summary>
		public bool Step(Random random)
		{
			if (random.Next(2) == 0 && RunPosted())
				return true;

			if (Work.Count == 0)
				return RunPosted();

			int k = random.Next(Work.Count);
			Action end = Work[k];
			Work.RemoveAt(k);

			if (random.Next(4) == 0)
			{
				// Joined, so that nothing of a run is left when the next one starts.
				var thread = new Thread(() => end());
				thread.Start();
				thread.Join();
			}
			else
			{
				end();
			}

			return true;
		}
	}

	/// <summary>Methods that return each kind of awaitable, called by reflection as a game's are.</summary>
	public sealed class Methods
	{
		internal Task<DynValue> Next;
		public Task<DynValue> AsTask() { return Next; }
		public ValueTask<DynValue> AsValueTask() { return new ValueTask<DynValue>(Next); }
		public async Task<DynValue> AsAsync() { return await Next; }
	}

	/// <summary>One program that runs: its harness, and where its calls wait.</summary>
	sealed class Program_
	{
		public DynValue Run, Partial;
		public double WaitChance;
		public int FailEvery, Calls;
		public long StopAt = MaxInstructions;
		public int Waits;
		// The wait to cancel at, and what to call then.
		public int CancelAt = -1;
		public CancellationTokenSource Cancel;
		// Wait also where a script cannot: the call is an error, and its work stays open.
		public bool Anywhere;
		public List<WeakReference> Coroutines;
		public Random Random = new Random(0);

		public string Printed() { return Partial.Function.Call().String; }
	}

	sealed class Host
	{
		public readonly Script Script;
		public readonly Program_[] Programs = new Program_[2];
		public int Refused = -1;
		readonly Loop m_Loop;
		readonly Methods m_Methods = new Methods();
		readonly DynValue[] m_MethodValues;
		readonly object m_Debug;
		readonly FieldInfo m_Next, m_CanYield;
		readonly MethodInfo m_Rearm;
		readonly object m_AllRunning;
		object[] m_Running { get { return (object[])m_AllRunning.GetType().GetMethod("ToArray").Invoke(m_AllRunning, null); } }
		readonly FieldInfo m_Executed;

		public Host(string harness, int wrapSeed, Loop loop)
		{
			m_Loop = loop;
			Script = new Script(CoreModules.Preset_Complete);

			// WATCHED=1: with a time limit that does not end, and the profiler on. Nothing may change.
			if (Environment.GetEnvironmentVariable("WATCHED") == "1")
			{
				Script.TimeLimitMs = 600000;
				new MoonSharp.Interpreter.Diagnostics.ScriptProfiler(Script).Enabled = true;
			}

			object processor = typeof(Script).GetField("m_MainProcessor", Any).GetValue(Script);
			m_Debug = processor.GetType().GetField("m_Debug", Any).GetValue(processor);
			m_Next = m_Debug.GetType().GetField("NextInterruptCheck", Any);
			m_Executed = m_Debug.GetType().GetField("Executed", Any);
			m_Rearm = m_Debug.GetType().GetMethod("Rearm", Any);
			m_AllRunning = processor.GetType().GetField("m_CoroutinesStack", Any).GetValue(processor);
			m_CanYield = processor.GetType().GetField("m_CanYield", Any);
			DynValue methods = UserData.Create(m_Methods);
			m_MethodValues = Script.LoadString("local m = ... return m.AsTask, m.AsValueTask, m.AsAsync").Function.Call(methods).Tuple;

			for (int k = 0; k < Programs.Length; k++)
			{
				var program = Programs[k] = new Program_();
				Script.Globals["ENVIRONMENT"] = DynValue.NewCallback((c, a) => { Wrap(a[0].Table, program, new Random(wrapSeed)); return DynValue.Void; });
				Script.Globals["HOST"] = DynValue.NewCallback((c, a) => { Arm(program); return DynValue.Void; });
				Table functions = Script.DoString(harness, null, "harness.lua").Table;
				program.Run = functions.Get("run");
				program.Partial = functions.Get("partial");
			}

			// Each program has its own count of instructions, but the handler does not know whose it is told: the same
			// limit for both. Called between two instructions, where Arm asked for it, or for the steps of a library function.
			// After slow C# functions it is asked by the clock, with a count that comes from the next turn, which Arm has moved.
			Script.Options.InterruptHandler = executed => executed >= MaxInstructions || Programs[0].StopAt < MaxInstructions && executed >= Programs[0].StopAt && (long)m_Next.GetValue(m_Debug) == executed + 10000 && (long)m_Executed.GetValue(m_Debug) == executed;
		}

		/// <summary>Every entry into the Script starts a new count of instructions: any Lua code clears the mark.</summary>
		public void Mark() { m_Executed.SetValue(m_Debug, MARK); }
		public bool IsMarked { get { return (long)m_Executed.GetValue(m_Debug) == MARK && m_Running.Length == 0; } }
		const long MARK = -987654321;

		/// <summary>What the Script holds without the code it loaded, which it keeps.</summary>
		public long Held()
		{
			// The long literals of the code are in a list of their own. Where a chunk goes with its last function, there is
			// neither the list nor the sum of the code: what is left of a program would be a finding.
			object code = typeof(Script).GetField("m_ByteCode", Any)?.GetValue(Script);
			var literals = code == null ? new List<string>() : (List<string>)code.GetType().GetField("LongStrings", Any).GetValue(code);
			string[] all = literals.ToArray();
			literals.Clear();
			long bytes = Script.MeasureMemory();
			literals.AddRange(all);

			foreach (string name in new[] { "m_SourceBytes", "m_LoadBytes", "m_CodeBytes" })
			{
				FieldInfo field = typeof(Script).GetField(name, Any);
				bytes -= field == null ? 0 : Convert.ToInt64(field.GetValue(Script));
			}

			return bytes;
		}

		void Arm(Program_ program)
		{
			if (Programs[0].StopAt >= MaxInstructions)
				return;

			// From here on: what the harness did before differs with what the Script loaded so far.
			m_Rearm.Invoke(m_Debug, new object[] { 0 });
			m_Next.SetValue(m_Debug, (long)m_Debug.GetType().GetField("Executed", Any).GetValue(m_Debug) + Programs[0].StopAt);
		}

		void Wrap(Table env, Program_ program, Random random)
		{
			double chance = random.NextDouble();
			// The harness finds these by themselves, or they run code that yields.
			var not = new HashSet<string> { "pcall", "xpcall", "error", "load", "loadbc", "_G", "coroutine", "debug", "assert" };

			foreach (TablePair pair in env.Pairs.ToArray())
			{
				string name = pair.Key.String;

				if (name == "P" || name == "B")
					env[name] = Waiting(pair.Value, program);
				else if (not.Contains(name))
					continue;
				else if (pair.Value.Type == DataType.Table)
				{
					foreach (TablePair inner in pair.Value.Table.Pairs.ToArray())
						if (random.NextDouble() < chance * .5 && (inner.Value.Type == DataType.ClrFunction || inner.Value.Type == DataType.Function))
							pair.Value.Table.Set(inner.Key, Waiting(inner.Value, program));
				}
				else if (random.NextDouble() < chance)
					env[name] = Waiting(pair.Value, program);
			}
		}

		bool CanWait()
		{
			if (m_Running.Length == 0)
				return false;

			foreach (object processor in m_Running)
				if (!(bool)m_CanYield.GetValue(processor))
					return false;

			return true;
		}

		DynValue Waiting(DynValue function, Program_ program)
		{
			return DynValue.NewCallback((context, args) =>
			{
				int call = ++program.Calls;
				Exception error = program.FailEvery > 0 && call % program.FailEvery == 0 ? new ScriptRuntimeException("failed at call " + call) : null;
				DynValue result = null;

				if (error == null)
				{
					try
					{
						result = context.Call(function, args.GetArray());
					}
					catch (ScriptInterruptedException)
					{
						throw;
					}
					catch (InterpreterException e)
					{
						// Without waits it is thrown on from here too.
						error = e;
					}
				}

				Random random = program.Random;

				if (program.WaitChance == 0 || random.NextDouble() >= program.WaitChance || !program.Anywhere && !CanWait())
				{
					if (error != null)
						throw error;

					return result;
				}

				if (program.Coroutines != null)
					program.Coroutines.Add(new WeakReference(context.GetCallingCoroutine()));

				if (++program.Waits == program.CancelAt)
				{
					if (program.Anywhere && random.Next(4) == 0)
						program.Cancel.Cancel(); // while the script runs
					else
						m_Loop.Work.Add(program.Cancel.Cancel);
				}

				return Wait(context, random, result, error);
			});
		}

		DynValue Wait(ScriptExecutionContext context, Random random, DynValue result, Exception error)
		{
			var source = new TaskCompletionSource<DynValue>(random.Next(4) == 0 ? TaskCreationOptions.RunContinuationsAsynchronously : TaskCreationOptions.None);
			Action end = () => { if (error != null) source.SetException(error); else source.SetResult(result); };

			switch (random.Next(8))
			{
				case 0:
					// Done before the function returns: no wait.
					end();
					return context.Await(source.Task);
				case 1:
				case 2:
				case 3:
					m_Loop.Work.Add(end);
					m_Methods.Next = source.Task;
					return DynValue.NewTailCallReq(m_MethodValues[random.Next(3)], UserData.Create(m_Methods));
				case 4:
				{
					// Work that answers inside OnCompleted, or is done between the question and OnCompleted.
					bool done = false, inside = random.Next(2) == 0;
					return context.Await(ScriptAwaitable.Create(() => done, continuation => { done = true; if (inside) continuation(); else m_Loop.Post(s => continuation(), null); },
						() => { if (error != null) throw error; return result; }));
				}
				case 5:
				{
					bool done = false;
					Action then = null;
					m_Loop.Work.Add(() => { done = true; if (then != null) then(); });
					return context.Await(ScriptAwaitable.Create(() => done, continuation => then = continuation, () => { if (error != null) throw error; return result; }));
				}
				default:
					m_Loop.Work.Add(end);
					return context.Await(source.Task);
			}
		}
	}

	static string Text(Task<DynValue> task)
	{
		if (!task.IsCompleted)
			return "NOT COMPLETED";

		if (task.IsCanceled)
			return "CANCELLED";

		if (task.IsFaulted)
			return Text(task.Exception.InnerException);

		return task.Result.String;
	}

	static string Text(Exception e)
	{
		return e is ScriptInterruptedException ? "STOPPED" : "HOST " + e.GetType().Name + ": " + (e as InterpreterException)?.DecoratedMessage + e.Message + (e is InterpreterException ? "" : "\n" + e.StackTrace) + "\n";
	}

	/// <summary>
	/// The steps of a load count at once, but the handler is asked when the instructions that were left have run, or after a
	/// wait: a program that loads much is stopped earlier with waits.
	/// </summary>
	static bool IsEarlier(string program, string free, string text, string printed)
	{
		return text == "STOPPED" && program.Contains("load") && free.StartsWith(printed, StringComparison.Ordinal);
	}

	static string Stuck(Loop loop, Random random, Func<bool> done)
	{
		for (int steps = 0; !done(); steps++)
			if (!loop.Step(random) || steps > 5000000)
				return "STUCK";

		return null;
	}

	/// <summary>What is left of works and posts after a run, which must run no code of the script.</summary>
	static void Drain(Loop loop, Random random)
	{
		while (loop.Step(random)) { }
	}

	static string RunLoop(Host host, Program_ p, Loop loop, Random random, string program, long autoYield)
	{
		try
		{
			Coroutine coroutine = host.Script.CreateCoroutine(p.Run).Coroutine;
			coroutine.AutoYieldCounter = autoYield;
			DynValue result = coroutine.Resume(program, false);

			for (long k = 0; coroutine.State == CoroutineState.ForceSuspended;)
			{
				if (k * Math.Max(1, autoYield) > MaxInstructions)
					return "TOO LONG";

				if (coroutine.Awaited != null && !coroutine.Awaited.IsCompleted)
				{
					// A resume before the work is done runs nothing.
					if (random.Next(3) == 0)
					{
						string before = p.Printed();
						coroutine.Resume();

						if (before != p.Printed() || coroutine.State != CoroutineState.ForceSuspended)
							return "A RESUME BEFORE THE END RAN CODE";
					}

					if (coroutine.Awaited.IsCompleted)
						continue;

					// Case 4 of Wait is done when somebody asks to be told.
					if (loop.Work.Count == 0 && !loop.RunPosted())
						coroutine.Awaited.OnCompleted(() => { });
					else
						loop.Step(random);

					continue;
				}

				result = coroutine.Resume();

				if (coroutine.Awaited == null)
					k++;
			}

			return coroutine.State == CoroutineState.Suspended ? "HOST ScriptRuntimeException: yield" : result.String;
		}
		catch (Exception e)
		{
			return Text(e);
		}
	}

	/// <summary>The host drives the coroutine for a while and then gives it up.</summary>
	static string Abandon(Host host, Program_ p, Loop loop, Random random, string program)
	{
		try
		{
			Coroutine coroutine = host.Script.CreateCoroutine(p.Run).Coroutine;
			DynValue result = coroutine.Resume(program, false);

			for (int k = random.Next(1, 30); coroutine.State == CoroutineState.ForceSuspended && k > 0; k--)
			{
				if (coroutine.Awaited.IsCompleted)
					coroutine.Resume();
				else if (random.Next(4) == 0)
					coroutine.Awaited.OnCompleted(() => { });
				else
					loop.Step(random);
			}

			if (coroutine.State == CoroutineState.ForceSuspended)
				coroutine.Abandon();

			return "";
		}
		catch (Exception e)
		{
			return Text(e);
		}
	}

	const string Use = @"
		local co, main = coroutine.running()
		local t = {}
		for i = 1, 20 do t[i] = coroutine.wrap(function(x) local y = coroutine.yield(x) return y end)(i) end
		return tostring(main) .. #t .. tostring(pcall(error, 'x')) .. select(2, pcall(string.rep))";

	/// <summary>
	/// After a run has ended, however it ended: the works that are still open end late, in any order. No Lua code runs
	/// then, and the Script can be used before, between and after them.
	/// </summary>
	static string Late(Host host, Program_ p, Loop loop, Random random, string use)
	{
		string printed = p.Printed();
		int calls = p.Calls;

		for (bool more = true; more;)
		{
			if (random.Next(3) == 0)
			{
				string used = host.Script.DoString(Use).String;

				if (used != use)
					return "THE SCRIPT IS " + used;
			}

			host.Mark();
			more = loop.Step(random);

			if (!host.IsMarked)
				return "LUA CODE RAN";
		}

		if (p.Calls != calls || p.Printed() != printed)
			return "CODE RAN: " + p.Printed();

		string last = host.Script.DoString(Use).String;
		return last == use ? "" : "THE SCRIPT IS " + last;
	}

	static int Main(string[] args)
	{
		Script.DefaultOptions.BinaryChunks = BinaryChunks.Allowed; // these programs load what string.dump and Script.Dump give
		if (args.Length < 2)
		{
			Console.Error.WriteLine("usage: awaits harness.lua programs.txt [seed] [differences to show of a kind] [only this program]");
			return 64;
		}

		int code = 0;
		var thread = new Thread(() => code = Run(args), 64 << 20);
		thread.Start();
		thread.Join();
		return code;
	}

	static int Run(string[] args)
	{
		string harness = File.ReadAllText(args[0], Bytes);
		string[] programs = File.ReadAllText(args[1], Bytes).TrimEnd('\n').Split(new[] { "\n--@@@\n" }, StringSplitOptions.None);
		int seed = args.Length > 2 ? int.Parse(args[2]) : 1, show = args.Length > 3 ? int.Parse(args[3]) : 3, only = args.Length > 4 ? int.Parse(args[4]) - 1 : -1;
		UserData.RegisterType<Methods>(InteropAccessMode.Reflection);
		Script.DefaultOptions.UseLuaErrorLocations = false;
		// REGISTER_VM=1 or 0: with register code or without, where this interpreter has that option; unset is its default. A wait
		// in "return f()" counts two instructions more with it: a budget ends earlier with waits.
		PropertyInfo registers = typeof(ScriptOptions).GetProperty("RegisterVm");

		if (registers != null && Environment.GetEnvironmentVariable("REGISTER_VM") is string engine)
			registers.SetValue(Script.DefaultOptions, engine == "1", null);

		if (registers != null && (bool)registers.GetValue(Script.DefaultOptions, null))
			Near = Offsets(-300);

		Script.DefaultOptions.LanguageVersion = Environment.GetEnvironmentVariable("LUA_VERSION") == "5.5" ? LuaVersion.Lua55 : LuaVersion.Lua52;
		var loop = new Loop();
		SynchronizationContext.SetSynchronizationContext(loop);
		var findings = new SortedDictionary<string, List<Tuple<int, string, string>>>();
		long runs = 0, waits = 0, stopped = 0, cancelled = 0, refused = 0;
		Host plain = null, other = null;
		string previous = null, previousFree = null;
		Host refusing = null;
		var coroutines = new List<WeakReference>();
		long late = 0, grown = 0, left = 0, seen = 0;
		var ends = new int[5];
		AppDomain.CurrentDomain.FirstChanceException += (s, e) =>
		{
			if (refusing != null && refusing.Refused < 0 && e.Exception is ScriptRuntimeException && e.Exception.Message == "not enough memory")
				refusing.Refused = 0;
		};

		for (int n = 0; n < programs.Length; n++)
		{
			if (only >= 0 && n != only)
				continue;

			var random = new Random(seed * 100003 + n);
			string program = programs[n] + "\n";

			if (plain == null || n % 40 == 0 || only >= 0)
			{
				int wrap = seed * 1009 + n / 40;
				plain = new Host(harness, wrap, loop);
				other = new Host(harness, wrap, loop);
				previous = null;
			}

			int fail = random.Next(3) == 0 ? random.Next(2, 60) : 0;
			double chance = new[] { 1, .5, .2, .05 }[random.Next(4)];

			Action<Host, int, bool> set = (host, k, wait) =>
			{
				Program_ x = host.Programs[k];
				x.WaitChance = wait ? chance : 0;
				x.FailEvery = fail;
				x.Calls = x.Waits = 0;
				x.CancelAt = -1;
				x.Anywhere = false;
				x.Coroutines = null;
				x.Random = random;
				host.Programs[0].StopAt = MaxInstructions;
			};

			Func<Host, int, string, CancellationToken, Task<DynValue>> start = (host, k, text, token) => { runs++; return host.Programs[k].Run.Function.CallAsync(token, text, false); };

			Action<string, string, string> check = (how, expected, actual) =>
			{
				if (expected == actual)
					return;

				List<Tuple<int, string, string>> list;

				if (!findings.TryGetValue(how, out list))
					findings[how] = list = new List<Tuple<int, string, string>>();

				list.Add(Tuple.Create(n, expected, actual));
			};

			set(plain, 0, false);
			Task<DynValue> task = start(plain, 0, program, CancellationToken.None);

			if (!task.IsCompleted)
			{
				check("0 waits without a wait", "", "not completed");
				plain = null;
				continue;
			}

			string free = Text(task);

			if (free == "STOPPED" || free.StartsWith("SYNTAX"))
				continue;

			// waits
			set(other, 0, true);
			task = start(other, 0, program, CancellationToken.None);
			check("1 waits", free, Stuck(loop, random, () => task.IsCompleted) ?? Text(task));
			int total = other.Programs[0].Waits;
			waits += total;
			Drain(loop, random);

			// loop
			set(other, 0, true);
			runs++;
			string looped = RunLoop(other, other.Programs[0], loop, random, program, random.Next(2) == 0 ? 0 : random.Next(1, 50));

			if (looped.StartsWith("HOST ScriptRuntimeException: yield") && free.Contains("yield from outside"))
				looped = free;

			check("2 loop", free, looped);
			Drain(loop, random);

			// stop: the same instruction, with and without waits
			long at = random.Next(1, 1 << random.Next(8, 15));
			set(plain, 0, false);
			plain.Programs[0].StopAt = at;
			string a = Text(start(plain, 0, program, CancellationToken.None)), aPrinted = plain.Programs[0].Printed();
			set(other, 0, true);
			other.Programs[0].StopAt = at;
			task = start(other, 0, program, CancellationToken.None);
			string b = Stuck(loop, random, () => task.IsCompleted) ?? Text(task);
			Drain(loop, random);
			stopped += a == "STOPPED" ? 1 : 0;
			string bPrinted = other.Programs[0].Printed();

			// pcall(f) with an f that waits runs one instruction more, and a wait that goes through coroutine.resume up to ten:
			// the output at one of the next instructions is fine too.
			for (int k = 0; k < Near.Length && a + aPrinted != b + bPrinted; k++)
			{
				set(plain, 0, false);
				plain.Programs[0].StopAt = Math.Max(1, at + Near[k]);
				a = Text(start(plain, 0, program, CancellationToken.None));
				aPrinted = plain.Programs[0].Printed();
			}

			if (!IsEarlier(program, free, b, bPrinted))
				check("3 stop", a + "\n" + aPrinted, b + "\n" + bPrinted);

			// cancel
			if (total > 0)
			{
				set(other, 0, true);
				Program_ p = other.Programs[0];
				p.CancelAt = random.Next(1, total + 1);
				p.Cancel = new CancellationTokenSource();
				task = start(other, 0, program, p.Cancel.Token);
				string end = Stuck(loop, random, () => task.IsCompleted) ?? Text(task), printed = p.Printed();
				int calls = p.Calls;
				Drain(loop, random);

				if (end == "CANCELLED")
				{
					cancelled++;

					if (!free.StartsWith(printed, StringComparison.Ordinal))
						check("4 cancel, not a prefix", free, printed);

					check("4 cancel, code after it", calls + "\n" + printed, p.Calls + "\n" + p.Printed());
				}
				else
				{
					check("4 cancel, not reached", free, end);
				}
			}

			// memory
			{
				set(other, 0, true);
				other.Script.MemoryLimit = other.Script.MeasureMemory() + (long)Math.Exp(Math.Log(3000) + random.NextDouble() * Math.Log(300));
				other.Refused = -1;
				refusing = other;
				task = start(other, 0, program, CancellationToken.None);
				string end = Stuck(loop, random, () => task.IsCompleted) ?? Text(task);
				refusing = null;
				Drain(loop, random);
				other.Script.MemoryLimit = 0;

				if (other.Refused < 0)
					check("5 memory", free, end);
				else if (end == "STUCK" || end.StartsWith("HOST") && !end.Contains("not enough memory"))
					check("5 memory, refused", free, end);

				refused += other.Refused < 0 ? 0 : 1;
			}

			// two programs on one Script
			if (previous != null)
			{
				long stopAt = random.Next(2) == 0 ? MaxInstructions : random.Next(1, 1 << random.Next(10, 15));
				var alone = new string[2];
				string[] texts = { program, previous };

				for (int k = 0; k < 2; k++)
				{
					set(plain, k, false);
					plain.Programs[0].StopAt = stopAt;
					alone[k] = Text(start(plain, k, texts[k], CancellationToken.None)) + "\n" + plain.Programs[k].Printed();
				}

				set(other, 0, true);
				set(other, 1, true);
				other.Programs[0].StopAt = stopAt;
				var tasks = new[] { start(other, 0, texts[0], CancellationToken.None), null };

				for (int k = random.Next(20); k > 0 && loop.Step(random); k--) { }

				tasks[1] = start(other, 1, texts[1], CancellationToken.None);
				string stuck = Stuck(loop, random, () => tasks[0].IsCompleted && tasks[1].IsCompleted);
				Drain(loop, random);

				for (int k = 0; k < 2; k++)
				{
					string together = (stuck ?? Text(tasks[k])) + "\n" + other.Programs[k].Printed();

					for (int d = 0; d < Near.Length && stopAt != MaxInstructions && alone[k] != together; d++)
					{
						set(plain, k, false);
						plain.Programs[0].StopAt = Math.Max(1, stopAt + Near[d]);
						alone[k] = Text(start(plain, k, texts[k], CancellationToken.None)) + "\n" + plain.Programs[k].Printed();
					}

					if (stopAt == MaxInstructions || !IsEarlier(texts[k], k == 0 ? free : previousFree, stuck ?? Text(tasks[k]), other.Programs[k].Printed()))
						check(stopAt == MaxInstructions ? "6 two" : "6 two, stopped", alone[k], together);
				}
			}

			// what happens after the end
			for (int way = 0; way < 5; way++)
			{
				string how = "8 after " + new[] { "the end", "a cancel", "a stop", "a refused allocation", "Abandon" }[way];
				Host host = other;
				Program_ p = host.Programs[0];
				Func<long> settled = () =>
				{
					set(host, 0, false);
					start(host, 0, "P(1)\n", CancellationToken.None);
					return host.Held();
				};
				string use = host.Script.DoString(Use).String;
				long before = settled();
				set(host, 0, true);
				p.Anywhere = true;
				p.Coroutines = coroutines;
				p.Cancel = new CancellationTokenSource();

				if (way == 1)
					p.CancelAt = random.Next(1, Math.Max(1, total) + 1);
				else if (way == 2)
					p.StopAt = random.Next(1, 1 << random.Next(8, 13));
				else if (way == 3)
					host.Script.MemoryLimit = host.Script.MeasureMemory() + (long)Math.Exp(Math.Log(3000) + random.NextDouble() * Math.Log(100));

				string end;

				if (way == 4)
				{
					end = Abandon(host, p, loop, random, program);
					runs++;
				}
				else
				{
					task = start(host, 0, program, p.Cancel.Token);
					end = Stuck(loop, random, () => task.IsCompleted) ?? Text(task);
				}

				if (way == 3)
					host.Script.MemoryLimit = 0;

				p.StopAt = MaxInstructions;
				late += loop.Work.Count;
				ends[way] += loop.Work.Count > 0 ? 1 : 0;
				check(how, "", end == "STUCK" ? end : Late(host, p, loop, random, use));
				task = null;
				long after = settled();
				grown = Math.Max(grown, after - before);

				if (after > before + 2000)
					check(how + ", memory", "", (after - before) + " bytes more, " + end);
			}

			// one is cancelled while the other goes on
			if (previous != null && total > 0)
			{
				set(other, 0, true);
				set(other, 1, true);
				Program_ p = other.Programs[0];
				p.Anywhere = true;
				p.CancelAt = random.Next(1, total + 1);
				p.Cancel = new CancellationTokenSource();
				Task<DynValue> ends1 = start(other, 0, program, p.Cancel.Token), goesOn = start(other, 1, previous, CancellationToken.None);
				string stuck = Stuck(loop, random, () => ends1.IsCompleted);
				string printed = p.Printed();
				int calls = p.Calls;
				stuck = stuck ?? Stuck(loop, random, () => goesOn.IsCompleted);
				Drain(loop, random);
				check("8 beside another", calls + "\n" + printed, p.Calls + "\n" + p.Printed());

				set(plain, 1, false);
				check("8 the other", Text(start(plain, 1, previous, CancellationToken.None)), stuck ?? Text(goesOn));
			}

			if (n % 40 == 39 || n == programs.Length - 1)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
				int alive = coroutines.Count(x => x.IsAlive);
				seen += coroutines.Count;
				left = Math.Max(left, alive);
				check("9 coroutines that nobody frees", "", alive > 20 ? alive + " of " + coroutines.Count : "");
				coroutines.Clear();
			}

			previous = program;
			previousFree = free;

			// Anything a run left behind shows here.
			set(other, 0, false);
			check("7 without waits after all these", free, Text(start(other, 0, program, CancellationToken.None)));
		}

		Console.WriteLine("{0} programs, {1} runs, {2} waits, {3} stopped, {4} cancelled, {5} out of memory, {6} findings", programs.Length, runs, waits, stopped, cancelled, refused, findings.Sum(x => x.Value.Count));

		Console.WriteLine("after the end: {0} works ended late, runs with such work: {1}; at most {2} bytes more, {3} of {4} coroutines left", late, string.Join(" ", ends), grown, left, seen);

		foreach (var kind in findings)
		{
			Console.WriteLine("== " + kind.Key + ": " + kind.Value.Count);

			foreach (var d in kind.Value.OrderBy(x => programs[x.Item1].Length).Take(show))
			{
				string[] x = d.Item2.Split('\n'), y = d.Item3.Split('\n');
				int k = 0;

				while (k < x.Length && k < y.Length && x[k] == y[k])
					k++;

				Console.WriteLine("--- #{0}, {1} characters, line {2}\n  without: {3}\n  with   : {4}", d.Item1 + 1, programs[d.Item1].Length, k + 1, k < x.Length ? x[k] : "-", k < y.Length ? string.Join(" | ", y.Skip(k).Take(4)) : "-");
			}
		}

		return findings.Count == 0 ? 0 : 1;
	}
}
