// games.js of VmLoops with this trial's engine. The commands, the timing and the output are those of Rivals/src/Jint.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using JsEngine;

static class App
{
	static void Count(FunctionCode code, ref int instructions, ref int bytes)
	{
		instructions += code.Code.Length;
		bytes += code.Places.Length;

		foreach (FunctionCode inner in code.Functions)
			Count(inner, ref instructions, ref bytes);
	}

	// A debugger that must not change what a script does. on: it never stops. step, over, out: it stops at each statement that such a step comes to and goes on with the same
	// step; look: into each statement, and it reads all variables and evaluates something.
	static void Watch(Runtime runtime, string how)
	{
		var debugger = new Runtime.ScriptDebugger(runtime) { IsOn = true, StopsAtAll = how != "on" };
		StepKind step = how == "over" ? StepKind.Over : how == "out" ? StepKind.Out : StepKind.Into;
		int stops = 0;
		debugger.Stopped = (reason, error) =>
		{
			stops++;

			if (how == "look" && stops % 199 == 0)
			{
				Value v;
				string text;

				if (!debugger.Evaluate(0, "[1, 2].map(x => x + 1).length + 1", out v, out text) || v.Number != 3)
					throw new Exception("evaluate: " + text);

				if (debugger.Evaluate(0, "(function f() { throw new Error('mine'); })()", out v, out text) || text != "Error: mine")
					throw new Exception("evaluate an error: " + text);

				for (int k = 0; k < Math.Min(debugger.Depth, 3); k++)
				{
					debugger.Frames(k, 1);

					foreach (DebugVariable one in debugger.Locals(k))
						foreach (DebugVariable child in debugger.Children(one.Value))
							debugger.Show(child.Value);

					foreach (DebugVariable one in debugger.Captured(k))
						debugger.Show(one.Value);
				}
			}

			return step;
		};

		if (how != "on")
			debugger.Pause();

		if (Environment.GetEnvironmentVariable("JS_STOPS") != null)
			AppDomain.CurrentDomain.ProcessExit += (s, e) => Console.Error.WriteLine(stops + " stops");
	}

	// JS_JSX: where the elements of .jsx and .tsx files come from, "preact", or the function that they call, "=h =Fragment". Else it is react/jsx-runtime.
	public static void InstallJsx(Runtime runtime, string form)
	{
		string[] names = form.Split(' ');
		JsLibrary library = form[0] == '=' ? JsJsx.Classic(names[0].Substring(1), names[1].Substring(1)) : JsJsx.From(form);
		library.Install(runtime);
		ThroughBytecode.Jsx = form;
		ThroughBytecode.InstallJsx = library.Install;
	}

	static double Since(ref long from)
	{
		long now = Stopwatch.GetTimestamp();
		double ms = (now - from) * 1e3 / Stopwatch.Frequency;
		from = now;
		return ms;
	}

	sealed class Finally : IDisposable
	{
		readonly Action m_What;
		public Finally(Action what) { m_What = what; }
		public void Dispose() { m_What(); }
	}

	static int Main(string[] args)
	{
		CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
		if (args.Length == 0)
			return 0; // the build script starts what it built

		if (args[0] == "cases") // FILE FIRST: Tests/typescript-cases
			return Cases.Run(args[1], int.Parse(args[2]));

		if (args[0] == "damage") // COUNT SEED FILE...
			return Damage.Run(int.Parse(args[1]), int.Parse(args[2]), args.AsSpan(3).ToArray());

		if (args[0] == "exposed") // COUNT SEED FILE...
			return Exposed.Run(int.Parse(args[1]), int.Parse(args[2]), args.AsSpan(3).ToArray());

		if (args[0] == "hostile")
			return Hostile.Run();

		if (args[0] == "hidden") // ROUNDS SEED
			return Damage.Hidden(int.Parse(args[1]), int.Parse(args[2]));

		if (args[0] == "save") // FILE OUT: as JS_BYTECODE says
		{
			File.WriteAllBytes(args[2], ThroughBytecode.Compile(File.ReadAllText(args[1]), args[1].EndsWith("ts"), Path.GetFileName(args[1]), args[1].EndsWith(".mjs") || args[1].EndsWith(".mts")));
			return 0;
		}

		if (args[0] == "run-file") // FILE: a script that `save` wrote, maybe by an engine with other parts
		{
			using var engine = new Engine(new EngineOptions { Console = (level, text) => Console.WriteLine(text), Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers } });

			try { Console.WriteLine(engine.Load(File.ReadAllBytes(args[1])).Run()); }
			catch (JsException e) { Console.WriteLine(e.ErrorText); }

			return 0;
		}

		if (args[0] == "loads") // FILE BYTECODE ROUNDS: what a script costs until it is ready and until its top has run, from its text and from a file, each time in a new engine. And WAY: none, text, text-run, file, file-run, file-all, first-start or next-start alone
			return args.Length > 4 ? ThroughBytecode.Do(args[1], args[2], int.Parse(args[3]), args[4]) : ThroughBytecode.Times(args[1], args[2], int.Parse(args[3]));

		if (args[0] == "instructions") // what Tests/bytecode.sh compares with bytecode-version.txt
		{
			Console.WriteLine("version " + Bytecode.Version + "\n" + string.Join(" ", Enum.GetNames(typeof(Op))) + "\n" + string.Join(" ", Bytecode.Forms) + "\n" + string.Join(" ", Runtime.MathNames));
			return 0;
		}
#if !UNITY_5_3_OR_NEWER || DEVELOPMENT_BUILD
		if (args[0] == "late") // before run and the others: every function that can be is compiled at its first call
		{
			JsEngine.Parsing.ParserOptions.ShortestLateText = JsEngine.Parsing.ParserOptions.ShortestLate = 0;
			args = args.Skip(1).ToArray();
		}
#endif

		long began = Stopwatch.GetTimestamp();
		var runtime = new Runtime();
		ThroughBytecode.Use(runtime);
		Library.Buffers.Install(runtime);
		Library.BigInts.Install(runtime);
		InstallJsx(runtime, Environment.GetEnvironmentVariable("JS_JSX") ?? "react");
		runtime.SetupAbort();

		if (Environment.GetEnvironmentVariable("JS_MATH") == "same")
			JsDeterministicMath.Library.Install(runtime);
		string debug = Environment.GetEnvironmentVariable("JS_DEBUG");

		if (debug != null)
			Watch(runtime, debug);

		runtime.Define("print", (r, at, n, to) =>
		{
			Console.WriteLine(n > 0 ? r.TextOf(r.Stack[at + 1]) : "");
			r.Stack[to].SetEmpty(Tag.Undefined);
			return true;
		});

		// The time zone of the tests, such as "180 GMT+03:00".
		string zone = Environment.GetEnvironmentVariable("JS_ZONE");

		if (zone != null)
		{
			runtime.TimeZoneMinutes = int.Parse(zone.Split(' ')[0]);
			runtime.TimeZoneName = zone.Substring(zone.IndexOf(' ') + 1);
		}

		runtime.Console = (level, text) => Console.WriteLine(text);
		string port = Environment.GetEnvironmentVariable("JS_DEBUG_PORT");

		// "0": a free one. The script waits for an editor. JS_LEAVE: nobody disposes it.
		JsEngine.Debugging.DebugServer server = port == null ? null : new JsEngine.Debugging.DebugServer(runtime, int.Parse(port)) { Log = text => Console.Error.WriteLine("debug server: " + text) };

		using IDisposable disposed = Environment.GetEnvironmentVariable("JS_LEAVE") == null ? server : null;

		if (server != null)
		{
			runtime.Console = (level, text) => { Console.WriteLine(text); server.Print(text); };
			Console.Error.WriteLine("port " + server.Port);

			// For debugger-fuzz.py, whose script runs until a file is there.
			string end = Environment.GetEnvironmentVariable("JS_END");
			runtime.Define("stopped", (r, at, n, to) => { r.Stack[to].SetBoolean(File.Exists(end)); return true; });

			if (!server.WaitForClient(120000))
				return 3;
		}

		if (args[0] == "typecheck-play")
			return JsEngine.TypeCheck.Trial.Play(args);

		if (args[0] == "program") // LIST: ../../JavaScriptBenchmarks
			return Programs.Run(runtime, args[1]);

		if (args[0] == "pauses")
			return Pauses.Run(runtime, args);

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD // as in the engine
		if (args[0] == "reload")
			return Reloads.Run(args[1]);
#endif

		if (args[0] == "typecheck")
			return JsEngine.TypeCheck.Trial.Run(args);

		if (args[0] == "packages")
			return Packages.Run(runtime, args);

		if (args[0] == "resolve")
			return Packages.Resolve(args[1]);

		if (args[0] == "tsc")
			return CheckTypes.Run(runtime, args);

		// JS_HEAP=1: with a note of where each object is made (../Heap.md), so that all tests run with it too. JS_HEAP=2: and a count at the end. JS_HEAP=FILE.heapsnapshot: that file.
		string heap = Environment.GetEnvironmentVariable("JS_HEAP");

		if (heap != null)
			runtime.HeapRecorder = new HeapPlaces(runtime);

		using var counted = new Finally(() =>
		{
			if (heap == "2")
				Console.Error.WriteLine(new JsHeap(new Runtime.Heap(runtime, null).Lines(), false));

			if (heap != null && heap.EndsWith(".heapsnapshot"))
				using (var to = new StreamWriter(heap))
					new Runtime.Heap(runtime, null).Write(to);
		});

		// JS_PROFILE=FILE: where the time of the script went, as a .cpuprofile, and as a table on the console. JS_PROFILE_COUNT: without a thread.
		string profile = Environment.GetEnvironmentVariable("JS_PROFILE");
		Runtime.Profiler profiler = profile != null ? new Runtime.Profiler(runtime, Environment.GetEnvironmentVariable("JS_PROFILE_COUNT") == null) : null;
		using var written = new Finally(() =>
		{
			if (profiler == null)
				return;

			profiler.Stop();
			File.WriteAllText(profile, profiler.CpuProfile(args.Length > 1 ? Path.GetDirectoryName(Path.GetFullPath(args[1])) : null));

			if (profile != "/dev/null")
				Console.Error.WriteLine(profiler.Table(100));
		});

		if (profile != null && profile != "/dev/null") // for profiler.py; hostile.py calls everything there is, also with Infinity
			runtime.Define("spin", (r, at, n, to) => // ms in C#
			{
				for (long end = Stopwatch.GetTimestamp() + (long)(r.Stack[at + 1].Number * Stopwatch.Frequency / 1000); Stopwatch.GetTimestamp() < end;) { }
	
				r.Stack[to].SetEmpty(Tag.Undefined);
				return true;
			});

		runtime.Define("performanceNow", (r, at, n, to) => { r.Stack[to].SetNumber(Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency); return true; });

		if (args[0] == "run")
		{
			try
			{
				if (args.Length > 2)
					runtime.TimeLimitMs = int.Parse(args[2]);

				if (args.Length > 3)
					runtime.MemoryLimit = long.Parse(args[3]);

				// A script can give its value later: a function `later` that is asked after the jobs.
				runtime.UnhandledRejection = v => Console.WriteLine("unhandled: " + runtime.TextOf(v));
				runtime.ModuleLoader = (specifier, referrer) =>
				{
					string path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(referrer.Length > 0 ? referrer : args[1])), specifier));
					return ThroughBytecode.Module(File.Exists(path) ? new ModuleSource { Name = path, Text = File.ReadAllText(path), IsTypeScript = JsEngine.Engine.IsTypeScript(path) } : null);
				};

				if (args[1].EndsWith(".mjs") || args[1].EndsWith(".mts") || args[1].EndsWith("sx"))
				{
					JsObject module = runtime.ImportModule(Path.GetFullPath(args[1]));
					runtime.RunJobs();
					Value value;

					if (runtime.StateOf(module, out value) == PromiseState.Pending)
						Console.WriteLine("it still waits");

					return 0;
				}

				Value result = ThroughBytecode.Evaluate(runtime, File.ReadAllText(args[1]), JsEngine.Engine.IsTypeScript(args[1]), Path.GetFileName(args[1]));
				runtime.RunJobs();
				Console.WriteLine(runtime.TextOf(result.IsFunction ? runtime.CallFunction((JsFunction)result.Object, Value.Undefined) : result));
				return 0;
			}
			catch (JsError e)
			{
				Console.WriteLine(e.Message);
				return 1;
			}
		}

		if (args[0] == "game") // FOLDER ENTRY: a game of several modules. The names in errors are those of the files in the folder.
		{
			var texts = new Dictionary<string, string>();

			foreach (string path in Directory.GetFiles(args[1], "*.*", SearchOption.AllDirectories))
				texts[Path.GetRelativePath(args[1], path).Replace('\\', '/')] = File.ReadAllText(path);

			var files = new GameFiles(texts);
			runtime.ModuleLoader = (specifier, referrer) => ThroughBytecode.Module(files.Load(specifier, referrer));
			runtime.UnhandledRejection = v => Console.WriteLine(runtime.ErrorFor(v).Message);
			JsObject main = runtime.ImportModule(args[2]);
			runtime.RunJobs();
			Value value;

			if (runtime.StateOf(main, out value) == PromiseState.Pending)
				Console.WriteLine("it still waits");

			return 0;
		}

		if (args[0] == "error") // what C# gets for the error of a script
		{
			try { ThroughBytecode.Evaluate(runtime, File.ReadAllText(args[1]), JsEngine.Engine.IsTypeScript(args[1]), Path.GetFileName(args[1])); }
			catch (JsError e)
			{
				// Without the lines of the engine; .NET and IL2CPP indent them differently.
				int engine = e.StackTrace.IndexOf("at JsEngine");
				string trace = engine < 0 ? e.StackTrace : e.StackTrace.Substring(0, e.StackTrace.LastIndexOf('\n', engine) + 1);
				Console.WriteLine(e.Message + "\n" + e.Name + "|" + e.Text + "|" + e.File + "|" + e.Line + "|" + e.Column + "\n" + e.ScriptStack + "\n--- Unity\n" + trace + JsError.WithLinks(e.ScriptStack));
			}

			return 0;
		}

		if (args[0] == "parse") // the files that a file lists, each with "ok" or the error: Tests/typescript.cjs
		{
			foreach (string path in File.ReadAllLines(args[1]))
			{
				string answer;

				try
				{
					JsEngine.Parsing.ParseError error;
					JsEngine.Parsing.Parser.Parse(File.ReadAllText(path), new JsEngine.Parsing.ParserOptions { TypeScript = true, Module = true }, out error);
					answer = error == null ? "ok" : error.ToString();
				}
				catch (Exception e)
				{
					answer = "crash: " + e.Message;
				}

				Console.WriteLine(path + "\t" + answer);
			}

			return 0;
		}

		if (args[0] == "log") // what console.log of each value of an object costs, with a host that does nothing with the text: the first time, the best of 20, and garbage
		{
			var values = (JsObject)ThroughBytecode.Evaluate(runtime, File.ReadAllText(args[1])).Object;
			var log = (JsFunction)ThroughBytecode.Evaluate(runtime, "(function (v) { console.log(v); })").Object;

			for (int k = 0; k < values.Shape.Count; k++)
			{
				int characters = 0;
				double first = 0, best = double.MaxValue;
				long bytes = 0;
				runtime.Console = (level, text) => characters = text.Length;

				for (int r = 0; r < 21; r++)
				{
					bytes = GC.GetAllocatedBytesForCurrentThread();
					long start = Stopwatch.GetTimestamp();
					runtime.CallFunction(log, Value.Undefined, values.Slot(k));
					double t = (Stopwatch.GetTimestamp() - start) * 1e3 / Stopwatch.Frequency;
					bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
					first = r == 0 ? t : first;
					best = r == 0 ? best : Math.Min(best, t);
				}

				Console.WriteLine(values.Shape.KeyOf(k).Text.PadRight(16) + first.ToString("F3").PadLeft(9) + best.ToString("F3").PadLeft(9) + " ms" + (bytes / 1024).ToString().PadLeft(8) + " KB" + characters.ToString().PadLeft(8) + " characters");
			}

			var many = (JsFunction)ThroughBytecode.Evaluate(runtime, "(function (v) { const n = 1000; for (let k = 0; k < n; k++) { console.log('enemy', k, v); console.debug('%s has %d', 'x', k); console.error(v); console.count(); console.assert(false, v); console.table(v); console.group('g'); console.groupEnd(); console.dir(v); console.trace(v); console.time('t'); console.timeEnd('t'); } })").Object;
			runtime.Console = null;
			runtime.CallFunction(many, Value.Undefined, values.Slot(0));
			long before = GC.GetAllocatedBytesForCurrentThread();
			runtime.CallFunction(many, Value.Undefined, values.Slot(0));
			Console.WriteLine("switched off: " + (GC.GetAllocatedBytesForCurrentThread() - before) + " bytes for 12,000 calls");
			return 0;
		}

		if (args[0] == "places") // how many instructions a file has, and the bytes for their places
		{
			int instructions = 0, bytes = 0;
			Count(Compiler.CompileScript(runtime, File.ReadAllText(args[1]), JsEngine.Engine.IsTypeScript(args[1]), true).Code, ref instructions, ref bytes);
			Console.WriteLine(instructions + " instructions, " + bytes + " bytes for their places");
			return 0;
		}

		if (args[0] == "start") // what a game waits for: the engine, its script, and the first and the second step of each program in it, in ms
		{
			double made = Since(ref began);
			string text = File.ReadAllText(args[1]);
			began = Stopwatch.GetTimestamp();
			Value programs = ThroughBytecode.Evaluate(runtime, text);
			double loaded = Since(ref began);
			var each = (JsObject)programs.Object;
			double[] steps = new double[2];

			for (int r = 0; r < 2; r++)
			{
				for (int g = 0; g < each.Shape.Count; g++)
				{
					Value one = Value.Of(1);
					runtime.CallFunction((JsFunction)each.Slot(g).Object, Value.Undefined, one);
				}

				steps[r] = Since(ref began);
			}

			Console.WriteLine("engine " + made.ToString("F2") + ", script " + loaded.ToString("F2") + ", first step of all " + steps[0].ToString("F2") + ", second " + steps[1].ToString("F2"));
			return 0;
		}

		if (args[0] == "load") // the parser alone, and with the compiler: the first time and the best of many, in ms
		{
			string source = File.ReadAllText(args[1]);
			double firstParse = 0, parse = double.MaxValue, first = 0, best = double.MaxValue;

			for (int r = 0; r < (args.Length > 2 ? int.Parse(args[2]) : 200); r++)
			{
				long start = Stopwatch.GetTimestamp();
				JsEngine.Parsing.ParseError error;
				JsEngine.Parsing.Parser.Parse(source, new JsEngine.Parsing.ParserOptions(), out error);
				double t = (Stopwatch.GetTimestamp() - start) * 1e3 / Stopwatch.Frequency;
				start = Stopwatch.GetTimestamp();
				Compiler.CompileScript(runtime, source, false, true);
				double all = (Stopwatch.GetTimestamp() - start) * 1e3 / Stopwatch.Frequency;
				if (r == 0) { firstParse = t; first = all; }
				parse = Math.Min(parse, t);
				best = Math.Min(best, all);
			}

			Console.WriteLine("parse " + parse.ToString("F3") + " (first " + firstParse.ToString("F1") + "), with the compiler " + best.ToString("F3") + " (first " + first.ToString("F1") + ")");
			return 0;
		}

		if (args[0] == "open") // a file in an engine of its own, again and again: to its first line, and from there to its last one; the first time and the middle of the others, in ms
		{
			string source = File.ReadAllText(args[1]);
			int rounds = args.Length > 2 ? int.Parse(args[2]) : 21;
			double[] opened = new double[rounds], ran = new double[rounds];

			for (int r = 0; r < rounds; r++)
			{
				var one = new Runtime();
				began = Stopwatch.GetTimestamp();
				JsFunction script = Compiler.CompileScript(one, source, args[1].EndsWith(".ts"), false);
				opened[r] = Since(ref began);

				try
				{
					one.CallFunction(script, Value.Of(one.Global));
				}
				catch (JsError e)
				{
					if (r == 0)
						Console.WriteLine(e.Text);
				}

				ran[r] = Since(ref began);
			}

			double firstOpened = opened[0], firstRan = ran[0];
			Array.Sort(opened, 1, rounds - 1);
			Array.Sort(ran, 1, rounds - 1);
			Console.WriteLine("open " + opened[1 + (rounds - 1) / 2].ToString("F3") + " (first " + firstOpened.ToString("F1") + "), run " + ran[1 + (rounds - 1) / 2].ToString("F3") + " (first " + firstRan.ToString("F1") + ")");
			return 0;
		}

		bool check = args[0] == "check";
		int repetitions = check ? 1 : int.Parse(args[2]);
		double scale = check ? 0.05 : double.Parse(args[3], CultureInfo.InvariantCulture);
		var games = (JsObject)ThroughBytecode.Evaluate(runtime, File.ReadAllText(args[1])).Object;

		for (int g = 0; g < games.Shape.Count; g++)
		{
			string name = games.Shape.KeyOf(g).Text;
			var f = (JsFunction)games.Slot(g).Object;
			JsObject properties = runtime.PropertiesOf(f);
			Name steps = runtime.NameOf("steps", true);
			double n = Math.Max(1, Math.Floor(properties.Slot(properties.Shape.Find(steps)).Number * scale));
			Value result = runtime.CallFunction(f, Value.Undefined, Value.Of(n));

			if (check)
			{
				Console.WriteLine(name + "\t" + (result.IsUndefined ? "nil" : result.Number.ToString("G10")));
				continue;
			}

			var times = new double[repetitions];
			for (int r = 0; r < repetitions; r++)
			{
				long start = Stopwatch.GetTimestamp();
				runtime.CallFunction(f, Value.Undefined, Value.Of(n));
				times[r] = (Stopwatch.GetTimestamp() - start) * 1e9 / Stopwatch.Frequency / n;
			}
			Array.Sort(times);
			string garbage = "";

			if (Environment.GetEnvironmentVariable("BYTES") == "1") // not on IL2CPP, which cannot say it
			{
				long before = GC.GetAllocatedBytesForCurrentThread();
				runtime.CallFunction(f, Value.Undefined, Value.Of(n));
				garbage = "\t" + ((GC.GetAllocatedBytesForCurrentThread() - before) / n).ToString("F0");
			}

			Console.WriteLine(name + "\t" + times[0].ToString("F1") + "\t" + times[repetitions / 2].ToString("F1") + garbage);
		}
		return 0;
	}
}
