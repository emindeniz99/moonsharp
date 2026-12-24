using System; using System.IO; using System.Runtime.InteropServices; using System.Threading; using MoonSharp.Interpreter;
static class P {
  struct TS { public long s, n; }
  [DllImport("libc")] static extern int clock_gettime(int c, out TS t);
  static void Main(string[] a) {
    var s = new Script(CoreModules.Preset_Complete);
    ((Table)s.Globals["os"])["clock"] = (Func<double>)(() => { clock_gettime(3, out TS t); return t.s + t.n * 1e-9; });
    s.Globals["PAUSE"] = (Action)(() => Thread.Sleep(400));
    if (a.Length > 1 && a[1] == "dbg") s.AttachDebugger(new Idle()); else if (a.Length > 1) { long lim = long.Parse(a[1]); s.Options.InterruptHandler = n => n >= lim; }
    s.DoString(File.ReadAllText(a[0]));
  }
}
// An attached debugger that never stops, as an editor without breakpoints.
sealed class Idle : MoonSharp.Interpreter.Debugging.IDebugger {
  public MoonSharp.Interpreter.Debugging.DebuggerCaps GetDebuggerCaps() => MoonSharp.Interpreter.Debugging.DebuggerCaps.CanDebugSourceCode | MoonSharp.Interpreter.Debugging.DebuggerCaps.HasLineBasedBreakpoints;
  public void SetDebugService(MoonSharp.Interpreter.Debugging.DebugService d) { }
  public void SetSourceCode(MoonSharp.Interpreter.Debugging.SourceCode s) { }
  public void SetByteCode(string[] b) { }
  public bool IsPauseRequested() => false;
  public bool SignalRuntimeException(ScriptRuntimeException e) => false;
  public void SignalExecutionEnded() { }
  public void Update(MoonSharp.Interpreter.Debugging.WatchType w, System.Collections.Generic.IEnumerable<MoonSharp.Interpreter.Debugging.WatchItem> i, int f) { }
  public System.Collections.Generic.List<DynamicExpression> GetWatchItems() => new System.Collections.Generic.List<DynamicExpression>();
  public void RefreshBreakpoints(System.Collections.Generic.IEnumerable<MoonSharp.Interpreter.Debugging.SourceRef> r) { }
  public MoonSharp.Interpreter.Debugging.DebuggerAction GetAction(int ip, MoonSharp.Interpreter.Debugging.SourceRef s) => new MoonSharp.Interpreter.Debugging.DebuggerAction { Action = MoonSharp.Interpreter.Debugging.DebuggerAction.ActionType.Run };
}
