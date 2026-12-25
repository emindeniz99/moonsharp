using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using JsEngine;
using JsEngine.Parsing;

// JS_BYTECODE=source, places or code: each script and module is compiled in an engine of its own, saved, and loaded from the bytes. What is loaded is saved once more, and must give the same bytes.
// JS_BYTECODE=cache: the text goes to an engine that finds what another one has kept (JsCache), and must do everything as a text does.
// For the tests: check.sh with it says that a script from a file does what the text does.
static class ThroughBytecode
{
	static readonly string s_Parts = Environment.GetEnvironmentVariable("JS_BYTECODE");

	static readonly Dictionary<string, byte[]> s_Files = new Dictionary<string, byte[]>();
	static readonly JsCache s_Cache = s_Parts != "cache" ? null : new JsCache("the tests", name => s_Files.TryGetValue(name, out byte[] bytes) ? bytes : null, (name, bytes) => s_Files[name] = bytes);

	public static JsCache Cache { get { return s_Cache; } }
	public static bool IsOn { get { return !string.IsNullOrEmpty(s_Parts) && s_Cache == null; } }

	public static void Use(Runtime runtime)
	{
		CodeCache.Shortest = s_Cache != null ? 0 : CodeCache.Shortest;
		runtime.Cache = s_Cache?.Code;
	}

	// As the first start of a game does it. False: the text has a mistake.
	static bool Keep(string text, bool typeScript, string name, bool isModule)
	{
		Runtime first = NewRuntime();
		Use(first);

		try { first.CodeOf(text, typeScript, name, isModule ? new Module { Name = name } : null); }
		catch (JsError) { return false; }

		s_Cache.Write();

		if (s_Cache.LastError != null)
			throw s_Cache.LastError;

		return true;
	}

	static JsBytecode Parts { get { return s_Parts == "code" ? JsBytecode.Code : s_Parts == "places" ? JsBytecode.Places : JsBytecode.Source; } }

	public static string Jsx = ""; // as App.InstallJsx got it last
	public static Action<Runtime> InstallJsx;

	static Runtime NewRuntime()
	{
		var r = new Runtime();
		Library.Buffers.Install(r);
		Library.BigInts.Install(r);
		InstallJsx?.Invoke(r);
		return r;
	}

	static readonly Dictionary<string, byte[]> s_Known = new Dictionary<string, byte[]>(); // test262 has the same few texts before each test

	// Null: a mistake in the syntax, which the text itself is to say.
	public static byte[] Compile(string text, bool typeScript, string name, bool isModule)
	{
		string key = Jsx + "\n" + name + (isModule ? " module\n" : "\n") + text;
		byte[] bytes;

		if (!s_Known.TryGetValue(key, out bytes) && s_Known.Count < 200)
			s_Known[key] = bytes = CompileNew(text, typeScript, name, isModule);

		return bytes ?? CompileNew(text, typeScript, name, isModule);
	}

	static byte[] CompileNew(string text, bool typeScript, string name, bool isModule)
	{
		var engine = new Engine(NewRuntime());
		engine.Used.WantsAll = s_Parts != "source";
		byte[] first, second;
#if !UNITY_5_3_OR_NEWER || DEVELOPMENT_BUILD
		int late = ParserOptions.ShortestLate, much = ParserOptions.ShortestLateText;
		ParserOptions.ShortestLate = ParserOptions.ShortestLateText = 0; // every function that can be is compiled by Save, or with WantsAll at once
#endif

		try { first = Save(isModule ? engine.CompileModule(text, name) : engine.Compile(text, name)); }
		catch (JsException) { return null; }
#if !UNITY_5_3_OR_NEWER || DEVELOPMENT_BUILD
		finally { (ParserOptions.ShortestLate, ParserOptions.ShortestLateText) = (late, much); }
#endif

		var other = new Engine(NewRuntime());

		if (!isModule)
			second = Save(other.Load(first));
		else
		{
			var m = new Module { Name = name };
			string source, file;
			bool ts;

			if (other.Used.LoadBytecode(first, name, m, out source, out ts, out file) == null && source == null)
				throw other.Used.ErrorFor(other.Used.Error);

			second = source != null ? first : Save(new CompiledScript(other, null, m));
		}

		if (!first.AsSpan().SequenceEqual(second))
		{
			Console.WriteLine("SAVED AGAIN IT IS ANOTHER FILE: " + name + ", " + first.Length + " and " + second.Length + " bytes");
			Environment.Exit(5);
		}

		return first;
	}

	static byte[] Save(CompiledScript script)
	{
		var stream = new MemoryStream();
		script.Save(stream, Parts);
		return stream.ToArray();
	}

	public static Value Evaluate(Runtime runtime, string text, bool typeScript = false, string file = "<anonymous>")
	{
		byte[] bytes = IsOn ? Compile(text, typeScript, file, false) : null;

		if (s_Cache != null && Keep(text, typeScript, file, false))
		{
			int before = s_Cache.Loaded, known = s_Cache.Compiled;
			JsFunction kept = runtime.CodeOf(text, typeScript, file, null);

			if (s_Cache.Loaded == before && s_Cache.Compiled != known)
				Console.WriteLine("NOT FROM THE CACHE: " + file);

			return kept != null ? runtime.CallFunction(kept, Value.Of(runtime.Global)) : throw runtime.ErrorFor(runtime.Error);
		}

		if (bytes == null)
			return runtime.Evaluate(text, typeScript, file);

		string source, name;
		JsFunction f = runtime.LoadBytecode(bytes, null, null, out source, out typeScript, out name);

		if (source != null)
			return runtime.Evaluate(source, typeScript, name);

		if (f == null)
			throw runtime.ErrorFor(runtime.Error);

		return runtime.CallFunction(f, Value.Of(runtime.Global));
	}

	public static int Times(string file, string bytecode, int rounds)
	{
		string text = File.ReadAllText(file);
		byte[] bytes = File.ReadAllBytes(bytecode);
		var first = new double[5];
		var best = new double[5];

		for (int r = 0; r < rounds; r++)
			for (int way = 0; way < 2; way++)
			{
				Runtime runtime = ForTimes();
				string source, name;
				bool ts;
				long start = Stopwatch.GetTimestamp();
				JsFunction f = way == 0 ? Compiler.CompileScript(runtime, text, file.EndsWith("ts"), false, "file.js") : runtime.LoadBytecode(bytes, null, null, out source, out ts, out name);
				double ready = Ms(start);
				runtime.CallFunction(f, Value.Of(runtime.Global));
				Keep(first, best, 2 * way, r, ready);
				Keep(first, best, 2 * way + 1, r, Ms(start));

				if (way == 0)
					continue;

				// All functions, as if each was called.
				f = ForTimes().LoadBytecode(bytes, null, null, out source, out ts, out name);
				start = Stopwatch.GetTimestamp();
				BytecodeFile.ReadAll(runtime, f.Code);
				Keep(first, best, 4, r, ready + Ms(start));
			}

		string[] names = { "text: compiled", "text: compiled and run", "file: loaded", "file: loaded and run", "file: loaded, with all functions" };

		for (int k = 0; k < names.Length; k++)
			Console.WriteLine(names[k].PadRight(34) + best[k].ToString("F3").PadLeft(9) + " ms, the first time " + first[k].ToString("F3").PadLeft(9));

		return 0;
	}

	// In bytes: by this thread, and what the process had at most. The il2cpp of Unity has no code for them.
#if ENABLE_IL2CPP
	public static long Allocated() { return 0; }
	public static long Peak() { return 0; }
#else
	public static long Allocated() { return GC.GetAllocatedBytesForCurrentThread(); }
	public static long Peak() { return Process.GetCurrentProcess().PeakWorkingSet64; }
#endif

	static Runtime ForTimes()
	{
		Runtime runtime = NewRuntime();
		runtime.Define("print", (r, at, n, to) => { r.Stack[to].SetEmpty(Tag.Undefined); return true; });
		return runtime;
	}

	// One of them and nothing else, for the first time in a process and to count instructions: what `way` does more than "none", which only makes the engines.
	public static int Do(string file, string bytecode, int rounds, string way)
	{
		string text = File.ReadAllText(file);
		byte[] bytes = File.ReadAllBytes(bytecode);
		double ms = 0;
		bool isCached = way == "first-start" || way == "next-start"; // with a cache in the folder BYTECODE.cache, which the first one fills
		JsCache cache = isCached ? JsCache.InFolder(bytecode + ".cache", "1") : null;
		bool isText = way == "text" || way == "text-run" || isCached, runs = way == "text-run" || way == "file-run" || isCached, isTypeScript = file.EndsWith("ts"); // il2cpp takes a millisecond for its first look at a culture

		for (int r = 0; r < rounds; r++)
		{
			Runtime runtime = ForTimes();
			string source, name;
			bool ts;
			long start = Stopwatch.GetTimestamp();

			if (way == "none")
				continue;

			runtime.Cache = cache?.Code;
			JsFunction f = isText ? runtime.CodeOf(text, isTypeScript, "file.js", null) : runtime.LoadBytecode(bytes, null, null, out source, out ts, out name);

			if (way == "file-all")
				BytecodeFile.ReadAll(runtime, f.Code);
			else if (runs)
				runtime.CallFunction(f, Value.Of(runtime.Global));

			ms += Ms(start);
		}

		// As a game does it: Tick, on another thread.
		if (way == "first-start")
		{
			string folder = bytecode + ".cache";
			var last = new Runtime { Cache = cache.Code };
			new Engine(last).Tick();

			for (int k = 0; k < 1000 && !(Directory.Exists(folder) && Directory.GetFiles(folder, "*.jsbc").Length > 0); k++)
				System.Threading.Thread.Sleep(10);

			if (cache.LastError != null)
				Console.WriteLine(cache.LastError);
		}

		Console.WriteLine((cache != null ? "loaded " + cache.Loaded + ", compiled " + cache.Compiled + ": " : "") + ms.ToString("F3"));
		return 0;
	}

	static double Ms(long start) { return (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency; }

	static void Keep(double[] first, double[] best, int k, int round, double ms)
	{
		first[k] = round == 0 ? ms : first[k];
		best[k] = round == 0 ? ms : Math.Min(best[k], ms);
	}

	// What a loader gives for a module.
	public static ModuleSource Module(ModuleSource source)
	{
		if (s_Cache != null && source != null && (source.Name.EndsWith("js") || source.Name.EndsWith("ts")))
			Keep(source.Text, source.IsTypeScript, source.Name, true);

		byte[] bytes = IsOn && source != null && (source.Name.EndsWith("js") || source.Name.EndsWith("ts")) ? Compile(source.Text, source.IsTypeScript, source.Name, true) : null;
		return bytes == null ? source : new ModuleSource { Name = source.Name, Bytes = bytes, Loader = Engine.BytecodeLoader };
	}
}
