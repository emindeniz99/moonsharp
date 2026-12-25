using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

// gamestart <folder of inputs.py> <step> [variant]: one part of a game's start. A line with the time of the first run in
// this process, what it allocated and what it left on the heap, and the same for later runs where a step can run again.
static partial class GameStart
{
	static string s_Dir;
	static object s_Keep;

#if ENABLE_IL2CPP
	[System.Runtime.InteropServices.DllImport("__Internal")] static extern void il2cpp_gc_disable();
	[System.Runtime.InteropServices.DllImport("__Internal")] static extern void il2cpp_gc_enable();
	[System.Runtime.InteropServices.DllImport("__Internal")] static extern long il2cpp_gc_get_heap_size();
	static bool s_CountBytes;
#endif

	static long Allocated()
	{
#if NET8_0_OR_GREATER
		return GC.GetAllocatedBytesForCurrentThread();
#elif ENABLE_IL2CPP
		// Without the collector the heap grows by what is allocated.
		return s_CountBytes ? GC.GetTotalMemory(false) : 0;
#else
		return 0;
#endif
	}

	// What the collector holds from the system. IL2CPP gives a block back that was free for several collections.
	static long HeapSize()
	{
#if ENABLE_IL2CPP
		return il2cpp_gc_get_heap_size();
#else
		return 0;
#endif
	}

	// IL2CPP's collector takes what an old stack frame left behind for a reference: write over it first.
	[MethodImpl(MethodImplOptions.NoInlining)]
	static long Heap()
	{
		Overwrite(500);
		GC.GetTotalMemory(true);
		return GC.GetTotalMemory(true);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static decimal Overwrite(int depth)
	{
		decimal a = depth, b = a * 2, c = b * 3, d = c * 5;
		return depth == 0 ? 0 : Overwrite(depth - 1) + a + b + c + d;
	}

	static void Measure(string name, int repeat, Func<object> run)
	{
		s_Keep = null;
		long heap = Heap(), size = HeapSize();
#if ENABLE_IL2CPP
		if (s_CountBytes) il2cpp_gc_disable();
#endif
		long allocated = Allocated(), start = Stopwatch.GetTimestamp();
		s_Keep = run();
		long end = Stopwatch.GetTimestamp();
		allocated = Allocated() - allocated;
#if ENABLE_IL2CPP
		if (s_CountBytes) il2cpp_gc_enable();
#endif
		long kept = Heap() - heap;
		size = HeapSize() - size;
		var later = new List<double>();
		long laterAllocated = 0;

		for (int i = 0; i < repeat; i++)
		{
			long a = Allocated(), t = Stopwatch.GetTimestamp();
			object result = run();
			later.Add((Stopwatch.GetTimestamp() - t) * 1e6 / Stopwatch.Frequency);
			laterAllocated = Allocated() - a;
			GC.KeepAlive(result);
		}

		later.Sort();
		Console.WriteLine("{0}\t{1:F0}\t{2:F1}\t{3:F1}\t{4}\t{5:F1}\t{6:F1}", name, (end - start) * 1e6 / Stopwatch.Frequency, allocated / 1024.0, kept / 1024.0,
			later.Count > 0 ? later[later.Count / 2].ToString("F1") : "-", laterAllocated / 1024.0, size / 1024.0);
	}

	static string Use(string space)
	{
		// One property, one method and an overload of each type.
		return "local n = 0 for i = 1, #types do local o = types[i].Create(i) o.X = i o:Move(1, 2) n = n + o:Damage(3) + o.Hp end return n";
	}

	static void Register(string mode, Type[] types)
	{
		if (mode == "generated")
			MoonSharp.Generated.GeneratedUserData.RegisterAll();
		else
			foreach (Type t in types)
				UserData.RegisterType(t, (InteropAccessMode)Enum.Parse(typeof(InteropAccessMode), mode));
	}

	static Func<Script, DynValue> Load(string variant)
	{
		string text = File.ReadAllText(s_Dir + "/game.lua");

		if (variant == "source")
			return script => script.LoadString(text, null, "game.lua");

		byte[] dump = File.ReadAllBytes(s_Dir + (variant == "stripped" ? "/game-stripped.luac" : "/game.luac"));

		if (variant == "base64")
		{
			string base64 = "MoonSharp_dump_b64::" + Convert.ToBase64String(dump);
			return script => script.LoadString(base64, null, "game.lua");
		}

		return script => script.LoadStream(new MemoryStream(dump), null, "game.lua");
	}

	// The text as chunks of about 20 KB, as a game that has a file for each of its parts.
	static string[] Parts(string text)
	{
		var parts = new List<string>();
		int start = text.IndexOf("\nmodules.", StringComparison.Ordinal) + 1;

		while (start > 0)
		{
			int end = text.IndexOf("\nmodules.", Math.Min(start + 20000, text.Length), StringComparison.Ordinal) + 1;
			parts.Add("local modules, log = ...\n" + (end > 0 ? text.Substring(start, end - start) : text.Substring(start, text.LastIndexOf("return modules", StringComparison.Ordinal) - start)));
			start = end;
		}

		return parts.ToArray();
	}

	// One part after the other, as one in each frame: the longest, and all.
	static void LoadParts(string variant)
	{
		string[] texts = Parts(File.ReadAllText(s_Dir + "/game.lua"));
		var dumps = new List<byte[]>();
		for (int i = 0; i < texts.Length; i++) dumps.Add(File.ReadAllBytes(s_Dir + "/part" + i + ".luac"));
		Script s = new Script(CoreModules.Preset_SoftSandbox);
		double all = 0, longest = 0;

		for (int i = 0; i < texts.Length; i++)
		{
			long start = Stopwatch.GetTimestamp();
			DynValue chunk = variant == "source" ? s.LoadString(texts[i], null, "part") : s.LoadStream(new MemoryStream(dumps[i]), null, "part");
			double time = (Stopwatch.GetTimestamp() - start) * 1e6 / Stopwatch.Frequency;
			all += time;
			longest = Math.Max(longest, time);
			GC.KeepAlive(chunk);
		}

		Console.WriteLine("{0} parts, longest and all, {1}\t{2:F0}\t{3:F0}", texts.Length, variant, longest, all);
	}

	// Another thread loads while this one only looks at the clock: how long it stood still at most, and how long the load took.
	static void LoadOnAThread(string variant)
	{
		var load = Load(variant);
		Script s = new Script(CoreModules.Preset_SoftSandbox);
		DynValue chunk = null;
		bool done = false;
		var thread = new System.Threading.Thread(() => { chunk = load(s); System.Threading.Volatile.Write(ref done, true); });
		long start = Stopwatch.GetTimestamp(), last = start, longest = 0;
		thread.Start();
		while (!System.Threading.Volatile.Read(ref done))
		{
			long now = Stopwatch.GetTimestamp();
			longest = Math.Max(longest, now - last);
			last = now;
		}
		thread.Join();
		double all = (Stopwatch.GetTimestamp() - start) * 1e6 / Stopwatch.Frequency;
		bool works = s.Call(chunk).Type == DataType.Table;
		Console.WriteLine("on a thread, longest pause of the other and all, {0}{1}\t{2:F0}\t{3:F0}", variant, works ? "" : ", WRONG", longest * 1e6 / Stopwatch.Frequency, all);
	}

	// The files as text, through a ScriptCache in a folder, or without one for "none": the load of all, and what the cache writes later.
	static void LoadCached(string folder, string[] args, int first)
	{
		var texts = new List<string>();
		for (int i = first; i < args.Length; i++) texts.Add(File.ReadAllText(args[i]));
		Script s = new Script(CoreModules.Preset_SoftSandbox);
		s.DoString("return 1");
		long start = Stopwatch.GetTimestamp();
		ScriptCache cache = folder != "none" ? new ScriptCache(folder, "1") : null;
		s.Options.ScriptCache = cache;
		foreach (string text in texts) s.LoadString(text);
		long loaded = Stopwatch.GetTimestamp();
		if (cache != null) cache.Save();
		long saved = Stopwatch.GetTimestamp();
		Console.WriteLine("{0} files, {1} from the cache: load and save\t{2:F0}\t{3:F0}", texts.Count, cache != null ? cache.Hits : 0,
			(loaded - start) * 1e6 / Stopwatch.Frequency, (saved - loaded) * 1e6 / Stopwatch.Frequency);
	}

	static int Main(string[] args)
	{
		Script.DefaultOptions.BinaryChunks = BinaryChunks.Allowed; // these programs load what string.dump and Script.Dump give
		s_Dir = args[0];
#if ENABLE_IL2CPP
		s_CountBytes = args.Length > 3;
#endif
		string step = args[1], variant = args.Length > 2 ? args[2] : "";
		string name = (step + " " + variant).Trim();
		Console.Out.Flush();

		if (step == "cache")
			LoadCached(variant, args, 3);
		else if (step == "nothing")
			Measure(name, 5, () => new object());
		else if (step == "script")
		{
			var preset = (CoreModules)Enum.Parse(typeof(CoreModules), variant);
			Measure(name, 50, () => new Script(preset));
		}
		else if (step == "dump")
		{
			Script s = new Script(CoreModules.Preset_SoftSandbox);
			DynValue f = s.LoadString(File.ReadAllText(s_Dir + "/game.lua"), null, "game.lua");
			using (var file = File.Create(s_Dir + "/game.luac")) s.Dump(f, file);
			using (var file = File.Create(s_Dir + "/game-stripped.luac")) s.Dump(f, file, false);
			string[] parts = Parts(File.ReadAllText(s_Dir + "/game.lua"));
			for (int i = 0; i < parts.Length; i++)
				using (var file = File.Create(s_Dir + "/part" + i + ".luac")) s.Dump(s.LoadString(parts[i], null, "part" + i), file);
		}
		else if (step == "parts")
			LoadParts(variant);
		else if (step == "thread")
			LoadOnAThread(variant);
#if NET8_0_OR_GREATER
		else if (step == "census")
			Census(variant);
		else if (step == "garbage")
			Garbage(variant);
#endif
		else
		{
			// What a game has done before.
			Script s = new Script(CoreModules.Preset_SoftSandbox);

			if (step == "types")
			{
				Type[] types = variant == "generated" ? Marked.All.Types : Plain.All.Types;
				Measure("register " + variant, 0, () => { Register(variant, types); return null; });
				Table list = new Table(s);
				Measure("statics " + variant, 0, () => { foreach (Type t in types) list.Append(UserData.CreateStatic(t)); return null; });
				s.Globals["types"] = list;
				DynValue use = s.LoadString(Use(variant));
				Measure("first use " + variant, 5, () => s.Call(use));
			}
			else if (step == "load")
			{
				Func<Script, DynValue> load = Load(variant);
				DynValue chunk = null;
				long heap = Heap(), size = HeapSize();
				Measure(name, 0, () => chunk = load(new Script(CoreModules.Preset_SoftSandbox)));
				for (int i = 0; i < 10; i++) Heap();
				Console.WriteLine("{0}, 10 collections later\t0\t0\t{1:F1}\t-\t0\t{2:F1}", name, (Heap() - heap) / 1024.0, (HeapSize() - size) / 1024.0);
				var first = chunk;
				Measure(name + " again, first kept", 5, () => chunk = load(new Script(CoreModules.Preset_SoftSandbox)));
				GC.KeepAlive(first);
				chunk = load(s);
				Measure("run after load " + variant, 5, () => s.Call(chunk));
			}
			else
				return 64;
		}

		return 0;
	}
}
