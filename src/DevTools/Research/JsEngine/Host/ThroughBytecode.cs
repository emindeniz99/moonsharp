using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using JsEngine;

// JS_BYTECODE=source, places or code: each script and module is compiled in an engine of its own, saved, and loaded from the bytes. What is loaded is saved once more, and must give the same bytes.
// For the tests: check.sh with it says that a script from a file does what the text does.
static class ThroughBytecode
{
	static readonly string s_Parts = Environment.GetEnvironmentVariable("JS_BYTECODE");

	public static bool IsOn { get { return !string.IsNullOrEmpty(s_Parts); } }

	static JsBytecode Parts { get { return s_Parts == "code" ? JsBytecode.Code : s_Parts == "places" ? JsBytecode.Places : JsBytecode.Source; } }

	static Runtime NewRuntime()
	{
		var r = new Runtime();
		Library.Buffers.Install(r);
		Library.BigInts.Install(r);
		return r;
	}

	static readonly Dictionary<string, byte[]> s_Known = new Dictionary<string, byte[]>(); // test262 has the same few texts before each test

	// Null: a mistake in the syntax, which the text itself is to say.
	public static byte[] Compile(string text, bool typeScript, string name, bool isModule)
	{
		string key = name + (isModule ? " module\n" : "\n") + text;
		byte[] bytes;

		if (!s_Known.TryGetValue(key, out bytes) && s_Known.Count < 200)
			s_Known[key] = bytes = CompileNew(text, typeScript, name, isModule);

		return bytes ?? CompileNew(text, typeScript, name, isModule);
	}

	static byte[] CompileNew(string text, bool typeScript, string name, bool isModule)
	{
		var engine = new Engine(NewRuntime());
		byte[] first, second;

		try
		{
			first = Save(isModule ? engine.CompileModule(text, name) : engine.Compile(text, name));
		}
		catch (JsException)
		{
			return null;
		}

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
				BytecodeFile.ReadAll(f.Code);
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
		bool isText = way == "text" || way == "text-run", runs = way == "text-run" || way == "file-run", isTypeScript = file.EndsWith("ts"); // il2cpp takes a millisecond for its first look at a culture

		for (int r = 0; r < rounds; r++)
		{
			Runtime runtime = ForTimes();
			string source, name;
			bool ts;
			long start = Stopwatch.GetTimestamp();

			if (way == "none")
				continue;

			JsFunction f = isText ? Compiler.CompileScript(runtime, text, isTypeScript, false, "file.js") : runtime.LoadBytecode(bytes, null, null, out source, out ts, out name);

			if (way == "file-all")
				BytecodeFile.ReadAll(f.Code);
			else if (runs)
				runtime.CallFunction(f, Value.Of(runtime.Global));

			ms += Ms(start);
		}

		Console.WriteLine(ms.ToString("F3"));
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
		byte[] bytes = IsOn && source != null && (source.Name.EndsWith("js") || source.Name.EndsWith("ts")) ? Compile(source.Text, source.IsTypeScript, source.Name, true) : null;
		return bytes == null ? source : new ModuleSource { Name = source.Name, Bytes = bytes, Loader = Engine.BytecodeLoader };
	}
}
