using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using System.Text; using MoonSharp.Interpreter;

// Loads a changed dump in a sandbox table and runs it under limits, from a Lua function with secrets in its locals.
class Arena
{
	int tries; public Script S; Table env; DynValue caller; int ticks; public bool Touched; public string TouchedBy = "";
	readonly HashSet<object> secrets = new HashSet<object>(); readonly LuaVersion version; object processor; FieldInfo valueStack, execStack;
	public int Interval = 10000, AttachAt; public bool Measure, Steps; bool attached;
	static readonly FieldInfo s_Interval = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Execution.VM.Processor").GetField("INTERRUPT_INTERVAL", BindingFlags.Static | BindingFlags.NonPublic);
	public static bool HasInterval { get { return s_Interval != null && !s_Interval.IsLiteral; } }
	sealed class Stepper : MoonSharp.Interpreter.Debugging.IDebugger
	{
		public bool Steps;
		public MoonSharp.Interpreter.Debugging.DebuggerCaps GetDebuggerCaps() { return MoonSharp.Interpreter.Debugging.DebuggerCaps.CanDebugSourceCode; }
		public void SetDebugService(MoonSharp.Interpreter.Debugging.DebugService debugService) { } public void SetSourceCode(MoonSharp.Interpreter.Debugging.SourceCode sourceCode) { } public void SetByteCode(string[] byteCode) { }
		public bool IsPauseRequested() { return false; } public bool SignalRuntimeException(ScriptRuntimeException ex) { return false; } public void SignalExecutionEnded() { }
		public void Update(MoonSharp.Interpreter.Debugging.WatchType watchType, IEnumerable<MoonSharp.Interpreter.Debugging.WatchItem> items, int stackFrameIndex) { }
		public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); } public void RefreshBreakpoints(IEnumerable<MoonSharp.Interpreter.Debugging.SourceRef> refs) { }
		public MoonSharp.Interpreter.Debugging.DebuggerAction GetAction(int ip, MoonSharp.Interpreter.Debugging.SourceRef sourceref) { return new MoonSharp.Interpreter.Debugging.DebuggerAction { Action = Steps ? MoonSharp.Interpreter.Debugging.DebuggerAction.ActionType.StepIn : MoonSharp.Interpreter.Debugging.DebuggerAction.ActionType.Run }; }
	}
	public bool Luau; public Arena(LuaVersion v, bool luau = false) { version = v; Luau = luau; Make(); }
	void Make()
	{
		S = new Script(CoreModules.Preset_SoftSandbox | CoreModules.LoadMethods, version);
		S.Options.BinaryChunks = BinaryChunks.Allowed; // the arena hands dumps to load(), as a script would
		S.Options.DebugPrint = x => { }; if (Luau) S.Options.LuauFeatures = LuauFeatures.All;
		// With research.patch the handler runs every Interval instructions, where it measures the memory (which forgets the registers
		// that are not in use) and, at its AttachAt-th call, attaches a debugger (which takes register code over as stack code).
		S.Options.InterruptHandler = n => { ++ticks; if (Measure) S.MeasureMemory(); if (ticks == AttachAt) { attached = true; S.AttachDebugger(new Stepper { Steps = Steps }); } return ticks > 3 * (10000 / Interval); };
		S.MemoryLimit = 64 << 20;
		Table g = S.Globals; secrets.Clear();
		g["CANARY"] = "CANARY-GLOBAL";
		g["CANARYCALL"] = DynValue.NewCallback((c, a) => { Touch("CANARYCALL called"); return DynValue.Nil; });
		var secret = new Table(S); secret["key"] = "CANARY-TABLE"; var smt = new Table(S);
		smt["__index"] = DynValue.NewCallback((c, a) => { Touch("secret table read"); return DynValue.Nil; }); smt["__newindex"] = DynValue.NewCallback((c, a) => { Touch("secret table written"); return DynValue.Nil; });
		secret.MetaTable = smt; g["SECRET"] = secret;
		// what the sandbox gets: copies of harmless functions
		env = new Table(S);
		foreach (string name in new[] { "type", "tostring", "tonumber", "pairs", "ipairs", "next", "select", "pcall", "xpcall", "error", "rawget", "rawset", "rawequal", "rawlen", "setmetatable", "assert", "unpack" }) env[name] = g.Get(name);
		foreach (string lib in new[] { "coroutine", "string", "table", "math", "bit32" }) { if (g.Get(lib).Type != DataType.Table) continue; var copy = new Table(S); foreach (var pair in g.Get(lib).Table.Pairs) copy.Set(pair.Key, pair.Value); env[lib] = copy; }
		var given = new HashSet<object>(); Collect(DynValue.NewTable(env), given, 3);
		// everything else of the real globals is a secret, and the tables themselves
		foreach (var pair in g.Pairs) { CollectSecrets(pair.Value, given, 2); }
		secrets.Add(g); secrets.Add(secret); secrets.Remove(env);
		// reads and writes of globals that do not exist
		var gmt = new Table(S); gmt["__index"] = DynValue.NewCallback((c, a) => { Touch("globals read: " + a[1].ToPrintString()); return DynValue.Nil; }); gmt["__newindex"] = DynValue.NewCallback((c, a) => { Touch("globals written: " + a[1].ToPrintString()); return DynValue.Nil; });
		caller = S.DoString(@"
			local load, pcall, pack = load, pcall, table.pack
			return function(dump, env)
				local l1, l2, l3 = 'CANARY-LOCAL', { 'CANARY-LOCAL-TABLE' }, CANARYCALL
				local f, err = load(dump, 'mutant', 'b', env)
				if not f then return 'refused', err end
				local r = pack(pcall(f, 1, 'two', 3.5, nil, l1 and 5))
				return 'ran', r, l1, l2, l3
			end");
		g.MetaTable = gmt;
		processor = typeof(Script).GetField("m_MainProcessor", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(S);
		valueStack = processor.GetType().GetField("m_ValueStack", BindingFlags.NonPublic | BindingFlags.Instance); execStack = processor.GetType().GetField("m_ExecutionStack", BindingFlags.NonPublic | BindingFlags.Instance);
	}
	void Touch(string what) { Touched = true; if (TouchedBy.Length < 200) TouchedBy += what + "; "; }
	void Collect(DynValue v, HashSet<object> set, int depth) { if (v.Type == DataType.Table) { if (set.Add(v.Table) && depth > 0) foreach (var p in v.Table.Pairs) Collect(p.Value, set, depth - 1); } else if (v.Type == DataType.ClrFunction) set.Add(v.Callback); else if (v.Type == DataType.Function) set.Add(v.Function); }
	void CollectSecrets(DynValue v, HashSet<object> given, int depth) { object o = v.Type == DataType.Table ? (object)v.Table : v.Type == DataType.ClrFunction ? v.Callback : v.Type == DataType.Function ? v.Function : null; if (o == null || given.Contains(o) || !secrets.Add(o)) return; if (v.Type == DataType.Table && depth > 0) foreach (var p in v.Table.Pairs) CollectSecrets(p.Value, given, depth - 1); }
	static int Count(object stack) { PropertyInfo p = stack.GetType().GetProperty("Count"); if (p != null) return (int)p.GetValue(stack, null); return (int)stack.GetType().GetField("Count", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(stack); }
	string Leak(DynValue v, int depth, HashSet<Table> seen)
	{
		switch (v.Type)
		{
			case DataType.String: return v.String.Contains("CANARY") ? "string " + v.String : null;
			case DataType.ClrFunction: return secrets.Contains(v.Callback) ? "function " + v.Callback.Name : null;
			case DataType.Function: return secrets.Contains(v.Function) ? "a function of the host" : null;
			case DataType.Tuple: if (v.Tuple == null) return "a register without a value"; foreach (DynValue e in v.Tuple) { string l = Leak(e, depth, seen); if (l != null) return l; } return null;
			case DataType.Table:
				if (secrets.Contains(v.Table)) return "a table of the host";
				if (depth == 0 || !seen.Add(v.Table)) return null;
				foreach (var p in v.Table.Pairs) { string l = Leak(p.Key, depth - 1, seen) ?? Leak(p.Value, depth - 1, seen); if (l != null) return l; }
				if (v.Table.MetaTable != null) return Leak(DynValue.NewTable(v.Table.MetaTable), depth - 1, seen);
				return null;
			default: return null;
		}
	}
	// The Script has 64 MB and its handler stops a run at its fourth call. The dumps are short, so a second or four
	// times the limit is far from what a load or such a run needs.
	const long MaxMilliseconds = 2000, MaxBytes = 256L << 20;

	// "refused", "ran", "error", "interrupted", or a failure that starts with "!".
	public string Try(byte[] dump)
	{
		// Every load adds its code to the Script, which never gives code back: a new one before the memory limit is near.
		if (++tries % 500 == 0) Make();
		ticks = 0; Touched = false; TouchedBy = ""; string outcome; bool broken = false;
		// Time and memory are results too: a load that takes seconds or allocates far beyond the memory limit of the
		// Script fails, whatever it returned.
		long allocated = GC.GetAllocatedBytesForCurrentThread(); var clock = System.Diagnostics.Stopwatch.StartNew();
		// what the mutant may have put into its table is gone with a new table each time
		var e = new Table(S); foreach (var p in env.Pairs) e.Set(p.Key, p.Value);
		if (Interval != 10000) s_Interval.SetValue(null, Interval);
		try
		{
			DynValue r = S.Call(caller, DynValue.NewString("MoonSharp_dump_b64::" + Convert.ToBase64String(dump)), DynValue.NewTable(e));
			if (r.Tuple[0].String == "refused") outcome = "refused";
			else
			{
				outcome = "ran";
				string leak = Leak(r.Tuple[1], 6, new HashSet<Table>()) ?? Leak(DynValue.NewTable(e), 6, new HashSet<Table>());
				if (leak != null) outcome = "!LEAK " + leak;
				else if (r.Tuple.Length != 5 || r.Tuple[2].String != "CANARY-LOCAL" || r.Tuple[3].Type != DataType.Table || r.Tuple[3].Table.Get(1).String != "CANARY-LOCAL-TABLE" || r.Tuple[4].Type != DataType.ClrFunction) outcome = "!CALLER the caller's locals changed";
			}
		}
		catch (ScriptInterruptedException) { outcome = "interrupted"; }
		catch (ScriptRuntimeException) { outcome = "error"; }   // not enough memory, for one
		catch (SyntaxErrorException ex) { outcome = "!SYNTAX outside load: " + ex.Message; }
		catch (Exception ex) { outcome = "!EXCEPTION " + ex.GetType().Name + ": " + ex.Message.Split((char)10)[0] + (Environment.GetEnvironmentVariable("TRACE") != null ? ex.ToString() : ""); broken = true; }
		if (Interval != 10000) s_Interval.SetValue(null, 10000);
		if (attached) { attached = false; try { S.DetachDebugger(); } catch (Exception) { broken = true; } }
		if (Touched && outcome[0] != '!') outcome = "!TOUCHED " + TouchedBy;
		allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
		if (outcome[0] != '!' && clock.ElapsedMilliseconds > MaxMilliseconds) outcome = "!SLOW " + clock.ElapsedMilliseconds + " ms after " + outcome;
		// A loop that the handler stops after thousands of measurements has allocated what those took.
		if (outcome[0] != '!' && allocated > MaxBytes && !(outcome == "interrupted" && Interval != 10000)) outcome = "!MEMORY " + (allocated >> 20) + " MB allocated after " + outcome;
		// the Script afterwards
		try
		{
			ticks = 0; int v = Count(valueStack.GetValue(processor)), x = Count(execStack.GetValue(processor));
			if (v != 0 || x != 0) { if (outcome[0] != '!') outcome = "!STACKS value " + v + " execution " + x + " after " + outcome; broken = true; }
			else if (S.DoString("local t = {} for i = 1, 10 do t[i] = i * 2 end return #t + t[10]").Number != 30) { if (outcome[0] != '!') outcome = "!WRONG afterwards"; broken = true; }
		}
		catch (Exception ex) { if (outcome[0] != '!') outcome = "!BROKEN afterwards: " + ex.GetType().Name + " " + ex.Message.Split('\n')[0]; broken = true; }
		if (broken) Make();
		return outcome;
	}
}

static class Attack
{
	public static int Main2(string[] argv)
	{
		string mode = argv[1]; int first = int.Parse(argv[2]), count = int.Parse(argv[3]); string progress = argv[4];
		var seeds = new List<KeyValuePair<LuaVersion, byte[]>>(); var names = new List<string>(); var luau = new List<bool>(); var blockAt = new List<int>();
		foreach (string file in argv.Skip(5))
			foreach (string chunk in File.ReadAllText(file).Split(new[] { "\n----\n" }, StringSplitOptions.None))
				foreach (LuaVersion v in new[] { LuaVersion.Lua52, LuaVersion.Lua55 })
				{
					var s = new Script(CoreModules.Preset_Complete, v); if (chunk.StartsWith("--luau")) s.Options.LuauFeatures = LuauFeatures.All; DynValue fn; try { fn = s.LoadString(chunk, null, "seed"); } catch (Exception ex) { if (mode == "plain") Console.WriteLine("no seed (" + v + "): " + ex.Message + "  " + chunk.Substring(0, Math.Min(50, chunk.Length))); continue; }
					// With REGISTER_VM=1 a dump ends with the block of register code: it starts where the same dump of a Script without that option ends.
					var stack = new Script(CoreModules.Preset_Complete, v); stack.Options.RegisterVm = false; stack.Options.LuauFeatures = s.Options.LuauFeatures; DynValue plain = stack.LoadString(chunk, null, "seed");
					foreach (bool locations in new[] { true, false })
					{
						var ms = new MemoryStream(); s.Dump(fn, ms, locations); var short_ = new MemoryStream(); stack.Dump(plain, short_, locations);
						seeds.Add(new KeyValuePair<LuaVersion, byte[]>(v, ms.ToArray())); blockAt.Add(ms.Length > short_.Length ? (int)short_.Length : -1); luau.Add(chunk.StartsWith("--luau")); names.Add(Path.GetFileName(file) + "#" + seeds.Count);
					}
				}
		// A dump of Luau's syntax loads where the script has that syntax: those seeds have arenas of their own.
		var made = new Dictionary<string, Arena>();
		Func<int, Arena> arena = k => { string key = seeds[k].Key + (luau[k] ? " luau" : ""); Arena a; if (!made.TryGetValue(key, out a)) made[key] = a = new Arena(seeds[k].Key, luau[k]); return a; };
		var tally = new SortedDictionary<string, int>(); int failures = 0;
		// HANDOVER=1, with research.patch: checkpoints every few instructions, with a measurement or a debugger that attaches.
		bool handover = Environment.GetEnvironmentVariable("HANDOVER") != null; if (handover && !Arena.HasInterval) { Console.WriteLine("HANDOVER needs a build with research.patch"); return 2; }
		if (mode == "plain")
		{
			// With HANDOVER every seed also runs with a checkpoint after every 1 to 12 instructions, measured, and with a debugger from the first to the 40th on.
			if (handover) for (int k = 0; k < seeds.Count; k++) for (int n = 0; n < 96; n++) { Arena a = arena(k); a.Interval = 1 + n % 12; a.Measure = (n / 12 & 1) != 0; a.AttachAt = n / 24 == 0 ? 0 : 1 + (n * 7 + n / 24 * 13) % 40; a.Steps = (n / 48 & 1) != 0; string o = a.Try(seeds[k].Value); if (o != "ran" && o != "interrupted") Console.WriteLine(names[k] + " " + seeds[k].Key + " every " + a.Interval + (a.Measure ? " measured" : "") + " debugger at " + a.AttachAt + (a.Steps ? " stepping" : "") + ": " + o); Tally(tally, "handover " + o.Split(' ')[0]); a.Interval = 10000; a.Measure = false; a.AttachAt = 0; }
			// The dump as it is, and written again from its parts: both run.
			for (int k = 0; k < seeds.Count; k++) { string o = arena(k).Try(seeds[k].Value); string again = arena(k).Try(Model.Parse(seeds[k].Value, blockAt[k]).Write()); if (again != o) o = "!REWRITTEN " + again + " and not " + o; if (blockAt[k] >= 0) Tally(tally, "with a block"); if (o != "ran") Console.WriteLine(names[k] + " " + seeds[k].Key + ": " + o + "  " + arena(k).TouchedBy); Tally(tally, o); }
		}
		else for (int seed = first; seed < first + count; seed++)
		{
			var r = new Random(seed); int which = r.Next(seeds.Count); byte[] dump; string what;
			if (mode == "bytes")
			{
				dump = (byte[])seeds[which].Value.Clone(); int changes = 1 + r.Next(4); what = changes + " bytes";
				for (int c = 0; c < changes; c++) { int at = r.Next(8, dump.Length); switch (r.Next(4)) { case 0: dump[at] = (byte)r.Next(256); break; case 1: dump[at] ^= (byte)(1 << r.Next(8)); break; case 2: dump[at] = new byte[] { 0, 1, 0x7f, 0x7e, 0x80, 0xff }[r.Next(6)]; break; default: dump[at] = dump[r.Next(8, dump.Length)]; break; } }
			}
			else
			{
				// "format" changes the stack code, "block" the register code, "both" one of them each time.
				Model m = Model.Parse(seeds[which].Value, blockAt[which]).Clone(); int changes = 1 + (r.Next(4) == 0 ? r.Next(3) : 0); what = "";
				if (mode != "format" && m.Block == null) { Tally(tally, "no block"); continue; }
				for (int c = 0; c < changes; c++) what += (mode == "block" || (mode == "both" && r.Next(2) == 0) ? MutateBlock.One(r, m) : Mutate.One(r, m)) + "; ";
				try { dump = m.Write(); } catch (Exception) { Tally(tally, "not written"); continue; }
			}
			if (Environment.GetEnvironmentVariable("SHOW") != null) { Model sm = Model.Parse(dump); Type opt = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Execution.VM.OpCode"); for (int k = 0; k < sm.Code.Count; k++) { Ins x = sm.Code[k]; Console.WriteLine(k + "  " + Enum.GetName(opt, x.Op) + " " + x.N1 + " " + x.N2 + " " + x.N3 + (x.Name != "" ? " '" + x.Name + "'" : "") + (x.HasValue ? " =" + x.Value : "") + (x.Sym >= 0 && x.Sym < sm.Syms.Count ? " sym " + sm.Syms[x.Sym].Type + ":" + sm.Syms[x.Sym].Index + ":" + sm.Syms[x.Sym].Name : "") + (x.Syms.Length > 0 ? " [" + string.Join(",", x.Syms.Select(q => q >= 0 && q < sm.Syms.Count ? sm.Syms[q].Type + ":" + sm.Syms[q].Index + ":" + sm.Syms[q].Name : "?")) + "]" : "")); } }
			if ((seed & 1023) == 0) File.WriteAllText(progress, seed.ToString());
			File.WriteAllText(progress + ".now", seed + " " + names[which] + " " + what);
			long differed = Trace.Failures;
			if (handover) { var h = new Random(seed * 31 + 7); Arena a = arena(which); a.Interval = 1 + h.Next(12); a.Measure = h.Next(2) == 0; a.AttachAt = h.Next(3) == 0 ? 0 : 1 + h.Next(40); a.Steps = h.Next(2) == 0; what += "every " + a.Interval + (a.Measure ? " measured" : "") + (a.AttachAt != 0 ? " debugger at " + a.AttachAt + (a.Steps ? " stepping" : "") : ""); }
			string o = arena(which).Try(dump);
			if (Trace.Failures != differed && o[0] != '!') { o = "!TRACE " + Trace.First; Trace.Clear(); }
			if (o[0] == '!') { failures++; if (failures <= 400) Console.WriteLine("seed " + seed + " " + names[which] + " " + seeds[which].Key + " [" + what.Trim() + "]: " + o); o = o.Split(' ')[0]; }
			Tally(tally, o);
		}
		Console.WriteLine(string.Join(", ", tally.Select(p => p.Key + " " + p.Value)));
		Trace.Report();
		return failures == 0 ? 0 : 1;
	}
	static void Tally(SortedDictionary<string, int> t, string o) { int n; t.TryGetValue(o, out n); t[o] = n + 1; }
}

// What a build with research.patch counts: the depth of the value stack before every instruction of a dump
// against the depth that the check worked out. Without the patch there is nothing to read.
static class Trace
{
	static readonly Type s_Check = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Execution.VM.DumpCheck");
	static readonly System.Reflection.FieldInfo s_Hits = s_Check.GetField("TraceHits"), s_Failures = s_Check.GetField("TraceFailures"), s_First = s_Check.GetField("TraceFirst"), s_Shapes = s_Check.GetField("TraceShapes");

	public static long Failures { get { return s_Failures == null ? 0 : (long)s_Failures.GetValue(null); } }
	public static string First { get { return (string)s_First.GetValue(null); } }
	public static void Clear() { s_First.SetValue(null, null); }

	public static void Report()
	{
		if (s_Hits != null)
			Console.WriteLine("trace: " + s_Hits.GetValue(null) + " instructions compared, " + Failures + " differ" + (First == null ? "" : "; first: " + First)
				+ "; at most " + ((double)s_Shapes.GetValue(null)).ToString("F2") + " shapes of the stack for an instruction of a dump");
	}
}
