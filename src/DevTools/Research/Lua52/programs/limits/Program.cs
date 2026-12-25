using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using MoonSharp.Interpreter;

/// <summary>
/// Runs each program of a file (limits.py) free, in a new Script, and then in a Script that is stopped again and again:
///   again     free, after the stops of the programs before it: has to print what the free run printed
///   memory    under a random memory limit: the same up to the first "not enough memory", and the managed heap has to stay
///             under 1.5 times the limit, but for what an error takes on its way (ErrorBytes)
///   stop      stopped by the interrupt handler at a random instruction: a prefix
///   library   stopped at a random report of a library function's work: a prefix
///   time      stopped at a random moment, by a handler that is asked as often as a host's: a prefix, and at most 50 ms late
///   both      a memory limit and a stop
/// Everywhere: only script errors and the two stops reach the host, Script.MeasureMemory grows as the managed heap does, a
/// stopped program leaves nothing behind, and two calls of the handler are at most 50 ms apart. The time is that of the thread
/// without collections and without the texts that the C# functions here make: a script that calls the host does few instructions.
/// </summary>
static class Limits
{
	const long FreeInstructions = 20000000;
	// Never reached. Without any limit a Script keeps the stacks of a deep recursion.
	const long NoLimit = 1L << 40;
	const double FreeMilliseconds = 1000, LateMilliseconds = 50, HeapOverLimit = 1.5, HeapOverMeasured = 1.5;
	const double HangsCpuSeconds = 60, HangsWallSeconds = 600;
	static readonly Encoding Bytes = Encoding.GetEncoding("iso-8859-1");
	static readonly Regex Address = new Regex(@"(\w+): 0?x?[0-9A-Fa-f]{8,}", RegexOptions.CultureInvariant);

	[StructLayout(LayoutKind.Sequential)]
	struct Timespec { public long Seconds, Nanoseconds; }

	[DllImport("libc")]
	static extern int clock_gettime(int clock, out Timespec time);

	// What the C# functions of this file took to make their texts: the time of a host, which no handler call can cut.
	static double s_Own;

	/// <summary>CPU time of this thread without the pauses of the garbage collector and without <see cref="s_Own"/>.</summary>
	static double Now()
	{
		Timespec t;
		clock_gettime(3, out t); // CLOCK_THREAD_CPUTIME_ID
		return t.Seconds * 1e3 + t.Nanoseconds / 1e6 - GC.GetTotalPauseDuration().TotalMilliseconds - s_Own;
	}

	static long Heap()
	{
		GC.Collect();
		return GC.GetTotalMemory(false);
	}

	[MoonSharpUserData]
	public class Thing
	{
		readonly double m_Id;
		public Thing(double id) { m_Id = id; }
		public string Name { get { return "thing " + m_Id; } }
		public object Kept { get; set; }
		public string Text { get { return new string('p', (int)m_Id); } }
		public string this[int i] { get { return Text + i; } }
		public double Get() { return m_Id; }
		public string Long(int n) { return new string('l', n); }
	}

	enum Outcome { Ended, Error, Stopped, Host }

	sealed class Result
	{
		public string Text;
		public Outcome Outcome;
		public string Error;
		public double Milliseconds, Gap, Late;
		public long Instructions, HeapGrowth, Measured, MostHeap;
		public int Refused = -1; // length of the text at the first "not enough memory"
	}

	sealed class Host
	{
		public readonly Script Script;
		readonly DynValue m_NewEnvironment;
		readonly object m_Debug, m_Processor;
		readonly FieldInfo m_Next, m_Work, m_Executed, m_Countdown, m_Armed;
		readonly MethodInfo m_Rearm;

		readonly StringBuilder m_Out = new StringBuilder();
		int m_Lines, m_Fuel;
		// How this run is stopped; the defaults never do.
		public long StopAt = long.MaxValue;
		public int StopAtReport = int.MaxValue;
		public double Deadline = double.MaxValue;
		// Heap measurements to take from handler calls and refusals.
		public int Samples;

		double m_LastCall;
		bool m_Running;
		int m_Reports, m_Until;
		long m_HeapBefore;
		Result m_Result;

		public Host()
		{
			Script = new Script(CoreModules.Preset_Complete);

			// WATCHED=1: with a time limit that does not end, and the profiler on. Nothing may change.
			if (Environment.GetEnvironmentVariable("WATCHED") == "1")
			{
				Script.TimeLimitMs = 600000;
				new MoonSharp.Interpreter.Diagnostics.ScriptProfiler(Script).Enabled = true;
			}

			Script.Options.InterruptHandler = Interrupt;
			Script.MemoryLimit = NoLimit;
			Table g = Script.Globals;
			g["P"] = DynValue.NewCallback(Print);
			g["B"] = DynValue.NewCallback((c, a) => { if (--m_Fuel < 0) throw new ScriptRuntimeException("fuel"); return DynValue.Void; });
			g["obj"] = DynValue.NewCallback((c, a) => UserData.Create(new Thing(a[0].Number)));
			g["callback"] = DynValue.NewCallback((c, a) => { double d = a[0].Number; return DynValue.NewCallback((c2, a2) => DynValue.NewNumber(d)); });
			g["text"] = DynValue.NewCallback((c, a) => DynValue.NewString(new string('h', (int)a[0].Number) + a[1].Number));
			g["two"] = DynValue.NewCallback((c, a) => DynValue.NewTuple(DynValue.NewString("one " + a[0].Number), DynValue.NewString("two " + a[0].Number)));
			g["list"] = DynValue.NewCallback((c, a) => 
			{
				double start = Now();
				DynValue[] texts = new DynValue[Math.Max(0, (int)a[0].Number)];

				for (int i = 0; i < texts.Length; i++)
					texts[i] = DynValue.NewString("item " + (i + 1) + a[1].Number);

				s_Own += Now() - start;
				var t = new Table(c.GetScript());

				foreach (DynValue text in texts)
					t.Append(text);

				return DynValue.NewTable(t);
			});
			g["call"] = DynValue.NewCallback((c, a) => c.Call(a[0], a.GetArray(1)));
			g["call2"] = DynValue.NewCallback((c, a) => a[0].Function.Call(a.GetArray(1)));
			g["range"] = DynValue.NewTable(Script, Enumerable.Range(1, 6000).Select(i => DynValue.NewNumber(i)).ToArray());
			m_NewEnvironment = Script.DoString(@"
				local base, getmt, real = _G, debug.getmetatable, tostring
				return function()
					local e = {}
					for k, v in next, base do e[k] = v end
					for _, n in ipairs{'string', 'table', 'math', 'coroutine', 'bit32', 'json', 'dynamic', 'os'} do if base[n] then local t = {} for k, v in next, base[n] do t[k] = v end e[n] = t end end
					e.debug = {traceback = debug.traceback, getinfo = debug.getinfo}
					e.tostring = function(v) local t = type(v) if (t == 'table' and not (getmt(v) and getmt(v).__tostring)) or t == 'function' or t == 'thread' then return '<' .. t .. '>' end return real(v) end
					e._G, e.env, e.loadbc = e, e, load
					return e
				end", null, "limits");

			const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
			m_Processor = typeof(Script).GetField("m_MainProcessor", any).GetValue(Script);
			m_Debug = m_Processor.GetType().GetField("m_Debug", any).GetValue(m_Processor);
			Type debug = m_Debug.GetType();
			m_Next = debug.GetField("NextInterruptCheck", any);
			m_Work = debug.GetField("LibraryWork", any);
			m_Executed = debug.GetField("Executed", any);
			m_Armed = debug.GetField("Armed", any);
			m_Countdown = debug.GetField("Countdown", any);
			m_Rearm = debug.GetMethod("Rearm", any);
		}

		DynValue Print(ScriptExecutionContext context, CallbackArguments args)
		{
			if (++m_Lines > 200)
				throw new ScriptRuntimeException("toomuch");

			for (int i = 0; i < args.Count; i++)
				m_Out.Append(i > 0 ? " " : "").Append(Show(args[i], 0));

			m_Out.Append('\n');
			return DynValue.NewTuple(args.GetArray());
		}

		static string Show(DynValue v, int depth)
		{
			switch (v.Type)
			{
				case DataType.String:
					string s = v.String.Length > 200 ? v.String.Substring(0, 200) + "<cut " + v.String.Length + ">" : v.String;
					return "\"" + Address.Replace(s, "$1: ADDR").Replace("\n", "\\n") + "\"";
				case DataType.Number:
				case DataType.Boolean:
				case DataType.Nil:
				case DataType.Void:
					return v.ToPrintString();
				case DataType.Table:
					if (depth > 1)
						return "{..}";

					return "{" + string.Join(",", v.Table.Pairs.Take(20).Select(p => Show(p.Key, 2) + "=" + Show(p.Value, depth + 1))) + "}";
				default:
					return "<" + v.Type + ">";
			}
		}

		bool Interrupt(long executed)
		{
			if (!m_Running)
				return false;

			bool report = (long)m_Next.GetValue(m_Debug) != executed + 10000; // of a library function, not between two instructions
			double now = Now();
			m_Result.Gap = Math.Max(m_Result.Gap, now - m_LastCall);
			m_Result.Instructions = executed;

			if (Samples > 0 && --m_Until <= 0)
				Sample();

			if (StopAtReport != int.MaxValue)
			{
				if (report && ++m_Reports >= StopAtReport)
					return true;

				m_Work.SetValue(m_Debug, 9999); // the next report comes here too
			}

			m_LastCall = Now();
			return executed >= StopAt || now >= Deadline || executed >= FreeInstructions || now >= m_End;
		}

		double m_End;

		/// <summary>What the script holds without the names of the chunks it loaded, which stay as long as it does.</summary>
		public long Held()
		{
			return Script.MeasureMemory() - (long)typeof(Script).GetField("m_SourceBytes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Script);
		}

		void Sample()
		{
			Samples--;
			m_Until = s_Random.Next(1, 1 << s_Random.Next(1, 8));
			m_Result.MostHeap = Math.Max(m_Result.MostHeap, Heap() - m_HeapBefore - ErrorBytes());
		}

		/// <summary>
		/// What the limit does not count while an error leaves the calls of a coroutine (docs/hosting.md): a copy of its frames and the
		/// list of the calls in the error.
		/// </summary>
		long ErrorBytes()
		{
			long frames = 0;

			foreach (object processor in (System.Collections.IEnumerable)Field(m_Processor, "m_CoroutinesStack"))
			{
				object kept = Field(Field(processor, "m_Kept"), "Frames");
				frames += kept == null ? 0 : ((Array)Field(kept, "m_Items")).Length;
			}

			return frames * (72 + 120);
		}

		static object Field(object o, string name)
		{
			return o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
		}

		void Refusal(object sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
		{
			if (!(e.Exception is ScriptRuntimeException) || !e.Exception.Message.Contains("not enough memory"))
				return;

			if (m_Result.Refused < 0)
				m_Result.Refused = m_Out.Length;

			if (Samples > 0 && s_Random.Next(3) == 0)
				Sample();
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		public Result Run(string source, bool measure = false)
		{
			var result = m_Result = new Result();
			m_Out.Clear();
			m_Lines = m_Reports = 0;
			m_Fuel = 400;
			m_Until = 1;
			long limit = Script.MemoryLimit;
			Script.MemoryLimit = NoLimit;
			DynValue environment = Script.Call(m_NewEnvironment), returned = null, chunk = null;
			long measured = 0;

			if (measure)
				measured = Script.MeasureMemory();

			if (measure || Samples > 0)
				m_HeapBefore = Heap();

			Script.MemoryLimit = limit;
			AppDomain.CurrentDomain.FirstChanceException += Refusal;
			m_Running = true;

			if (StopAt != long.MaxValue)
				m_Next.SetValue(m_Debug, StopAt);

			if (StopAtReport != int.MaxValue)
				m_Work.SetValue(m_Debug, 9999);

			double start = m_LastCall = Now();
			m_End = start + FreeMilliseconds;

			if (Deadline != double.MaxValue)
				Deadline += start;

			try
			{
				chunk = Script.LoadString(source, environment.Table, "c");
				m_LastCall = Now(); // the host's own load has no calls of the handler

				if (StopAt != long.MaxValue)
				{
					// The count starts with the call, which would arm the handler for later: ask for it inside.
					environment.Table["env"] = environment;
					returned = Script.Call(DynValue.NewCallback((c, a) => { m_Next.SetValue(m_Debug, StopAt); m_Rearm.Invoke(m_Debug, new object[] { 0 }); return DynValue.NewTailCallReq(chunk, a.GetArray()); }), "A", 2, DynValue.Nil, "z");
				}
				else
				{
					returned = Script.Call(chunk, "A", 2, DynValue.Nil, "z");
				}

				result.Outcome = Outcome.Ended;
			}
			catch (ScriptInterruptedException)
			{
				result.Outcome = Outcome.Stopped;
			}
			catch (InterpreterException e) when (e is ScriptRuntimeException || e is SyntaxErrorException)
			{
				result.Outcome = Outcome.Error;
				result.Error = Address.Replace(e.DecoratedMessage ?? e.Message, "$1: ADDR");
			}
			catch (Exception e)
			{
				result.Outcome = Outcome.Host;
				result.Error = e.GetType().Name + ": " + e.Message + "\n" + string.Join("\n", (e.StackTrace ?? "").Split('\n').Take(12));
			}

			double end = Now();
			m_Running = false;
			AppDomain.CurrentDomain.FirstChanceException -= Refusal;
			result.Milliseconds = end - start;
			result.Gap = Math.Max(result.Gap, end - m_LastCall);
			result.Late = end - Deadline;
			StopAt = long.MaxValue;
			StopAtReport = int.MaxValue;
			Deadline = double.MaxValue;
			Script.MemoryLimit = NoLimit;

			if (measure)
			{
				Table keep = environment.Table.Get("keep").Table;
				// Through a global: only what the script itself can reach counts. First, because it lets go of some things.
				Script.Globals["held"] = DynValue.NewTable(Script, environment, chunk ?? DynValue.Nil);
				result.Measured = Script.MeasureMemory() - measured;
				Script.Globals["held"] = DynValue.Nil;
				result.HeapGrowth = Heap() - m_HeapBefore;
				GC.KeepAlive(keep);
			}

			result.Text = m_Out + (result.Outcome == Outcome.Ended ? "END " + Show(returned.ToScalar(), 0) : result.Outcome == Outcome.Error ? "ERROR " + result.Error : "") + "\n";
			GC.KeepAlive(environment);
			GC.KeepAlive(chunk);
			return result;
		}
	}

	static Random s_Random;
	static readonly SortedDictionary<string, List<string>> s_Findings = new SortedDictionary<string, List<string>>();
	static readonly List<Tuple<double, string>> s_Ratios = new List<Tuple<double, string>>();

	static void Find(string kind, int program, string text)
	{
		List<string> list;

		if (!s_Findings.TryGetValue(kind, out list))
			s_Findings[kind] = list = new List<string>();

		list.Add("#" + (program + 1) + " " + text);
	}

	static string FirstDifference(string a, string b)
	{
		string[] x = a.Split('\n'), y = b.Split('\n');
		int k = 0;

		while (k < x.Length && k < y.Length && x[k] == y[k])
			k++;

		Func<string[], string> line = l => k >= l.Length ? "-" : l[k].Length > 160 ? l[k].Substring(0, 160) : l[k];
		return "line " + (k + 1) + "\n    free  " + line(x) + "\n    other " + line(y);
	}

	static int Main(string[] args)
	{
		Script.DefaultOptions.BinaryChunks = BinaryChunks.Allowed; // these programs load what string.dump and Script.Dump give
		if (args.Length < 1)
		{
			Console.Error.WriteLine("usage: limits programs.txt [seed] [findings to show of a kind] [only this program]");
			return 64;
		}

		string[] programs = File.ReadAllText(args[0], Bytes).TrimEnd('\n').Split(new[] { "\n--@@@\n" }, StringSplitOptions.None);
		int seed = args.Length > 1 ? int.Parse(args[1]) : 1, show = args.Length > 2 ? int.Parse(args[2]) : 5, only = args.Length > 3 ? int.Parse(args[3]) - 1 : -1;
		UserData.RegisterType<Thing>(InteropAccessMode.Reflection);
		Script.DefaultOptions.LanguageVersion = Environment.GetEnvironmentVariable("LUA_VERSION") == "5.2" ? LuaVersion.Lua52 : LuaVersion.Lua55;
		int now = 0, stops = 0, refusals = 0;
		double worstLate = 0;

		// A program that no limit stops, or that ends the process, has to be known by its number.
		var watchdog = new Thread(() =>
		{
			// In CPU time, because a busy machine can make one second a minute. The wall clock is for a program that waits.
			int last = -1;
			TimeSpan cpu = TimeSpan.Zero;
			var wall = System.Diagnostics.Stopwatch.StartNew();

			while (true)
			{
				Thread.Sleep(1000);
				TimeSpan used = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime;

				if (now != last)
				{
					last = now;
					cpu = used;
					wall.Restart();
				}
				else if ((used - cpu).TotalSeconds > HangsCpuSeconds || wall.Elapsed.TotalSeconds > HangsWallSeconds)
				{
					Console.WriteLine("HANGS #{0} after {1:0} s of CPU time in {2:0} s, seed {3}:", now + 1, (used - cpu).TotalSeconds, wall.Elapsed.TotalSeconds, seed);
					Console.WriteLine(programs[now]);
					Environment.Exit(3);
				}
			}
		}) { IsBackground = true };
		watchdog.Start();
		int code = 0;
		var thread = new Thread(() =>
		{
			Host used = null;
			new Host().Run("P(1)", true); // what the first run makes for the process is not the program's

			for (int n = 0; n < programs.Length; n++)
			{
				if (only >= 0 && n != only)
					continue;

				now = n;
				File.WriteAllText(args[0] + ".at", (n + 1).ToString());
				s_Random = new Random(seed * 100003 + n);
				string program = programs[n] + "\n";

				// Names of chunks stay in a Script, so take a new one now and then.
				if (used == null || n % 40 == 0)
					used = new Host();

				Result free = new Host().Run(program, true);
				Action<string, Result> check = (how, r) =>
				{
					if (r.Outcome == Outcome.Host)
						Find("1 exception in the host", n, how + ": " + r.Error);

					if (r.Gap > LateMilliseconds && how != "again")
					{
						// Once more: the machine can have been busy.
						double least = Math.Min(r.Gap, Math.Min(new Host().Run(program).Gap, new Host().Run(program).Gap));

						if (least > LateMilliseconds && how == "free")
							Find("5 handler not asked", n, how + ": " + least.ToString("0") + " ms");
					}
				};
				check("free", free);
				double heap = free.HeapGrowth, counted = free.Measured;

				if (Math.Max(heap, counted) > 300000)
					s_Ratios.Add(Tuple.Create(heap / Math.Max(1, counted), string.Format("#{0} heap {1:0.00} MB, measured {2:0.00} MB", n + 1, heap / 1e6, counted / 1e6)));

				if (heap > 1e6 && heap > HeapOverMeasured * counted)
					Find("8 heap that is not measured", n, string.Format("{0:0.00} MB, measured {1:0.00}", heap / 1e6, counted / 1e6));

				if (free.Outcome == Outcome.Host)
					continue;

				// The time decides where these stop.
				bool endless = free.Outcome == Outcome.Stopped;
				Result again = used.Run(program);
				check("again", again);

				if (!endless && again.Outcome != Outcome.Stopped ? again.Text != free.Text : !Prefix(free.Text.TrimEnd('\n'), again.Text) && !Prefix(again.Text.TrimEnd('\n'), free.Text))
					Find("2 another output after a stop", n, FirstDifference(free.Text, again.Text));

				// The stacks grow at a few calls of thousands, and only a limit that a growth reaches shows what is wrong there.
				bool calls = program.StartsWith("--calls", StringComparison.Ordinal);

				foreach (string how in new[] { "memory", "stop", "library", "time", "both" }.Concat(Enumerable.Repeat("memory", calls ? 12 : 0)))
				{
					long before = used.Held(), limit = 0;

					if (how == "memory" || how == "both")
					{
						double room = Math.Max(calls ? 5000000 : 50000, counted * 1.3);
						limit = used.Script.MemoryLimit = used.Script.MeasureMemory() + (long)Math.Exp(Math.Log(20000) + s_Random.NextDouble() * (Math.Log(room) - Math.Log(20000)));
						used.Samples = 6;
					}

					if (how == "stop" || how == "both")
						used.StopAt = s_Random.Next(2) == 0 ? 1 + (long)(s_Random.NextDouble() * free.Instructions) : s_Random.Next(1, 1 << s_Random.Next(4, 18));
					else if (how == "library")
						used.StopAtReport = s_Random.Next(1, 1 << s_Random.Next(1, 12));
					else if (how == "time")
						used.Deadline = s_Random.NextDouble() * Math.Max(0, free.Milliseconds); // the pauses can be more than all when others use the cores

					double deadline = used.Deadline;
					Result r = used.Run(program);
					used.Samples = 0;
					used.Script.MemoryLimit = NoLimit;
					check(how, r);
					stops += r.Outcome == Outcome.Stopped ? 1 : 0;
					refusals += r.Refused >= 0 ? 1 : 0;
					string whole = endless ? free.Text.TrimEnd('\n') : free.Text;
					string text = r.Refused >= 0 ? r.Text.Substring(0, r.Refused) : r.Outcome == Outcome.Stopped ? r.Text.TrimEnd('\n') : r.Text;

					if (r.Outcome == Outcome.Stopped || r.Refused >= 0 ? !Prefix(text, free.Text) && !(endless && Prefix(whole, text)) : !endless && text != free.Text)
						Find("3 not a prefix", n, how + (r.Refused >= 0 ? " (refused)" : r.Outcome == Outcome.Stopped ? " (stopped)" : "") + ": " + FirstDifference(free.Text, text));

					if (how == "time" && r.Outcome == Outcome.Stopped)
					{
						worstLate = Math.Max(worstLate, r.Late);

						for (int k = 0; k < 2 && r.Late > LateMilliseconds; k++)
						{
							used.Deadline = deadline;
							Result once = used.Run(program);

							if (once.Outcome != Outcome.Stopped || once.Late < r.Late)
								r = once;
						}

						if (r.Outcome == Outcome.Stopped && r.Late > LateMilliseconds)
							Find("6 late stop", n, r.Late.ToString("0") + " ms after " + deadline.ToString("0"));
					}

					if (limit > 0 && r.MostHeap > HeapOverLimit * limit)
						Find("4 heap over the limit", n, string.Format("{0}: {1:0.00} MB held under a limit of {2:0.00} MB ({3:0.0} times)", how, r.MostHeap / 1e6, limit / 1e6, (double)r.MostHeap / limit));

					long left = used.Held() - before;

					if (left > 100000)
						Find("7 left behind", n, how + ": " + (left / 1e6).ToString("0.00") + " MB");
				}
			}

			Console.WriteLine("{0} programs, {1} stops, {2} runs out of memory, {3} kinds of findings, latest stop {4:0} ms", only >= 0 ? 1 : programs.Length, stops, refusals, s_Findings.Count, worstLate);
			s_Ratios.Sort((a, b) => a.Item1.CompareTo(b.Item1));

			if (s_Ratios.Count > 0)
			{
				Console.WriteLine("heap / measured, {0} programs: {1}", s_Ratios.Count, string.Join(" ", new[] { 0, .05, .25, .5, .75, .95, 1 }.Select(q => s_Ratios[(int)(q * (s_Ratios.Count - 1))].Item1.ToString("0.00"))));

				foreach (var x in s_Ratios.Take(show).Concat(s_Ratios.Skip(Math.Max(show, s_Ratios.Count - show))))
					Console.WriteLine("  {0:0.00} {1}", x.Item1, x.Item2);
			}

			foreach (var kind in s_Findings)
			{
				Console.WriteLine("== " + kind.Key + ": " + kind.Value.Count);

				foreach (string text in kind.Value.Take(show))
					Console.WriteLine("  " + text);

				code = 1;
			}
		}, 16 << 20);
		thread.Start();
		thread.Join();
		File.Delete(args[0] + ".at");
		return code;
	}

	static bool Prefix(string part, string whole)
	{
		return whole.StartsWith(part, StringComparison.Ordinal);
	}
}
