using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Threading; using System.Threading.Tasks; using MoonSharp.Interpreter;
public class Src : System.Threading.Tasks.Sources.IValueTaskSource<int>
{
	System.Threading.Tasks.Sources.ManualResetValueTaskSourceCore<int> core; public int Results, Errors; public short Version { get { return core.Version; } }
	public int GetResult(short token) { Results++; try { int r = core.GetResult(token); core.Reset(); return r; } catch { Errors++; throw; } }
	public System.Threading.Tasks.Sources.ValueTaskSourceStatus GetStatus(short token) { try { return core.GetStatus(token); } catch { Errors++; throw; } }
	public void OnCompleted(Action<object> c, object st, short token, System.Threading.Tasks.Sources.ValueTaskSourceOnCompletedFlags f) { try { core.OnCompleted(c, st, token, f); } catch { Errors++; throw; } }
	public void Set(int v) { core.SetResult(v); }
}
public class Vt { public Src Src = new Src(); int n; bool open; public ValueTask<int> Next() { open = true; return new ValueTask<int>(Src, Src.Version); } public void Complete() { if (open) { open = false; Src.Set(++n * 10); } } }
static class P
{
	static string Sh(DynValue v) { if (v == null) return "null"; switch (v.Type) { case DataType.Tuple: return string.Join(",", v.Tuple.Select(Sh)); case DataType.YieldRequest: return "YIELDREQUEST"; case DataType.String: return "s:" + (v.String.Length > 60 ? v.String.Length + " chars" : v.String); default: return v.ToPrintString(); } }
	static string Ex(Exception e) { while (e is AggregateException && e.InnerException != null) e = e.InnerException; var ie = e as InterpreterException; string m = ie != null ? (ie.DecoratedMessage ?? "(DecoratedMessage null) " + ie.Message) : e.Message; return "EX " + e.GetType().Name + ": " + (m != null && m.Length > 200 ? m.Substring(0, 200) : m); }
	static object Get(object o, string n) { var t = o.GetType(); while (t != null) { var f = t.GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); if (f != null) return f.GetValue(o); var p = t.GetProperty(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); if (p != null) return p.GetValue(o, null); t = t.BaseType; } throw new Exception("no " + n); }
	static string Idle(Script s) { object p = Get(s, "m_MainProcessor"); return "v" + Get(Get(p, "m_ValueStack"), "Count") + " x" + Get(Get(p, "m_ExecutionStack"), "Count"); }
	static List<TaskCompletionSource<DynValue>> pending = new List<TaskCompletionSource<DynValue>>();
	static Script Make()
	{
		var s = new Script(CoreModules.Preset_Complete); pending.Clear();
		s.Globals["get"] = DynValue.NewCallback((c, a) => { var tcs = new TaskCompletionSource<DynValue>(); var v = a.Count == 1 ? a[0] : DynValue.NewTuple(a.GetArray()); pending.Add(tcs); tcs.Task.ContinueWith(_ => { }); held[tcs] = v; return c.Await(ScriptAwaitable.FromTask(tcs.Task)); });
		s.Globals["big"] = DynValue.NewCallback((c, a) => { var tcs = new TaskCompletionSource<DynValue>(); pending.Add(tcs); held[tcs] = null; bigSize[tcs] = (int)a[0].Number; return c.Await(ScriptAwaitable.FromTask(tcs.Task)); });
		// a callback that calls a Lua function by a tail call, with a continuation and an error handler that themselves wait
		s.Globals["tail"] = DynValue.NewCallback((c, a) => DynValue.NewTailCallReq(new TailCallData { Function = a[0], Args = a.GetArray(1),
			Continuation = new CallbackFunction((c2, a2) => { var tcs = new TaskCompletionSource<DynValue>(); pending.Add(tcs); held[tcs] = DynValue.NewString("continued:" + string.Join(",", a2.GetArray().Select(Sh))); return c2.Await(ScriptAwaitable.FromTask(tcs.Task)); }, "cont"),
			ErrorHandler = new CallbackFunction((c2, a2) => { var tcs = new TaskCompletionSource<DynValue>(); pending.Add(tcs); held[tcs] = DynValue.NewString("handled:" + string.Join(",", a2.GetArray().Select(Sh))); return c2.Await(ScriptAwaitable.FromTask(tcs.Task)); }, "eh") }));
		s.Globals["tailplain"] = DynValue.NewCallback((c, a) => DynValue.NewTailCallReq(new TailCallData { Function = a[0], Args = a.GetArray(1), Continuation = new CallbackFunction((c2, a2) => DynValue.NewString("continued:" + string.Join(",", a2.GetArray().Select(Sh))), "cont"), ErrorHandler = new CallbackFunction((c2, a2) => DynValue.NewString("handled:" + string.Join(",", a2.GetArray().Select(Sh))), "eh") }));
		return s;
	}
	static Dictionary<object, DynValue> held = new Dictionary<object, DynValue>(); static Dictionary<object, int> bigSize = new Dictionary<object, int>();
	static bool Step() { if (pending.Count == 0) return false; var t = pending[0]; pending.RemoveAt(0); DynValue v = held[t]; if (v == null) v = DynValue.NewString(new string('x', bigSize[t])); t.SetResult(v); return true; }
	static string Drive(Script s, Task<DynValue> t) { int g = 0; while (!t.IsCompleted) { if (!Step() && ++g > 1000) return "NEVER COMPLETES (nothing pending)"; } try { return Sh(t.GetAwaiter().GetResult()); } catch (Exception e) { return Ex(e); } }
	static void Case(string name, Func<Script, string> f) { Script s = Make(); string r; try { r = f(s); } catch (Exception e) { r = "THROWN " + Ex(e); } string idle; try { idle = Idle(s); } catch (Exception e) { idle = "? " + e.Message; } string again; try { again = Sh(s.DoString("return 1 + 1")); } catch (Exception e) { again = Ex(e); } Console.WriteLine(name + "\n    " + r + "   [stack " + idle + ", then 1+1 = " + again + "]"); }
	static string Async(Script s, string code) { return Drive(s, s.DoStringAsync(code)); }
	static int Main()
	{
		if (Environment.GetEnvironmentVariable("LUA") == "5.2") Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52; Script.DefaultOptions.RegisterVm = Environment.GetEnvironmentVariable("REGISTER_VM") == "1"; 
		Console.WriteLine("== tail calls from a callback (point 4)");
		Case("tailplain, inner waits", s => Async(s, "return tailplain(function(a) return get(a) + 1 end, 41)"));
		Case("tailplain, inner waits then fails", s => Async(s, "return tailplain(function(a) local x = get(a) error('boom ' .. x) end, 41)"));
		Case("tail, continuation waits", s => Async(s, "return tail(function(a) return a + 1 end, 41)"));
		Case("tail, inner waits and continuation waits", s => Async(s, "return tail(function(a) return get(a) + 1 end, 41)"));
		Case("tail, inner fails, error handler waits", s => Async(s, "return tail(function(a) error('boom') end, 41)"));
		Case("tail, inner waits then fails, error handler waits", s => Async(s, "return tail(function(a) local x = get(a) error('boom ' .. x) end, 41)"));
		Case("tail inside pcall, handler waits, then more code", s => Async(s, "local ok, v = pcall(tail, function() error('boom') end) return ok, v, get('after')"));
		Case("the same without waiting anywhere, plain Call", s => Sh(s.DoString("return tailplain(function(a) error('boom') end, 41)")));
		Case("xpcall whose message handler waits", s => Async(s, "return xpcall(function() error('e') end, function(m) return 'h:' .. get('x') end)"));
		Case("xpcall message handler waits, plain function inside", s => Async(s, "return xpcall(function() local t = nil; return t.x end, function(m) return get('waited in handler') end)"));
		Case("pcall(tail, failing): what the script gets", s => Async(s, "local ok, v = pcall(tail, function() error('boom') end) return ok, type(v), tostring(v), get('after')"));
		Case("pcall(tail, ok function): continuation waits", s => Async(s, "local ok, v = pcall(tail, function() return 7 end) return ok, type(v), tostring(v), get('after')"));
		Case("pcall(tailplain, failing), nothing waits", s => Async(s, "local ok, v = pcall(tailplain, function() error('boom') end) return ok, type(v), tostring(v)"));
		Case("pcall(function() return tail(failing) end)", s => Async(s, "local ok, v = pcall(function() return tail(function() error('boom') end) end) return ok, type(v), tostring(v), get('after')"));
		Case("pooled ValueTask source, CallAsync", s => { UserData.RegisterType<Vt>(); var o = new Vt(); s.Globals["vt"] = o; Task<DynValue> t = s.DoStringAsync("local a = vt:Next() local b = vt:Next() local c = vt:Next() return a, b, c"); int g = 0; while (!t.IsCompleted && ++g < 100) o.Complete(); string r; try { r = Sh(t.GetAwaiter().GetResult()); } catch (Exception e) { r = Ex(e); } return r + (t.IsCompleted ? "" : " NOT COMPLETED") + ", GetResult calls " + o.Src.Results + ", errors " + o.Src.Errors; });
		Case("pooled ValueTask source, host loop with early resumes", s => { UserData.RegisterType<Vt>(); var o = new Vt(); s.Globals["vt"] = o; Coroutine co = s.CreateCoroutine(s.LoadString("local a = vt:Next() local b = vt:Next() return a, b")).Coroutine; DynValue v = co.Resume(); int g = 0; while (co.Awaited != null && ++g < 100) { co.Resume(); co.Resume(); o.Complete(); v = co.Resume(); } return Sh(v) + " " + co.State + ", GetResult calls " + o.Src.Results + ", errors " + o.Src.Errors; });
		Console.WriteLine("== memory limit (point 9)");
		Case("result of a wait exceeds the limit", s => { s.MemoryLimit = 4 << 20; string r = Async(s, "local keep = {} for i = 1, 10 do keep[i] = big(1000000) end return #keep"); return r + ", measured " + (s.MeasureMemory() >> 10) + " KB"; });
		Case("the same in pcall", s => { s.MemoryLimit = 4 << 20; string r = Async(s, "local keep = {} local ok, e = pcall(function() for i = 1, 10 do keep[i] = big(1000000) end end) return ok, e, #keep"); return r + ", measured " + (s.MeasureMemory() >> 10) + " KB"; });
		Case("the same without a wait (sync callback)", s => { s.MemoryLimit = 4 << 20; s.Globals["big"] = DynValue.NewCallback((c, a) => DynValue.NewString(new string('x', (int)a[0].Number))); string r; try { r = Sh(s.DoString("local keep = {} local ok, e = pcall(function() for i = 1, 10 do keep[i] = big(1000000) end end) return ok, e, #keep")); } catch (Exception e) { r = Ex(e); } return r + ", measured " + (s.MeasureMemory() >> 10) + " KB"; });
		Console.WriteLine("== abandon, cancel, misuse");
		Case("abandon while waiting three levels deep, with pcall and a coroutine", s => { DynValue f = s.DoString("return function() return pcall(function() local co = coroutine.wrap(function() return get(1) end) return co() end) end"); Coroutine co = s.CreateCoroutine(f).Coroutine; DynValue v = co.Resume(); string a = Sh(v) + " awaited " + (co.Awaited != null); co.Abandon(); string st = co.State.ToString(); Step(); string after; try { after = Sh(co.Resume()); } catch (Exception e) { after = Ex(e); } return a + ", abandoned -> " + st + ", awaited " + (co.Awaited != null) + ", resume: " + after; });
		Case("1000 abandoned waits, memory", s => { DynValue f = s.DoString("return function() local t = {} for i = 1, 100 do t[i] = i end return get(t) end"); long before = s.MeasureMemory(); for (int i = 0; i < 1000; i++) { Coroutine co = s.CreateCoroutine(f).Coroutine; co.Resume(); co.Abandon(); pending.Clear(); held.Clear(); } GC.Collect(); return "measured " + before + " -> " + s.MeasureMemory(); });
		Case("cancel while waiting, then late result", s => { var cts = new CancellationTokenSource(); Task<DynValue> t = s.DoStringAsync("local ok, e = pcall(get, 1) return 'ran after cancel'", null, null, cts.Token); cts.Cancel(); string r; try { r = Sh(t.GetAwaiter().GetResult()); } catch (Exception e) { r = Ex(e); } Step(); return r + ", task " + t.Status; });
		Case("cancel before the call", s => { var cts = new CancellationTokenSource(); cts.Cancel(); Task<DynValue> t = s.DoStringAsync("ran = true return 1", null, null, cts.Token); string r; try { r = Sh(t.GetAwaiter().GetResult()); } catch (Exception e) { r = Ex(e); } return r + ", ran = " + Sh(s.Globals.Get("ran")); });
		Case("host resumes by hand a coroutine that waits and is not complete (10 times)", s => { DynValue f = s.DoString("return function() return get(5) + 1 end"); Coroutine co = s.CreateCoroutine(f).Coroutine; co.Resume(); for (int i = 0; i < 10; i++) co.Resume(); Step(); return Sh(co.Resume()) + " " + co.State; });
		Case("host passes arguments to the resume of a wait", s => { DynValue f = s.DoString("return function() return get(5) end"); Coroutine co = s.CreateCoroutine(f).Coroutine; co.Resume(); Step(); return Sh(co.Resume(DynValue.NewNumber(99))) + " " + co.State; });
		Case("plain Call of a function that waits, then the script again", s => { string r; try { r = Sh(s.DoString("return get(1)")); } catch (Exception e) { r = Ex(e); } return r; });
		Case("plain Call, wait inside pcall", s => { string r; try { r = Sh(s.DoString("return pcall(get, 1)")); } catch (Exception e) { r = Ex(e); } return r; });
		Case("two CallAsync interleaved on one script", s => { DynValue f = s.DoString("n = 0 return function(tag) local a = get(tag .. 1) n = n + 1 local b = get(tag .. 2) n = n + 1 return a .. b .. n end"); Task<DynValue> t1 = s.CallAsync(f, "x"); Task<DynValue> t2 = s.CallAsync(f, "y"); var p = pending.ToList(); pending.Clear(); p[1].SetResult(held[p[1]]); p[0].SetResult(held[p[0]]); var q = pending.ToList(); pending.Clear(); q[1].SetResult(held[q[1]]); q[0].SetResult(held[q[0]]); return Sh(t1.Result) + " | " + Sh(t2.Result); });
		Case("CallAsync started from inside a callback of a running script", s => { s.Globals["nested"] = DynValue.NewCallback((c, a) => { Task<DynValue> t = s.CallAsync(a[0]); return DynValue.NewString("nested task " + t.Status); }); return Async(s, "local r = nested(function() return get('inner') end) return r, get('outer')"); });
		Case("deep recursion that waits at the bottom (depth 5000)", s => Async(s, "local function f(n) if n == 0 then return get(0) end return 1 + f(n - 1) end return f(5000)"));
		Case("100000 waits in one call", s => Async(s, "local s = 0 for i = 1, 100000 do s = s + get(1) end return s"));
		return 0;
	}
}
