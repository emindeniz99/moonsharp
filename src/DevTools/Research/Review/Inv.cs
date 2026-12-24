using System;
using System.Reflection;
using System.Text;
using MoonSharp.Interpreter;
public static class Inv {
  const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
  static object Get(object o, string n) { if (o == null) return null; var t = o.GetType(); while (t != null) { var f = t.GetField(n, F); if (f != null) return f.GetValue(o); var p = t.GetProperty(n, F); if (p != null) return p.GetValue(o); t = t.BaseType; } return null; }
  public static object Proc(Script s) { return Get(s, "m_MainProcessor"); }
  public static string State(Script s) {
    object p = Proc(s);
    object vs = Get(p, "m_ValueStack"), es = Get(p, "m_ExecutionStack"), dbg = Get(p, "m_Debug");
    var cs = Get(p, "m_CoroutinesStack") as System.Collections.ICollection;
    var nn = p.GetType().GetField("t_NativeNesting", F);
    return "v=" + Get(vs, "Count") + " e=" + Get(es, "Count") + " depth=" + Get(dbg, "EntryDepth") + " cos=" + (cs != null ? cs.Count : -1) + " nn=" + (nn != null ? nn.GetValue(null) : "?") + " ay=" + Get(dbg, "AutoYielding");
  }
  public static string Check(Script s) { string st = State(s); return st.StartsWith("v=0 e=0 depth=0 cos=0 nn=0 ay=0") ? "ok" : "LEAK[" + st + "]"; }
  public static string CoState(Coroutine c) { object p = Get(c, "m_Processor"); return c.State + " v=" + Get(Get(p, "m_ValueStack"), "Count") + " e=" + Get(Get(p, "m_ExecutionStack"), "Count"); }
  public static string Fmt(DynValue v) {
    if (v == null) return "<null>";
    if (v.Type == DataType.Tuple) { var sb = new StringBuilder("("); foreach (var x in v.Tuple) sb.Append(Fmt(x)).Append(","); return sb.Append(")").ToString(); }
    if (v.Type == DataType.Table) return "table";
    if (v.Type == DataType.Function || v.Type == DataType.ClrFunction) return "function";
    if (v.Type == DataType.Thread) return "thread";
    if (v.Type == DataType.YieldRequest) return "yieldreq";
    return v.ToPrintString();
  }
  public static string Ex(Exception e) { var ie = e as InterpreterException; string m = (ie != null ? ie.DecoratedMessage ?? ie.Message : e.Message); return e.GetType().Name + ": " + (m.Length > 160 ? m.Substring(0, 160) : m); }
  public static string Try(Func<DynValue> f) { try { return Fmt(f()); } catch (Exception e) { return "!! " + Ex(e); } }
}
