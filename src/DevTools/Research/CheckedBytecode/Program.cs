using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Text.RegularExpressions; using MoonSharp.Interpreter;
static class P
{
	// accept <files...>: every source compiled, dumped and loaded again; refusals by message
	static int Main(string[] argv)
	{
		if (Environment.GetEnvironmentVariable("REGISTER_VM") is string engine) Script.DefaultOptions.RegisterVm = engine == "1"; // dumps with the block of register code
		if (argv[0] == "time") return Time(argv);
		if (argv[0] == "attack") return Attack.Main2(argv);
		if (argv[0] == "dis") { var sc = new Script(CoreModules.Preset_Complete, (LuaVersion)Enum.Parse(typeof(LuaVersion), argv[2])); sc.LoadString(File.ReadAllText(argv[1]), null, "x"); object bc = typeof(Script).GetField("m_ByteCode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(sc); bc.GetType().GetMethod("Dump").Invoke(bc, new object[] { argv[3] }); return 0; }
		var refused = new Dictionary<string, List<string>>(); int ok = 0, nosrc = 0, total = 0;
		foreach (string file in argv.Skip(1))
		{
			foreach (LuaVersion v in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
			{
				string code = File.ReadAllText(file); var s = new Script(CoreModules.Preset_Complete, v); if (code.StartsWith("--luau")) s.Options.LuauFeatures = LuauFeatures.All; DynValue fn;
				try { fn = s.LoadString(code, null, "x"); } catch (Exception) { nosrc++; continue; }
				total++;
				var ms = new MemoryStream(); try { s.Dump(fn, ms); } catch (Exception e) { Add(refused, "DUMP " + e.Message, file); continue; }
				ms.Position = 0;
				try { DynValue d = s.LoadStream(ms, null, "d"); ok++; if (argv[0] == "run") { int ticks = 0; s.Options.InterruptHandler = n => ++ticks > 3000; s.Options.DebugPrint = x => { }; try { s.Call(d); } catch (Exception) { } } }
				catch (Exception e) { Add(refused, v + " " + Regex.Replace(e.Message, @"instruction \d+", "instruction N"), file + "  " + e.Message); }
			}
		}
		Console.WriteLine(total + " compiled, " + ok + " dumps accepted, " + nosrc + " did not compile");
		Trace.Report();
		foreach (var kv in refused.OrderByDescending(k => k.Value.Count)) Console.WriteLine(kv.Value.Count + "  " + kv.Key + "\n      e.g. " + kv.Value[0]);
		return refused.Count == 0 ? 0 : 1;
	}
	// time <rounds> <files...>: loading every file from source, from its dump without the check and with it.
	// With REGISTER_VM=1 the dumps have the block of register code: "no check" is then a Script without the option,
	// which does not read the block, and "checked" one with it, which reads, checks and takes the register code.
	static int Time(string[] argv)
	{
		int rounds = int.Parse(argv[1]); var sources = new List<string>(); var dumps = new List<byte[]>(); long sourceBytes = 0, dumpBytes = 0;
		var check = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Execution.VM.Processor").GetField("s_CheckDumps", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
		bool locations = Environment.GetEnvironmentVariable("NOLOCATIONS") == null; bool registers = Script.DefaultOptions.RegisterVm; if (registers) check = null;
		foreach (string file in argv.Skip(2))
		{
			string code = File.ReadAllText(file); var s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52); DynValue fn;
			try { fn = s.LoadString(code, null, "x"); } catch (Exception) { continue; }
			var ms = new MemoryStream(); try { s.Dump(fn, ms, locations); } catch (ArgumentException) { continue; } sources.Add(code); dumps.Add(ms.ToArray()); sourceBytes += code.Length; dumpBytes += ms.Length;
		}
		Console.WriteLine(sources.Count + " files, " + sourceBytes + " bytes of source, " + dumpBytes + " bytes of dumps");
		if (registers) Console.WriteLine("dumps with register code: 'no check' loads them without the block, 'checked' reads, checks and takes it"); else if (check == null) Console.WriteLine("no switch for the check in this build (research.patch adds it): all three dump rows are loads with the check");
		var t = new double[4][]; for (int k = 0; k < 4; k++) t[k] = new double[rounds];
		var clock = new System.Diagnostics.Stopwatch();
		for (int r = -2; r < rounds; r++)
		{
			for (int k = 0; k < 4; k++)
			{
				int kind = (k + Math.Max(r, 0)) % 4; var s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52); if (check != null) check.SetValue(null, kind == 2); if (registers) s.Options.RegisterVm = kind == 0 || kind == 2;
				var streams = dumps.Select(d => new MemoryStream(d)).ToList();
				GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
				clock.Restart();
				for (int rep = 0; rep < 3; rep++)
				{
					if (kind == 0) foreach (string code in sources) s.LoadString(code, null, "x");
					else foreach (MemoryStream ms in streams) { ms.Position = 0; s.LoadStream(ms, null, "x"); }
				}
				clock.Stop();
				if (r >= 0) t[kind][r] = clock.Elapsed.TotalMilliseconds / 3;
			}
		}
		if (check != null) check.SetValue(null, true);
		string[] names = { "source", "dump, no check", "dump, checked", "dump, no check" };
		var med = new double[4];
		for (int k = 0; k < 4; k++) { Array.Sort(t[k]); med[k] = t[k][rounds / 2]; Console.WriteLine(names[k].PadRight(16) + " median " + med[k].ToString("F2") + " ms   min " + t[k][0].ToString("F2") + "   max " + t[k][rounds - 1].ToString("F2")); }
		double plain = (med[1] + med[3]) / 2;
		Console.WriteLine("the two runs without the check differ by " + (100 * Math.Abs(med[1] - med[3]) / plain).ToString("F1") + "%");
		Console.WriteLine("source / dump without check: " + (med[0] / plain).ToString("F2") + "x;  source / checked dump: " + (med[0] / med[2]).ToString("F2") + "x");
		Console.WriteLine("the check costs " + (med[2] - plain).ToString("F2") + " ms = " + (100 * (med[2] - plain) / (med[0] - plain)).ToString("F1") + "% of the gain (" + (med[0] - plain).ToString("F2") + " ms), " + (100 * (med[2] - plain) / plain).ToString("F1") + "% of the load without it");
		return 0;
	}
	static void Add(Dictionary<string, List<string>> d, string k, string v) { List<string> l; if (!d.TryGetValue(k, out l)) d[k] = l = new List<string>(); l.Add(v); }
}
