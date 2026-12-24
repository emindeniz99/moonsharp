// Design review probe 1: what a C# host meets with default options.
// Build: a net8.0 console project that references the netstandard2.0 Release MoonSharp.Interpreter.dll.
// Run with no argument for the table of results; "exit" shows that os.exit of a default Script ends the host.
// Results on this batch are quoted in FINDINGS.md (section 1).
using System;
using System.Threading;
using System.Threading.Tasks;
using MoonSharp.Interpreter;

public class Player { public string Name = "bob"; public int Hp { get; set; } = 3; public Player Other() => new Player(); public System.IO.FileInfo F() => new System.IO.FileInfo("/etc/passwd"); public object Obj() => new System.Text.StringBuilder(); }

static class P {
  static void T(string name, Action a) { try { Console.Write("[" + name + "] "); a(); Console.WriteLine(); } catch (Exception e) { Console.WriteLine("EXC " + e.GetType().Name + ": " + e.Message); } }
  static void Main(string[] argv) {
    if (argv.Length > 0 && argv[0] == "exit") { new Script().DoString("os.exit(7)"); Console.WriteLine("survived"); return; }
    if (argv.Length > 0 && argv[0] == "hang") { new Script().DoString("while true do end"); return; }
    if (argv.Length > 0 && argv[0] == "mem") { var s0 = new Script(); s0.DoString("local s = string.rep('x', 1024*1024) local t = {} for i=1,100000 do t[i] = s .. i end"); Console.WriteLine("survived mem"); return; }
    T("readme sample", () => Console.Write(Script.RunString("function fact(n) if n==0 then return 1 else return n*fact(n-1) end end return fact(5)").Number));
    T("version", () => Console.Write(Script.VERSION + " asm=" + typeof(Script).Assembly.GetName().Version + " " + typeof(Script).Assembly.GetName().Name));
    T("DoString empty result", () => { var r = new Script().DoString(""); Console.Write((r == null ? "null" : r.Type.ToString()) + " isnil=" + r?.IsNil()); });
    T("Globals.Get missing", () => { var s = new Script(); var r = s.Globals.Get("nope"); var r2 = s.Globals.RawGet("nope"); Console.Write($"Get={r?.Type} RawGet={(r2==null?"null":r2.Type.ToString())} indexer={(s.Globals["nope"]==null?"null":"obj")}"); });
    T("Assign on VM value", () => { var s = new Script(); var v = s.DoString("return {1,2}"); v.Assign(DynValue.NewNumber(1)); });
    T("table Get identity", () => { var s = new Script(); s.DoString("t={x=5000.5, s='a'}"); var t = s.Globals.Get("t").Table; Console.Write(ReferenceEquals(t.Get("x"), t.Get("x")) + " eq=" + t.Get("x").Equals(t.Get("x")) + " ==:" + (t.Get("x") == t.Get("x"))); });
    T("store writable then Assign", () => { var s = new Script(); var v = DynValue.NewNumber(1); s.Globals["v"] = v; v.Assign(DynValue.NewNumber(2)); Console.Write(s.DoString("return v").Number); });
    T("runtime error", () => { var s = new Script(); try { s.DoString("local t = nil\nprint(t.x)", null, "main.lua"); } catch (ScriptRuntimeException e) { Console.Write("Message=" + e.Message + " | Decorated=" + e.DecoratedMessage + " | type=" + e.GetType().Name + " | stack=" + (e.CallStack?.Count)); } });
    T("runtime error lua loc", () => { var s = new Script(); s.Options.UseLuaErrorLocations = true; try { s.DoString("local t = nil\nprint(t.x)", null, "main.lua"); } catch (ScriptRuntimeException e) { Console.Write("Decorated=" + e.DecoratedMessage); } });
    T("syntax error", () => { var s = new Script(); try { s.DoString("x = = 1"); } catch (InterpreterException e) { Console.Write(e.GetType().Name + " " + e.DecoratedMessage); } });
    T("error() table", () => { var s = new Script(); try { s.DoString("error({code=5})"); } catch (ScriptRuntimeException e) { Console.Write(e.Message + " | " + e.DecoratedMessage + " | " + e.GetType().GetProperty("ErrorValue")?.GetValue(e)); } });
    T("clr exception in callback", () => { var s = new Script(); s.Globals["f"] = (Action)(() => throw new InvalidOperationException("boom")); try { s.DoString("f()"); } catch (Exception e) { Console.Write(e.GetType().Name + ": " + e.Message); } });
    T("clr exception pcall", () => { var s = new Script(); s.Globals["f"] = (Action)(() => throw new InvalidOperationException("boom")); Console.Write(s.DoString("return tostring(select(2, pcall(f)))").String); });
    T("stack overflow", () => { var s = new Script(); try { s.DoString("local function f() return 1 + f() end f()"); } catch (Exception e) { Console.Write(e.GetType().Name + ": " + e.Message.Substring(0, Math.Min(80, e.Message.Length))); } Console.Write(" then: " + s.DoString("return 1").Number); });
    T("interrupt", () => { var s = new Script(); s.Options.InterruptHandler = n => n > 1000000; try { s.DoString("while true do end"); } catch (Exception e) { Console.Write(e.GetType().Name + ": " + e.Message + " isScriptRuntime=" + (e is ScriptRuntimeException) + " isInterp=" + (e is InterpreterException)); } Console.Write(" then: " + s.DoString("return 1").Number); });
    T("interrupt in pcall loop", () => { var s = new Script(); s.Options.InterruptHandler = n => n > 1000000; try { s.DoString("while true do pcall(function() while true do end end) end"); } catch (Exception e) { Console.Write(e.GetType().Name); } });
    T("unregistered type", () => { var s = new Script(); s.Globals["p"] = new Player(); });
    T("registered", () => { UserData.RegisterType<Player>(); var s = new Script(); s.Globals["p"] = new Player(); Console.Write(s.DoString("return p.Name .. p.Hp .. p.name .. tostring(p.hp)").String); 
        try { s.DoString("return p:Other():F()"); } catch (Exception e) { Console.Write(" | F: " + e.Message); }
        try { s.DoString("return p:Obj()"); } catch (Exception e) { Console.Write(" | Obj: " + e.Message); }
        try { Console.Write(" | GetType: " + s.DoString("return tostring(p:GetType())").String); } catch (Exception e) { Console.Write(" | GetType: " + e.Message); }
        try { Console.Write(" | missing: " + s.DoString("return tostring(p.Nope)").String); } catch (Exception e) { Console.Write(" | missing: " + e.Message); }
    });
    T("threads", () => { var s = new Script(); s.DoString("function spin(n) local x=0 for i=1,n do x=x+i end return x end"); Exception ex = null; var t1 = new Thread(() => { try { s.Call(s.Globals["spin"], 30000000); } catch (Exception e) { ex = e; } }); t1.Start(); Thread.Sleep(30); try { s.Call(s.Globals["spin"], 10); Console.Write("second call ok"); } catch (Exception e) { Console.Write("2nd: " + e.GetType().Name + ": " + e.Message); } t1.Join(); Console.Write(" first: " + ex?.Message); });
    T("two scripts two threads", () => { Parallel.For(0, 8, i => { var s = new Script(); UserData.RegisterType<Player>(); s.Globals["p"] = new Player(); s.DoString("local x=0 for i=1,200000 do x=x+p.Hp end return x"); }); Console.Write("ok"); });
    T("coroutine from C#", () => { var s = new Script(); s.DoString("function gen() for i=1,3 do coroutine.yield(i) end return 'done' end"); var co = s.CreateCoroutine(s.Globals.Get("gen")); foreach (var v in co.Coroutine.AsTypedEnumerable()) Console.Write(v + ","); Console.Write(" state=" + co.Coroutine.State); });
    T("AutoYieldCounter", () => { var s = new Script(); s.DoString("function spin() while true do end end"); var co = s.CreateCoroutine(s.Globals.Get("spin")); co.Coroutine.AutoYieldCounter = 1000; var r = co.Coroutine.Resume(); Console.Write(r.Type + " state=" + co.Coroutine.State); });
    T("print default", () => { new Script().DoString("print('hello', 1)"); });
    T("chunk growth", () => { var s = new Script(); long b = GC.GetTotalMemory(true); for (int i = 0; i < 20000; i++) s.DoString("local a = " + i + " return a + 1"); long a = GC.GetTotalMemory(true); Console.Write($"20000 DoString: +{(a - b) / 1024} KB, SourceCodeCount={s.SourceCodeCount}"); });
    T("sandbox presets", () => { foreach (var m in new[] { CoreModules.Preset_HardSandbox, CoreModules.Preset_SoftSandbox, CoreModules.Preset_Default, CoreModules.Preset_Complete }) { var s = new Script(m); Console.Write($"\n   {m}: " + s.DoString("local n={} for k in pairs(_G) do n[#n+1]=k end table.sort(n) return table.concat(n,' ')").String); } });
    T("soft sandbox load", () => { var s = new Script(CoreModules.Preset_SoftSandbox); Console.Write(s.DoString("return tostring(load) .. ' ' .. tostring(require) .. ' ' .. tostring(dofile) .. ' ' .. tostring(string.dump) .. ' ' .. tostring(dynamic and dynamic.eval)").String); });
    T("null arg", () => { var s = new Script(); s.Globals["f"] = (Func<string, string>)(x => x == null ? "null" : x); Console.Write(s.DoString("return f(nil) .. f()").String); });
    T("DynValue null compare", () => { var s = new Script(); DynValue v = s.Globals.Get("x"); Console.Write((v == null) + " " + v.IsNil() + " " + (v == DynValue.Nil) + " " + v.Equals(DynValue.Nil)); });
    T("number to int", () => { var s = new Script(); s.Globals["f"] = (Func<int, int>)(x => x); Console.Write(s.DoString("return f(1.7)").Number + " " + s.DoString("return f(1e20)").Number); });
    T("Script disposal", () => Console.Write("IDisposable=" + typeof(IDisposable).IsAssignableFrom(typeof(Script))));
  }
}
