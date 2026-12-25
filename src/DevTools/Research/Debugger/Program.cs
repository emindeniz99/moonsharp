// A host with a debug server that reads commands from its input, so a test sees when the process ends or hangs.
// See README.md.
using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using System.Text; using System.Threading;
using MoonSharp.Interpreter; using MoonSharp.VsCodeDebugger; using MoonSharp.RemoteDebugger;
[MoonSharpUserData] public class Evil { public int Good = 1; public int Bad { get { throw new InvalidOperationException("bad property"); } } public override string ToString() { throw new InvalidOperationException("bad ToString"); } }
[MoonSharpUserData] public class Fine { public int A = 1; public string B { get { return "b"; } } public override string ToString() { return "fine!"; } }
[MoonSharpUserData] public class Luaish { public DynValue F; public override string ToString() { return F.Function.Call().CastToString(); } }
static class P {
  static object o = new object();
  static void Say(string s) { lock (o) { Console.Out.WriteLine(s.Replace("\n", "\\n")); Console.Out.Flush(); } }
  static string Dec(string b) { return b == "-" ? null : Encoding.UTF8.GetString(Convert.FromBase64String(b)); }
  // TRAPS=1: breakpoints as traps in register code (docs/research/2026-12-24-debugger-registers.md). Not as NativeAOT code.
  static void Traps(Script s) {
    var f = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
    object processor = typeof(Script).GetField("m_MainProcessor", f).GetValue(s);
    object context = processor.GetType().GetField("m_Debug", f).GetValue(processor);
    context.GetType().GetField("RegisterTraps").SetValue(context, true);
  }
  static void Main(string[] a) {
    UserData.RegisterAssembly(typeof(P).Assembly);
    // REGVM=1: the register engine, where the library has one (cost.py).
    if (Environment.GetEnvironmentVariable("REGVM") == "1") typeof(ScriptOptions).GetProperty("RegisterVm").SetValue(Script.DefaultOptions, true);
    MoonSharpVsCodeDebugServer srv = null; RemoteDebuggerService rem = null; var scripts = new Dictionary<string, Script>(); int n = 0;
    CultureInfo culture = null;
    string line;
    while ((line = Console.In.ReadLine()) != null) {
      string[] p = line.Split(' ');
      try {
        switch (p[0]) {
          case "culture": culture = new CultureInfo(p[1]); Thread.CurrentThread.CurrentCulture = culture; Thread.CurrentThread.CurrentUICulture = culture; CultureInfo.DefaultThreadCurrentCulture = culture; Say("OK"); break;
          case "server": srv = new MoonSharpVsCodeDebugServer(p.Length > 1 ? int.Parse(p[1]) : 0); srv.Logger = s => Say("LOG " + s); Say("OK"); break;
          case "start": srv.Start(); Say("PORT " + srv.Port); break;
          case "dispose": srv.Dispose(); Say("OK"); break;
          case "new": { var s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua52); string id = p[1]; scripts[id] = s;
            if (Environment.GetEnvironmentVariable("TRAPS") == "1") Traps(s);
            s.Options.DebugPrint = t => Say("PRINT " + id + " " + t);
            s.Globals["Evil"] = (Func<Evil>)(() => new Evil()); s.Globals["Fine"] = (Func<Fine>)(() => new Fine());
            s.Globals["Luaish"] = (Func<DynValue, Luaish>)(f => new Luaish { F = f });
            s.Globals["cs_call"] = DynValue.NewCallback((c, x) => c.GetScript().Call(x[0], x.GetArray(1)), "cs_call");
            s.Globals["cs_err"] = DynValue.NewCallback((c, x) => { throw new ScriptRuntimeException("cs error"); }, "cs_err");
            s.Globals["cs_clr"] = DynValue.NewCallback((c, x) => { throw new InvalidOperationException("clr error"); }, "cs_clr");
            s.Globals["cs_sleep"] = DynValue.NewCallback((c, x) => { Thread.Sleep((int)x[0].Number); return DynValue.Nil; }, "cs_sleep");
            Say("OK"); break; }
          case "attach": srv.AttachToScript(scripts[p[1]], p.Length > 2 ? p[2] : "s" + p[1]); Say("OK"); break;
          case "detach": srv.Detach(scripts[p[1]]); Say("OK"); break;
          case "replace": srv.ReplaceAttachedScript(scripts[p[1]], scripts[p[2]]); Say("OK"); break;
          case "pause": srv.RequestPause(scripts[p[1]]); Say("OK"); break;
          case "enable": scripts[p[1]].DebuggerEnabled = p[2] == "1"; Say("OK"); break;
          case "remote": rem = new RemoteDebuggerService(new RemoteDebuggerOptions { NetworkOptions = MoonSharp.RemoteDebugger.Network.Utf8TcpServerOptions.LocalHostOnly | MoonSharp.RemoteDebugger.Network.Utf8TcpServerOptions.SingleClientOnly, HttpPort = p[1] == "-" ? (int?)null : int.Parse(p[1]), RpcPortBase = int.Parse(p[2]) }); Say("OK"); break;
          case "rattach": rem.Attach(scripts[p[1]], "r" + p[1], p.Length > 2); Say("OK"); break;
          case "rdispose": rem.Dispose(); Say("OK"); break;
          case "gc": GC.Collect(); GC.WaitForPendingFinalizers(); Say("OK " + GC.GetTotalMemory(true)); break;
          case "limit": { long lim = long.Parse(p[2]); scripts[p[1]].Options.InterruptHandler = c => c > lim; Say("OK"); break; }
          case "run": case "call": case "resume": case "load": { // run id name code64 | call id func
            string cmd = p[0]; int k = ++n; var s = scripts[p[1]]; string x = p[2]; string code = p.Length > 3 ? Dec(p[3]) : null;
            Say("JOB " + k);
            var t = new Thread(() => { string r; try {
                if (culture != null) Thread.CurrentThread.CurrentCulture = culture;
                DynValue v = cmd == "run" ? s.DoString(code, null, Dec(x)) : cmd == "load" ? s.LoadString(code, null, Dec(x)) : cmd == "call" ? s.Call(s.Globals.Get(x)) : s.CreateCoroutine(s.Globals.Get(x)).Coroutine.Resume();
                r = "OK " + v.ToPrintString(); }
              catch (InterpreterException e) { r = "ERR " + e.DecoratedMessage; } catch (Exception e) { r = "CLR " + e.GetType().Name + " " + e.Message + " " + e.StackTrace; }
              Say("DONE " + k + " " + r); }, 16 << 20) { IsBackground = true, Name = "script" + k }; t.Start(); break; }
          case "quit": Say("BYE"); return;
          default: Say("WHAT"); break;
        }
      } catch (Exception e) { Say("FAIL " + e.GetType().Name + " " + e.Message + " " + e.StackTrace); }
    }
  }
}
