using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Threading; using System.Threading.Tasks; using MoonSharp.Interpreter;

public class H
{
	public string Mode; public int Count, FailAt; public List<Work> Works = new List<Work>(); public List<Action> Tcs = new List<Action>(); public List<string> Notes = new List<string>();
	public bool Async { get { return Mode != "sync"; } } public bool Done { get { return Mode == "done"; } } public bool Inline { get { return Mode == "async-inline"; } }
	public bool Planted() { return ++Count == FailAt; }
	public void CompleteAll() { Work[] w; Action[] t; lock (this) { w = Works.ToArray(); Works.Clear(); t = Tcs.ToArray(); Tcs.Clear(); } foreach (var x in w) x.Complete(); foreach (var x in t) x(); }
	public int Outstanding { get { lock (this) return Works.Count + Tcs.Count; } }
}
public class Work : ScriptAwaitable
{
	readonly H h; readonly Func<DynValue> result; volatile bool done; Action cont; int results, subs;
	public Work(H h, Func<DynValue> result) { this.h = h; this.result = result; if (h.Done) done = true; else if (!h.Inline) lock (h) h.Works.Add(this); }
	public override bool IsCompleted { get { return done; } }
	public override void OnCompleted(Action continuation) { if (Interlocked.Increment(ref subs) > 1) lock (h) h.Notes.Add("OnCompleted called twice on one work"); if (h.Inline) { done = true; continuation(); return; } bool now; lock (this) { now = done; if (!now) cont = continuation; } if (now) continuation(); }
	public void Complete() { Action c; lock (this) { done = true; c = cont; cont = null; } if (c != null) c(); }
	public override DynValue GetResult(Script script) { if (!done) lock (h) h.Notes.Add("GetResult before completion"); if (Interlocked.Increment(ref results) > 1) lock (h) h.Notes.Add("GetResult called twice on one work"); return result(); }
}
public class ObjS
{
	public H h; public ObjS(H h) { this.h = h; }
	void P() { if (h.Planted()) throw new ScriptRuntimeException("planted " + h.Count); }
	public double Double(double x) { P(); return x * 2; } public string Text(string s) { P(); return s + s; } public void Nothing() { P(); } public string Throw(string m) { P(); throw new ScriptRuntimeException(m); }
}
public class ObjA
{
	public H h; public ObjA(H h) { this.h = h; }
	Task<T> Make<T>(Func<T> f) { bool planted = h.Planted(); int n = h.Count; Func<T> g = () => { if (planted) throw new ScriptRuntimeException("planted " + n); return f(); };
		if (h.Done) { try { return Task.FromResult(g()); } catch (Exception e) { return Task.FromException<T>(e); } }
		var tcs = new TaskCompletionSource<T>(); lock (h) h.Tcs.Add(() => { try { tcs.SetResult(g()); } catch (Exception e) { tcs.SetException(e); } }); return tcs.Task; }
	public Task<double> Double(double x) { return Make(() => x * 2); } public Task<string> Text(string s) { return Make(() => s + s); } public Task Nothing() { return Make(() => 0); } public Task<string> Throw(string m) { return Make<string>(() => { throw new ScriptRuntimeException(m); }); }
}
static class P
{
	static string Sh(DynValue v) { if (v == null) return "null"; switch (v.Type) { case DataType.Tuple: return string.Join(",", v.Tuple.Select(Sh)); case DataType.Number: return "n:" + v.Number.ToString("R", System.Globalization.CultureInfo.InvariantCulture); case DataType.String: return "s:" + v.String; case DataType.Table: case DataType.Function: case DataType.ClrFunction: case DataType.UserData: case DataType.Thread: return v.Type.ToString(); case DataType.YieldRequest: return "YIELDREQUEST"; default: return v.ToPrintString(); } }
	static string Ex(Exception e) { while (e is AggregateException && e.InnerException != null) e = e.InnerException; var ie = e as InterpreterException; return "EX " + e.GetType().Name + ": " + (ie != null ? ie.DecoratedMessage : e.Message); }
	static object Get(object o, string n) { var t = o.GetType(); while (t != null) { var f = t.GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); if (f != null) return f.GetValue(o); var p = t.GetProperty(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); if (p != null) return p.GetValue(o, null); t = t.BaseType; } throw new Exception("no " + n); }
	static string Idle(Script s) { try { object p = Get(s, "m_MainProcessor"); return "v" + Get(Get(p, "m_ValueStack"), "Count") + " x" + Get(Get(p, "m_ExecutionStack"), "Count"); } catch (Exception e) { return "? " + e.Message; } }

	static Script Make(H h, out DynValue callbackFn)
	{
		var s = new Script(CoreModules.Preset_Complete); s.Options.DebugPrint = x => { };
		Func<Func<DynValue>, ScriptExecutionContext, DynValue> ret = (f, c) => { bool planted = h.Planted(); int n = h.Count; Func<DynValue> g = () => { if (planted) throw new ScriptRuntimeException("planted " + n); return f(); }; if (!h.Async) return g(); return c.Await(new Work(h, g)); };
		s.Globals["get"] = DynValue.NewCallback((c, a) => { DynValue[] vals = a.GetArray(); return ret(() => vals.Length == 1 ? vals[0] : DynValue.NewTuple(vals), c); });
		s.Globals["add"] = DynValue.NewCallback((c, a) => { double x = a[0].Number + a[1].Number; return ret(() => DynValue.NewNumber(x), c); });
		s.Globals["fail"] = DynValue.NewCallback((c, a) => { string m = a[0].CastToString(); return ret(() => { throw new ScriptRuntimeException(m); }, c); });
		s.Globals["callback"] = DynValue.NewCallback((c, a) => s.Call(a[0]));
		if (h.Async) s.Globals["o"] = new ObjA(h); else s.Globals["o"] = new ObjS(h);
		callbackFn = null; return s;
	}
	static int MaxCount;
	static string Run(string code, string mode, int failAt, int autoYield = 0)
	{
		var h = new H { Mode = mode, FailAt = failAt }; DynValue dummy; Script s = Make(h, out dummy); DynValue fn; try { fn = s.LoadString(code, null, "p"); } catch (Exception e) { return "LOAD " + Ex(e); }
		string r;
		try
		{
			if (mode == "sync" || mode == "done") r = Sh(s.Call(fn));
			else if (mode.StartsWith("manual"))
			{
				Coroutine co = s.CreateCoroutine(fn).Coroutine; if (autoYield > 0) co.AutoYieldCounter = autoYield;
				DynValue v = co.Resume(); int guard = 0;
				while (co.State == CoroutineState.ForceSuspended || co.Awaited != null)
				{
					if (++guard > 5000000) { r = "DRIVER GAVE UP"; goto done; }
					if (co.Awaited != null)
					{
						if (mode == "manual-early" && !co.Awaited.IsCompleted) { DynValue early = co.Resume(); if (co.Awaited == null || early.Type != DataType.YieldRequest) h.Notes.Add("a resume before completion did something: " + Sh(early)); }
						if (h.Outstanding == 0 && !co.Awaited.IsCompleted) { r = "WAITS FOR WORK NOBODY HOLDS"; goto done; }
						h.CompleteAll();
					}
					v = co.Resume();
				}
				r = Sh(v); if (co.State != CoroutineState.Dead) r += " [coroutine " + co.State + "]";
			}
			else
			{
				Task<DynValue> t = s.CallAsync(fn);
				if (mode == "async-pool") { var pump = Task.Run(() => { while (!t.IsCompleted) { h.CompleteAll(); Thread.Yield(); } }); if (!t.Wait(20000)) { r = "CALLASYNC NEVER COMPLETED"; goto done; } pump.Wait(1000); }
				else { int guard = 0; while (!t.IsCompleted) { if (++guard > 5000000 || (h.Outstanding == 0 && !t.IsCompleted && guard > 3)) { r = "CALLASYNC WAITS FOR WORK NOBODY HOLDS"; goto done; } h.CompleteAll(); } }
				r = Sh(t.GetAwaiter().GetResult());
			}
		}
		catch (Exception e) { r = Ex(e); }
		done:
		if (h.Count > MaxCount) MaxCount = h.Count; LastCount = h.Count;
		string idle = Idle(s); if (idle != "v0 x0") r += " [STACK " + idle + "]"; if (h.Notes.Count > 0) r += " [NOTES " + string.Join("; ", h.Notes.Distinct()) + "]";
		return r;
	}
	static int LastCount;
	static int Main(string[] argv)
	{
		if (Environment.GetEnvironmentVariable("LUA") == "5.2") Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52; Script.DefaultOptions.RegisterVm = Environment.GetEnvironmentVariable("REGISTER_VM") == "1"; 
		UserData.RegisterType<ObjA>(); UserData.RegisterType<ObjS>(); UserData.RegisterType<H>();
		string[] progs = System.IO.File.ReadAllText(argv[0]).Split(new[] { "\n----\n" }, StringSplitOptions.None).Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
		bool boundary = argv.Length > 1 && argv[1] == "boundary"; int bad = 0, runs = 0; var modes = new[] { "done", "manual", "manual-early", "async", "async-inline", "async-pool" };
		for (int i = 0; i < progs.Length; i++)
		{
			string want = Run(progs[i], "sync", 0); int calls = LastCount; Console.WriteLine("p" + (i + 1) + " sync (" + calls + " calls): " + (want.Length > 150 ? want.Substring(0, 150) : want));
			Action<string, string, string> check = (label, exp, got) => { runs++; if (boundary) { Console.WriteLine("   " + label + ": " + (got.Length > 230 ? got.Substring(0, 230) : got)); return; } if (exp != got) { bad++; Console.WriteLine("   DIFF " + label + "\n      want " + exp + "\n      got  " + got); } };
			foreach (string m in modes) check(m, want, Run(progs[i], m, 0));
			if (boundary) continue;
			foreach (int k in new[] { 1, 2, 3, 7 }) { check("manual autoyield " + k, want, Run(progs[i], "manual", 0, k)); check("manual-early autoyield " + k, want, Run(progs[i], "manual-early", 0, k)); }
			for (int k = 1; k <= Math.Min(calls, 40); k++) { string w = Run(progs[i], "sync", k); foreach (string m in new[] { "done", "manual", "async", "async-inline", "async-pool" }) check(m + " fail at " + k, w, Run(progs[i], m, k)); check("manual autoyield 2 fail at " + k, w, Run(progs[i], "manual", k, 2)); }
		}
		Console.WriteLine(progs.Length + " programs, " + runs + " async runs compared, " + bad + " differ"); return bad == 0 ? 0 : 1;
	}
}
