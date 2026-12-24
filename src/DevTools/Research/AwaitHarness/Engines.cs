// Second reading of the register engine: each program of positions.lua waits in another place where a result can
// go. It runs with the stack engine and with register code, and the two must agree, in each of these ways:
// sync (get answers at once), async (every wait is pending; before it completes, other code of the same script
// runs that makes the stacks grow and runs coroutines), fail k (the k-th wait fails), cancel k (the call is
// cancelled at the k-th wait), a debugger from wait k or until wait k. The waits are calls of C# from the program
// itself (direct), in a Lua function, as the tail call of one, or in __index and __call (argument 2 names some).
// Then an instruction budget over waits, the scheduler of docs/frames.md with 1,000 routines, and bytes.
// On a copy changed by ../StackStress/stress.py the stack moves at every push: it must show the same.
using MoonSharp.Interpreter.Debugging; using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using System.Text; using System.Threading; using System.Threading.Tasks; using MoonSharp.Interpreter;

sealed class Wait : ScriptAwaitable
{
	public bool Done; public Action Continuation; public DynValue Value; public Exception Error; public int Results;
	public override bool IsCompleted { get { return Done; } }
	public override void OnCompleted(Action continuation) { Continuation = continuation; }
	public override DynValue GetResult(Script script) { Results++; if (Error != null) throw Error; return Value; }
	public void Complete() { Done = true; Action c = Continuation; Continuation = null; if (c != null) c(); }
}

sealed class Stepper : IDebugger
{
	public List<int> Lines = new List<int>();
	public DebuggerCaps GetDebuggerCaps() { return DebuggerCaps.CanDebugSourceCode; }
	public void SetDebugService(DebugService debugService) { }
	public void SetSourceCode(SourceCode sourceCode) { }
	public void SetByteCode(string[] byteCode) { }
	public bool IsPauseRequested() { return false; }
	public bool SignalRuntimeException(ScriptRuntimeException ex) { return false; }
	public void SignalExecutionEnded() { }
	public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { }
	public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); }
	public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }
	public DebuggerAction GetAction(int ip, SourceRef sourceref)
	{
		if (sourceref != null && (Lines.Count == 0 || Lines[Lines.Count - 1] != sourceref.FromLine)) Lines.Add(sourceref.FromLine);
		return new DebuggerAction() { Action = DebuggerAction.ActionType.StepIn };
	}
}

static class Engines
{
	const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
	static object Get(object o, string n) { for (Type t = o.GetType(); t != null; t = t.BaseType) { var f = t.GetField(n, F); if (f != null) return f.GetValue(o); var q = t.GetProperty(n, F); if (q != null) return q.GetValue(o); } throw new Exception("no field " + n); }
	static string Idle(Script s) { try { object p = Get(s, "m_MainProcessor"); return "v" + Get(Get(p, "m_ValueStack"), "Count") + " x" + Get(Get(p, "m_ExecutionStack"), "Count"); } catch (Exception e) { return "? " + e.Message; } }

	static string Show(DynValue v)
	{
		if (v.Type == DataType.Tuple) return string.Join(",", v.Tuple.Select(Show));
		switch (v.Type) { case DataType.Number: return (v.IsInteger ? "i:" : "n:") + v.ToPrintString(); case DataType.String: return "s:" + v.String; case DataType.Boolean: return v.Boolean ? "true" : "false"; case DataType.Nil: return "nil"; case DataType.Void: return "void"; default: return v.Type.ToString(); }
	}

	const string Prelude = @"
		function closer(name) return setmetatable({}, { __close = function(_, e) log('closes ' .. name .. (e and '!' or '')) end }) end
		local function rec(n) if n == 0 then return 0 end local a, b, c = n, n * 2, n * 3 return a + b - c + rec(n - 1) + 1 end
		local keep = {}
		function noise(k)
			local co = coroutine.wrap(function(x) local s = 0 for i = 1, 50 do s = s + i * x if i % 10 == 0 then coroutine.yield(s) end end return rec(40) end)
			local s = rec(150 + k % 50) + co(k) + co() + co()
			local t = {} for i = 1, 30 do t[i] = { i, tostring(i), function() return i + s end } end
			keep[#keep + 1] = coroutine.create(function() local a, b, c = 1, 2, 3 coroutine.yield(a) return rec(100) + b + c end)
			coroutine.resume(keep[#keep]) if #keep > 3 then coroutine.resume(table.remove(keep, 1)) end
			return s + t[30][3]() + #string.rep('x', 100):gsub('x', 'yy')
		end";

	sealed class Run
	{
		public Script Script; public List<Wait> Pending = new List<Wait>(); public List<string> Log = new List<string>(); public int Waits; public bool Sync;
		public Run(bool register, bool sync, string variant = "direct")
		{
			Sync = sync;
			Script = new Script(CoreModules.Preset_Complete); Script.Options.RegisterVm = register; Script.Options.DebugPrint = x => { };
			Script.Globals["get"] = DynValue.NewCallback((c, a) => { DynValue[] v = a.GetArray(); return Answer(c, v.Length == 1 ? v[0] : DynValue.NewTuple(v)); });
			Script.Globals["many"] = DynValue.NewCallback((c, a) => Answer(c, DynValue.NewTuple(DynValue.NewNumber(1), DynValue.NewNumber(2), DynValue.NewNumber(3))));
			Script.Globals["add"] = DynValue.NewCallback((c, a) => Answer(c, DynValue.NewNumber(a[0].Number + a[1].Number)));
			Script.Globals["log"] = DynValue.NewCallback((c, a) => { Log.Add(a[0].ToPrintString()); return DynValue.Void; });
			Table meta = new Table(Script);
			meta["__close"] = DynValue.NewCallback((c, a) => { Log.Add("C# closes " + a[0].Table.Get("name").String + (a.Count > 1 && !a[1].IsNil() ? "!" : "")); return DynValue.Void; });
			Script.Globals["handle"] = DynValue.NewCallback((c, a) => { Table t = new Table(Script); t["name"] = a[0]; t.MetaTable = meta; return DynValue.NewTable(t); });
			Script.DoString(Prelude, null, "prelude");
			// The wait inside a Lua function with register code of its own, or as the tail call of one.
			if (variant == "inner") Script.DoString("local cget, cmany, cadd = get, many, add function get(...) local a = cget(...) return a end function many() local a, b, c = cmany() return a, b, c end function add(x, y) local r = cadd(x, y) return r end", null, "inner");
			if (variant == "tail") Script.DoString("local cget, cmany, cadd = get, many, add function get(...) return cget(...) end function many() return cmany() end function add(x, y) return cadd(x, y) end", null, "tail");
			if (variant == "meta") Script.DoString("local cget, cmany = get, many local t = setmetatable({}, { __index = function(_, k) return (cget(k)) end, __call = function(_, ...) return cmany() end }) function get(v) if v == nil or v ~= v then return (cget(v)) end local r = t[v] return r end many = t", null, "meta");
		}
		DynValue Answer(ScriptExecutionContext c, DynValue v) { Waits++; if (Sync) return v; var w = new Wait { Value = v }; Pending.Add(w); return c.Await(w); }
	}

	// mode: sync, async, fail, cancel; k: the wait that fails or at which the call is cancelled (from 1).
	static string Variant = "direct";
	static string Go(string code, bool register, string mode, int k, out int waits, bool trace = false)
	{
		var r = new Run(register, mode == "sync", Variant);
		string result;
		try
		{
			var stepper = new Stepper(); bool debug = mode == "attach" || mode == "detach";
			if (debug) code = code.Replace(" local ", "\nlocal ").Replace(" return ", "\nreturn ").Replace(" do ", " do\n").Replace(" then ", " then\n");
			if (mode == "detach") r.Script.AttachDebugger(stepper);
			DynValue f = r.Script.LoadString(trace ? "return xpcall(function() " + code.Replace(" local ", "\nlocal ").Replace(" return ", "\nreturn ") + "\nend, debug.traceback)" : code, null, "p");
			var stop = new CancellationTokenSource();
			Task<DynValue> task = f.Function.CallAsync(stop.Token, new DynValue[0]);
			int n = 0, guard = 0;
			while (!task.IsCompleted && guard++ < 100000)
			{
				if (r.Pending.Count == 0) { result = "STUCK: not completed and nothing pending"; goto done; }
				Wait w = r.Pending[0]; r.Pending.RemoveAt(0); n++;
				// Other code of the same script runs while this one waits: deep calls and coroutines.
				r.Script.Call(r.Script.Globals["noise"], n);
				if (mode == "attach" && n == k) r.Script.AttachDebugger(stepper);
				if (mode == "detach" && n == k) r.Script.DetachDebugger();
				if (mode == "cancel" && n == k) { stop.Cancel(); w.Complete(); break; }
				if (mode == "fail" && n == k) w.Error = new ScriptRuntimeException("failed " + n);
				w.Complete();
			}
			if (task.IsCanceled) result = "cancelled";
			else if (task.IsFaulted) { Exception e = task.Exception.InnerException; result = "EX " + e.GetType().Name + ": " + ((e as InterpreterException)?.DecoratedMessage ?? e.Message); }
			else if (!task.IsCompleted) result = "NOT COMPLETED";
			else result = Show(task.Result);
			// The lines are not compared: register code ends the statement it is in before the debugger sees a line.
			if (debug && Environment.GetEnvironmentVariable("LINES") == "1") result += " lines " + string.Join(" ", stepper.Lines);
			if (r.Pending.Any(p => p.Results > 0)) result += " [a result was taken from work that is still pending]";
		}
		catch (Exception e) { result = "THROWN " + e.GetType().Name + ": " + e.Message; }
		done:
		waits = r.Waits;
		string after; try { after = Show(r.Script.DoString("return 1 + 1")); } catch (Exception e) { after = "EX " + e.Message; }
		return result + (r.Log.Count > 0 ? " | " + string.Join(", ", r.Log) : "") + " [" + Idle(r.Script) + ", then " + after + "]";
	}

	static long Bytes(string code, bool register)
	{
		// The second of two runs in one script, so that the loading is not counted.
		var r = new Run(register, false, Variant);
		DynValue f = r.Script.LoadString(code, null, "p");
		long bytes = 0;
		for (int round = 0; round < 3; round++)
		{
			long start = GC.GetAllocatedBytesForCurrentThread();
			Task<DynValue> task = f.Function.CallAsync();
			while (!task.IsCompleted && r.Pending.Count > 0) { Wait w = r.Pending[0]; r.Pending.RemoveAt(0); w.Complete(); }
			bytes = GC.GetAllocatedBytesForCurrentThread() - start;
		}
		return bytes;
	}

	static int Main(string[] argv)
	{
		string dir = argv[0];
		var all = (Dictionary<string, int>)typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Tree.RegisterCompiler").GetField("s_Fallbacks", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
		var compiledField = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Tree.RegisterCompiler").GetField("s_Compiled", BindingFlags.Static | BindingFlags.NonPublic);
		int total = 0, totalDiffer = 0;
		foreach (string variant in (argv.Length > 1 ? argv[1] : "direct,inner,tail,meta").Split(','))
		{
		Variant = variant; Console.WriteLine("\n=== waits: " + variant + " ===");
		string[] programs = File.ReadAllText(Path.Combine(dir, "positions.lua")).Split(new[] { "\n----\n" }, StringSplitOptions.None).Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
		int runs = 0, differ = 0, sync = 0;
		var bytes = new StringBuilder();
		{ int w0; int c0 = (int)compiledField.GetValue(null); int f0 = all.Values.Sum(); foreach (string code in programs) Go(code, true, "sync", 0, out w0);
		  Console.WriteLine("with register code: " + ((int)compiledField.GetValue(null) - c0) + " functions compiled, " + (all.Values.Sum() - f0) + " stayed stack code: " + string.Join("; ", all.Select(x => x.Key + " " + x.Value))); }

		for (int i = 0; i < programs.Length; i++)
		{
			string name = "p" + (i + 1), code = programs[i];
			Action<string, string, int, bool> both = (label, mode, k, trace) =>
			{
				int w; string stack = Go(code, false, mode, k, out w, trace), register = Go(code, true, mode, k, out w, trace);
				runs++;
				if (stack != register) { differ++; Console.WriteLine("DIFF " + name + " " + label + "\n   " + code + "\n   stack:    " + stack + "\n   register: " + register); }
			};

			int waits; string plain = Go(code, false, "sync", 0, out waits), waited = Go(code, false, "async", 0, out waits);
			if (variant == "direct") Console.WriteLine(name + " (" + waits + " waits): " + (plain.Length > 110 ? plain.Substring(0, 110) : plain));
			if (plain != waited) { sync++; Console.WriteLine("NOTE " + name + ": the stack engine itself differs with waits\n   sync:  " + plain + "\n   async: " + waited); }

			both("sync", "sync", 0, false);
			both("async", "async", 0, false);
			for (int k = 1; k <= Math.Min(waits, 25); k++) { both("fail " + k, "fail", k, false); both("traceback of fail " + k, "fail", k, true); both("cancel " + k, "cancel", k, false); if (k <= 8 && variant == "direct") { both("a debugger from wait " + k, "attach", k, false); both("a debugger until wait " + k, "detach", k, false); } }

			long a = Bytes(code, false), b = Bytes(code, true);
			bytes.AppendLine(name + "\t" + waits + "\t" + a + "\t" + b + (b > a ? "\t+" + (b - a) : ""));
		}

		Console.WriteLine(programs.Length + " programs, " + runs + " comparisons of the two engines, " + differ + " differ; " + sync + " programs where the stack engine differs between sync and async");
		Console.WriteLine("\nbytes of a call that waits (program, waits, stack, register):\n" + bytes);
		total += runs; totalDiffer += differ;
		}
		Variant = "direct";
		Console.WriteLine("TOTAL " + total + " comparisons, " + totalDiffer + " differ");
		Limits();
		Scheduler(Path.Combine(dir, "../../../Unity/Samples/Routines/routines.lua"));
		return totalDiffer == 0 ? 0 : 1;
	}

	// An instruction budget over a call that waits again and again: it must end the call in both engines.
	static void Limits()
	{
		foreach (string code in new[] {
			"local n = 0 while true do n = n + get(1) end",
			"local n = 0 while true do for i = 1, 100 do n = n + i end get(1) end",
			"local function f(n) get(n) return f(n + 1) end return f(1)",
			"local t = setmetatable({}, { __index = function(t, k) return get(k) end }) local n = 0 while true do n = n + t[1] end",
			"local n = 0 while true do n = n + (pcall(get, 1) and 1 or 0) end",
			"while true do load('local x = 1 return x')() get(1) end" })
		{
			var line = new StringBuilder();
			foreach (bool register in new[] { false, true })
			{
				var r = new Run(register, false);
				long last = 0; r.Script.Options.InterruptHandler = count => { last = count; return count > 20000; };
				Task<DynValue> task = r.Script.LoadString(code, null, "p").Function.CallAsync();
				int waits = 0;
				while (!task.IsCompleted && r.Pending.Count > 0 && waits < 1000000) { Wait w = r.Pending[0]; r.Pending.RemoveAt(0); waits++; w.Complete(); }
				string how = task.IsFaulted ? task.Exception.InnerException.GetType().Name : task.IsCompleted ? "completed" : "NOT STOPPED after " + waits + " waits";
				line.Append((register ? " | register: " : "stack: ") + how + ", " + waits + " waits, count " + last);
			}
			Console.WriteLine("limit  " + code + "\n   " + line);
		}
	}

	delegate void Frame(float dt);

	static void Scheduler(string file)
	{
		foreach (bool register in new[] { false, true })
		{
			var s = new Script(CoreModules.Preset_Complete); s.Options.RegisterVm = register;
			s.DoString(File.ReadAllText(file), null, "routines.lua");
			s.DoString(@"
				sum, errors = 0, 0
				routines.on_error = function(m) errors = errors + 1 end
				local function met(o) return frames % o.every == 0 end
				for i = 1, 1000 do
					local o = { id = i, every = 2 + i % 9 }
					if i % 10 == 0 then routines.start(function(o) while true do wait_until(met) sum = sum + o.id wait() end end, o)
					elseif i % 10 == 1 then routines.start(function(o) for n = 1, 20 do wait(o.every * 0.01) sum = sum + n end end, o)
					elseif i % 10 == 2 then routines.start(function(o) wait(0.5) error('gone') end, o)
					else routines.start(function(o) local a, b = 0, 1 while true do wait((o.id % 7) * 0.01) a, b = b, (a + b) % 1000 sum = sum + b end end, o) end
				end
				frames = 0
				function frame(dt) frames = frames + 1 routines.update(dt) if frames % 50 == 0 then routines.start(function() wait(0.1) sum = sum + 1 end) end end");
			Closure frame = s.Globals.Get("frame").Function;
			for (int i = 0; i < 300; i++) frame.Call<float, DynValue>(1 / 60f);
			long start = GC.GetAllocatedBytesForCurrentThread(); var watch = System.Diagnostics.Stopwatch.StartNew();
			for (int i = 0; i < 1200; i++) frame.Call<float, DynValue>(1 / 60f);
			double ms = watch.Elapsed.TotalMilliseconds; long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
			Console.WriteLine("scheduler, 1,000 routines, " + (register ? "register" : "stack   ") + ": " + Show(s.DoString("return sum, errors, routines.count(), frames")) + ", " + (bytes / 1200.0).ToString("F1") + " bytes and " + (ms * 1000 / 1200).ToString("F0") + " us in a frame, " + Idle(s));
		}
	}
}
