// loads count <root> <sources.txt> [rounds]      under callgrind: one dump for <rounds> loads of every source
// loads time <root> <sources.txt> [runs]         thread CPU time of one load of every source: best and median, ns per KB
// loads bytes <root> <sources.txt>               bytes allocated by one load of every source, per KB, and the types (.NET only)
// loads kept <root> <sources.txt>                bytes that a script keeps of every source while it holds the functions, per KB
// loads census <root> <sources.txt>              what those bytes are, by part of a chunk (.NET only; Census.cs)
// loads texts <root> <sources.txt> <variants>    one line per source and per damaged form of it: the dump's hash or the error
//                                               (with LOADS_LUA=5.2 in the environment: loaded as Lua 5.2)
// loads reload [loads] [file]                    a script loads one 4.9 KB text, or a file, again and again with load(): bytes
//                                               allocated per load (.NET only) and bytes kept per load
using System;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using MoonSharp.Interpreter;

static class Program
{
	[DllImport("cg")] static extern void cg_zero();
	[DllImport("cg")] static extern void cg_dump(string label);
	[StructLayout(LayoutKind.Sequential)] struct TimeSpec { public long Sec, Nsec; }
	[DllImport("libc")] static extern int clock_gettime(int clock, out TimeSpec ts);

	static double CpuMs()
	{
		clock_gettime(3, out TimeSpec ts); // CLOCK_THREAD_CPUTIME_ID
		return ts.Sec * 1e3 + ts.Nsec / 1e6;
	}

	static List<KeyValuePair<string, string>> Read(string root, string list)
	{
		var sources = new List<KeyValuePair<string, string>>();

		foreach (string raw in File.ReadAllLines(list))
		{
			string line = raw.Trim();
			if (line.Length == 0 || line[0] == '#') continue;
			string dir = Path.Combine(root, Path.GetDirectoryName(line));
			string[] files = Directory.GetFiles(dir, Path.GetFileName(line));
			Array.Sort(files, StringComparer.Ordinal);

			foreach (string file in files)
				sources.Add(new KeyValuePair<string, string>(file.Substring(root.Length).TrimStart('/'), File.ReadAllText(file)));
		}

		return sources;
	}

	static void LoadAll(Script script, List<KeyValuePair<string, string>> sources)
	{
		foreach (var s in sources)
			script.LoadString(s.Value, null, s.Key);
	}

	sealed class Listener : EventListener
	{
		public readonly Dictionary<string, long> Bytes = new Dictionary<string, long>();
		public volatile bool On;

		protected override void OnEventSourceCreated(EventSource source)
		{
			if (source.Name == "Microsoft-Windows-DotNETRuntime")
				EnableEvents(source, EventLevel.Verbose, (EventKeywords)0x1);
		}

		protected override void OnEventWritten(EventWrittenEventArgs e)
		{
			if (!On || e.EventName == null || !e.EventName.StartsWith("GCAllocationTick", StringComparison.Ordinal)) return;
			string type = "?"; long amount = 0;

			for (int i = 0; i < e.PayloadNames.Count; i++)
			{
				if (e.PayloadNames[i] == "TypeName") type = e.Payload[i] as string ?? "?";
				else if (e.PayloadNames[i] == "AllocationAmount64") amount = Convert.ToInt64(e.Payload[i]);
			}

			lock (Bytes) { Bytes.TryGetValue(type, out long v); Bytes[type] = v + amount; }
		}
	}

	static uint Hash(byte[] data)
	{
		uint h = 2166136261;
		foreach (byte b in data) h = (h ^ b) * 16777619;
		return h;
	}

	static string Text(string name, string code)
	{
		var text = new System.Text.StringBuilder();

		foreach (char c in Line(name, code))
		{
			if (c >= 32 && c < 127 && c != '\\') text.Append(c);
			else text.Append("\\u").Append(((int)c).ToString("x4"));
		}

		return text.ToString();
	}

	// The dump of a source (length and hash), or the error as the host sees it.
	static LuauFeatures s_Luau;
	// LOADS_LUA=5.2: the texts are loaded as Lua 5.2, not as the version that a Script has when nobody chose one.
	static readonly bool s_Lua52 = Environment.GetEnvironmentVariable("LOADS_LUA") == "5.2";

	static string Line(string name, string code)
	{
		try
		{
			Script script = s_Lua52 ? new Script(CoreModules.None, LuaVersion.Lua52) : new Script(CoreModules.None);
			script.Options.LuauFeatures = s_Luau;
			DynValue f = script.LoadString(code, null, name);
			using (var stream = new MemoryStream())
			{
				script.Dump(f, stream);
				return "dump " + stream.Length + " " + Hash(stream.ToArray()).ToString("x8");
			}
		}
		catch (InterpreterException e)
		{
			return e.GetType().Name + ": " + e.DecoratedMessage;
		}
		catch (Exception e)
		{
			return "CLR " + e.GetType().Name + ": " + e.Message;
		}
	}

	// What a game does at each hot reload: one Script, the same text loaded again, the function of the last load dropped.
	static int Reload(int loads, string file)
	{
		const string function = "local function f(a, b) local t = { x = a, y = b, 1, 2 } for i = 1, #t do t.x = t.x + t[i] * i end "
			+ "if t.x > 10 and b then return t.x, 'big' else return -t.y end end ";
		var text = new System.Text.StringBuilder();
		if (file != null) text.Append('\n').Append(File.ReadAllText(file));
		else while (text.Length < 4900) text.Append(function);

		Script script = new Script(CoreModules.Preset_Complete);
		script.Globals["text"] = text.ToString();
		// Each load has another first line, so that no cache of texts could answer.
		DynValue loader = script.DoString("local n = 0 return function() n = n + 1 return load('local x' .. n .. ' ' .. text) end");
		for (int i = 0; i < 3; i++) script.Call(loader);
		long kept = GC.GetTotalMemory(true);
#if NET8_0_OR_GREATER
		long before = GC.GetAllocatedBytesForCurrentThread();
#endif
		for (int i = 0; i < loads; i++) script.Call(loader);
#if NET8_0_OR_GREATER
		Console.WriteLine("{0} loads: {1:F0} bytes each", loads, (GC.GetAllocatedBytesForCurrentThread() - before) / (double)loads);
#endif
		Console.WriteLine("kept per load: {0:F0} bytes", (GC.GetTotalMemory(true) - kept) / (double)loads);
		return 0;
	}

	static int Main(string[] args)
	{
		// REGISTER_VM=0 loads without register code, where the build has it (ScriptOptions.RegisterVm).
		if (Environment.GetEnvironmentVariable("REGISTER_VM") == "0")
		{
			var registerVm = typeof(ScriptOptions).GetProperty("RegisterVm");
			if (registerVm != null) registerVm.SetValue(Script.DefaultOptions, false, null);
		}

		if (args[0] == "register")
		{
			// How many functions of the sources got register code, and why the others did not.
			var files = new List<KeyValuePair<string, string>>();
			foreach (string line in File.ReadAllLines(args[2]))
				if (line.Trim().Length > 0 && !line.StartsWith("#"))
					foreach (string f in Directory.GetFiles(Path.Combine(args[1], Path.GetDirectoryName(line.Trim())), Path.GetFileName(line.Trim())))
						files.Add(new KeyValuePair<string, string>(f, File.ReadAllText(f)));
			foreach (var file in files)
				try { new Script(CoreModules.None).LoadString(file.Value, null, file.Key); } catch (SyntaxErrorException) { }
			Type compiler = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Tree.RegisterCompiler");
			var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
			Console.WriteLine("register code: " + compiler.GetField("s_Compiled", flags).GetValue(null) + " functions");
			foreach (var reason in (Dictionary<string, int>)compiler.GetField("s_Fallbacks", flags).GetValue(null))
				Console.WriteLine("stack code only: " + reason.Value + " " + reason.Key);
			return 0;
		}


		if (args[0] == "reload")
			return Reload(args.Length > 1 ? int.Parse(args[1]) : 400, args.Length > 2 ? args[2] : null);

		string root = Path.GetFullPath(args[1]);
		var sources = Read(root, args[2]);
		long chars = sources.Sum(s => (long)s.Value.Length);
		var good = new List<KeyValuePair<string, string>>();

		foreach (var s in sources)
		{
			try { new Script(CoreModules.None).LoadString(s.Value, null, s.Key); good.Add(s); }
			catch (SyntaxErrorException) { if (args[0] != "texts") Console.Error.WriteLine("not loaded (syntax error): " + s.Key); }
		}

		if (args[0] == "texts")
		{
			int variants = int.Parse(args[3]);

			// Each source as it is, with the line ends of other systems, and with every part of Luau's syntax on.
			var forms = new List<KeyValuePair<string, string>>();

			foreach (var s in sources)
			{
				forms.Add(new KeyValuePair<string, string>(s.Key, s.Value));
				forms.Add(new KeyValuePair<string, string>(s.Key + " crlf", s.Value.Replace("\n", "\r\n")));
				forms.Add(new KeyValuePair<string, string>(s.Key + " cr", s.Value.Replace("\n", "\r")));
				forms.Add(new KeyValuePair<string, string>(s.Key + " luau", s.Value));
			}

			foreach (var s in forms)
			{
				s_Luau = s.Key.EndsWith(" luau") ? (LuauFeatures)0xffff : LuauFeatures.None;
				Console.WriteLine(s.Key + "\t" + Text(s.Key, s.Value));
				var random = new Random(s.Key.Length * 7919 + s.Value.Length);

				for (int v = 0; v < (s.Key.Contains(' ') ? variants / 4 : variants) && s.Value.Length > 0; v++)
				{
					int at = random.Next(s.Value.Length);
					string code;
					string what;

					switch (v % 4)
					{
						case 0: code = s.Value.Substring(0, at); what = "cut " + at; break;
						case 1: { char c = (char)(32 + random.Next(95)); code = s.Value.Substring(0, at) + c + s.Value.Substring(at + 1); what = "set " + at + " " + (int)c; break; }
						case 2: code = s.Value.Remove(at, 1); what = "del " + at; break;
						default: { const string odd = "()[]{}\"'\\-=.:;,#%~<>\n\0\u00e9\u4e2d\r`_0xeEbp$!|?&+/ \t\v\u00a0\ufeff"; char c = odd[random.Next(odd.Length)]; code = s.Value.Insert(at, c.ToString()); what = "ins " + at + " " + (int)c; break; }
					}

					Console.WriteLine(s.Key + " " + what + "\t" + Text(s.Key, code));
				}
			}

			return 0;
		}

		long goodChars = good.Sum(s => (long)s.Value.Length);
		Console.Error.WriteLine(good.Count + " of " + sources.Count + " sources, " + goodChars + " of " + chars + " characters");

		if (args[0] == "count")
		{
			int rounds = args.Length > 3 ? int.Parse(args[3]) : 2;
			Script script = new Script(CoreModules.None);
			LoadAll(script, good);
			LoadAll(script, good);
			cg_zero();
			cg_dump("start 1");
			cg_zero();
			for (int r = 0; r < rounds; r++) LoadAll(script, good);
			cg_dump("load " + goodChars * rounds);
		}
		else if (args[0] == "time")
		{
			int runs = args.Length > 3 ? int.Parse(args[3]) : 15;
			var times = new List<double>();

			for (int r = 0; r < runs + 3; r++)
			{
				Script script = new Script(CoreModules.None);
				double t = CpuMs();
				LoadAll(script, good);
				t = CpuMs() - t;
				if (r >= 3) times.Add(t);
			}

			times.Sort();
			Console.WriteLine("ns per KB: best {0:F0}, median {1:F0}; one load of all: best {2:F1} ms", times[0] * 1e6 / (goodChars / 1024.0),
				times[times.Count / 2] * 1e6 / (goodChars / 1024.0), times[0]);
		}
		else if (args[0] == "census")
			return Census.Run(root, good);
		else if (args[0] == "kept")
		{
			// What stays after a collection while the script and the loaded functions live: the code of both engines.
			LoadAll(new Script(CoreModules.None), good);
			Script script = new Script(CoreModules.None);
			var functions = new List<DynValue>();
			long before = GC.GetTotalMemory(true);

			// Read here: the program has the sources too, and a script that holds such a string costs nothing more.
			foreach (var s in good)
				functions.Add(script.LoadString(File.ReadAllText(Path.Combine(root, s.Key)), null, s.Key));

			long kept = GC.GetTotalMemory(true) - before;
			Console.WriteLine("kept per KB: {0:F0} bytes ({1:F1} times the source as UTF-16)", kept / (goodChars / 1024.0), kept / (2.0 * goodChars));
			GC.KeepAlive(functions);
			GC.KeepAlive(script);
		}
#if NET8_0_OR_GREATER
		else if (args[0] == "bytes")
		{
			using (var listener = new Listener())
			{
				System.Threading.Thread.Sleep(200);
				LoadAll(new Script(CoreModules.None), good);
				Script script = new Script(CoreModules.None);
				long before = GC.GetAllocatedBytesForCurrentThread();
				LoadAll(script, good);
				long one = GC.GetAllocatedBytesForCurrentThread() - before;
				Console.WriteLine("bytes per KB: {0:F0} ({1:F1} times the source as UTF-16)", one / (goodChars / 1024.0), one / (2.0 * goodChars));
				listener.On = true;
				for (int r = 0; r < 60; r++) LoadAll(new Script(CoreModules.None), good);
				listener.On = false;
				System.Threading.Thread.Sleep(200);
				long all = listener.Bytes.Values.Sum();

				foreach (var kv in listener.Bytes.OrderByDescending(k => k.Value).Take(40))
					Console.WriteLine("{0,6:F1}%  {1}", 100.0 * kv.Value / all, kv.Key);
			}
		}
#endif

		return 0;
	}
}
