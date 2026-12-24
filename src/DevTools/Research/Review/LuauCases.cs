using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Collections.Generic;
using MoonSharp.Interpreter;

static class P {
  static void SetLuau(Script s, int v) {
    var p = s.Options.GetType().GetProperty("LuauFeatures");
    if (p == null) { if (v != 0) throw new Exception("no luau"); return; }
    p.SetValue(s.Options, Enum.ToObject(p.PropertyType, v));
  }
  public static bool LoadOnly; public static bool Dyn; public static bool RT; public static string DumpDir; public static long Budget; public static bool Quiet;
  public static string CaseName;
  static string RunCase(string code, int luau, bool dump, long mem) {
    var sb = new StringBuilder();
    try {
      var s = new Script(CoreModules.Preset_Complete);
      SetLuau(s, luau);
      if (Budget > 0) s.Options.InterruptHandler = n => n >= Budget;
      if (mem > 0) s.GetType().GetProperty("MemoryLimit").SetValue(s, mem);
      s.Options.DebugPrint = x => { if (sb.Length < 4000) sb.Append(x.Length > 300 ? x.Substring(0,300) + "...(" + x.Length + ")" : x).Append('\n'); };
      if (Dyn) { s.DoString("T = setmetatable({}, {__tostring = function() return 'TT' end, __idiv = function() return 'ID' end}) n = 7 t = {x = 1.5}"); var de = s.CreateDynamicExpression(code); sb.Append("dyn => " + de.Evaluate().ToPrintString() + "\n"); sb.Append("run => " + s.DoString("return " + code).ToPrintString() + "\n"); return sb.ToString(); }
      var f = s.LoadString(code, null, "c");
      if (dump) {
        var ms = new MemoryStream();
        s.Dump(f, ms);
        var h = System.Security.Cryptography.SHA1.HashData(ms.ToArray());
        sb.Append("dump " + ms.Length + " " + BitConverter.ToInt32(ms.ToArray(), 8).ToString("x") + " " + Convert.ToHexString(h).Substring(0, 12) + "\n");
      }
      if (LoadOnly) return sb.ToString();
      if (RT) {
        try { s.Call(f); } catch (InterpreterException e) { sb.Append("first run ERR " + e.DecoratedMessage + "\n"); }
        var ms = new MemoryStream(); s.Dump(f, ms); var bytes = ms.ToArray();
        sb.Append("RT dump ver=" + BitConverter.ToInt16(bytes, 9).ToString("x") + " len=" + bytes.Length + "\n");
        if (DumpDir != null) File.WriteAllBytes(Path.Combine(DumpDir, CaseName + ".bin"), bytes);
        var s2 = new Script(CoreModules.Preset_Complete);
        s2.Options.DebugPrint = x => sb.Append("  2> " + x + "\n");
        var f2 = s2.LoadStream(new MemoryStream(bytes));
        var r2 = s2.Call(f2); sb.Append("RT => " + r2.ToPrintString() + "\n");
        return sb.ToString();
      }
      var r = s.Call(f);
      sb.Append("=> " + r.ToPrintString() + "\n");
      if (mem > 0) sb.Append("measured " + s.MeasureMemory() + " of " + mem + "\n");
    } catch (InterpreterException e) {
      sb.Append("ERR " + e.GetType().Name + ": " + e.DecoratedMessage + "\n");
    } catch (Exception e) {
      sb.Append("!!! LEAK " + e.GetType().FullName + ": " + e.Message + "\n" + string.Join("\n", (e.StackTrace ?? "").Split('\n').Take(6)) + "\n");
    }
    return sb.ToString();
  }
  static int Main(string[] a) {
    int luau = int.Parse(a[0]); string file = a[1]; bool dump = a.Contains("--dump");
    LoadOnly = a.Contains("--loadonly"); Dyn = a.Contains("--dyn"); RT = a.Contains("--rt"); foreach (var x in a) if (x.StartsWith("--dumpdir=")) DumpDir = x.Substring(10); Quiet = a.Contains("--quiet"); foreach (var x in a) if (x.StartsWith("--budget=")) Budget = long.Parse(x.Substring(9)); long mem = 0; foreach (var x in a) if (x.StartsWith("--mem=")) mem = long.Parse(x.Substring(6));
    int stack = 16*1024*1024; foreach (var x in a) if (x.StartsWith("--stack=")) stack = int.Parse(x.Substring(8)); int to = 20; foreach (var x in a) if (x.StartsWith("--to=")) to = int.Parse(x.Substring(5));
    var cases = new List<(string, string)>(); string name = null; var cur = new StringBuilder();
    foreach (var line in File.ReadAllText(file).Split('\n')) {
      if (line.StartsWith("---- ")) { if (name != null) cases.Add((name, cur.ToString())); name = line.Substring(5); cur.Clear(); }
      else cur.Append(line).Append('\n');
    }
    if (name != null) cases.Add((name, cur.ToString()));
    foreach (var (n, c0) in cases) {
      string c = c0.TrimEnd('\n');
      if (c.StartsWith("#gen ")) c = Gen(c.Substring(5));
      if (!Quiet) { Console.WriteLine("==== " + n); Console.Out.Flush(); }
      string res = null; CaseName = n;
      var t = new Thread(() => { res = RunCase(c, luau, dump, mem); }, stack);
      t.IsBackground = true; t.Start();
      if (!t.Join(to * 1000)) { Console.WriteLine("==== " + n + "\n" + c + "\n!!! HANG >" + to + "s"); Console.Out.Flush(); Environment.Exit(3); }
      if (!Quiet || res.Contains("!!!")) { if (Quiet) Console.WriteLine("==== " + n + "\n" + c); Console.Write(res); Console.Out.Flush(); }
    }
    return 0;
  }
  // #gen pre|rep|mid|rep2|post|count  -> pre + rep*count + mid + rep2*count + post ; \n and \t escapes
  static string Gen(string spec) {
    var p = spec.Split('|'); int n = int.Parse(p[5]);
    Func<string,string> u = s => s.Replace("\\n", "\n").Replace("\\p", "|");
    var sb = new StringBuilder(); sb.Append(u(p[0]));
    for (int i = 0; i < n; i++) sb.Append(u(p[1]));
    sb.Append(u(p[2]));
    for (int i = 0; i < n; i++) sb.Append(u(p[3]));
    sb.Append(u(p[4]));
    return sb.ToString();
  }
}
