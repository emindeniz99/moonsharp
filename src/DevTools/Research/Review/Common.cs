using System;
using MoonSharp.Interpreter;
public static class H {
  public static readonly InteropAccessMode[] Modes = { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized, InteropAccessMode.Preoptimized };
  public static string Run(Func<string> f) {
    try { return f(); }
    catch (InterpreterException e) { return "ERR<" + e.GetType().Name + ":" + e.Message + (e.InnerException!=null ? " inner=" + e.InnerException.GetType().Name : "") + ">"; }
    catch (Exception e) { return "HOSTEXC<" + e.GetType().Name + ":" + e.Message + ">"; }
  }
  public static string S(DynValue v) { return v == null ? "<null>" : v.Type + ":" + v.ToPrintString(); }
}
