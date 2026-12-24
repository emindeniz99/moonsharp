using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Text.Json;
using MoonSharp.Interpreter; using MoonSharp.Interpreter.Loaders;
[MoonSharpUserData] public struct Vec3 { public float X, Y, Z; public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; } public float Length => MathF.Sqrt(X * X + Y * Y + Z * Z); public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
public enum Mood { Calm, Angry }
[MoonSharpUserData] public class Player {
 public Player(string name) { Name = name; } public string Name { get; } public int Hp { get; set; } = 10; public Vec3 Position { get; set; } public Mood Mood { get; set; } public Player Friend => null; public static int Max = 99;
 public event EventHandler<EventArgs> Died; public int Hit(int n) { Hp -= n; Died?.Invoke(this, EventArgs.Empty); return Hp; } public string Say(string s = "hi") => s + "!"; public List<int> Items() => new List<int> { 1, 2, 3 };
 public bool Find(string name, out int at) { at = name.Length; return true; } public int Each(Func<int, int> f) => f(1) + f(2); public Dictionary<string, int> Scores() => new Dictionary<string, int> { ["a"] = 7 }; public void Later(Action f) => f(); public static int Count(int a, int b) => a + b; }
static class P {
 static Script New(string dir, bool debug) { var s = new Script(debug ? CoreModules.Preset_Complete : CoreModules.Preset_Default); s.Options.ScriptLoader = new FileSystemScriptLoader { ModulePaths = new[] { dir + "/?.lua" } }; return s; }
 static void Main(string[] a) {
  UserData.RegisterType<EventArgs>(); MoonSharp.Generated.GeneratedUserData.RegisterAll(); UserData.RegisterType<Mood>();
  if (a[0] == "use") { var s = New(a[1], false); s.Globals["Player"] = typeof(Player); s.Globals["Vec3"] = typeof(Vec3); s.Globals["Mood"] = typeof(Mood); s.Globals["roll"] = (Func<int, int>)(n => n / 2);
   try { s.DoFile(a[1] + "/use.lua"); } catch (InterpreterException e) { Console.WriteLine("ERROR " + e.DecoratedMessage); } }
  if (a[0] == "map") { var s = New(a[1], a.Length > 3); s.Options.UseLuaErrorLocations = a.Length > 3;
   try { DynValue m = s.DoFile(a[1] + "/" + a[2], null, a[2]); s.Call(m.Table["update"], m, 0.5); s.Call(m.Table["update"], m, 3); }
   catch (InterpreterException e) { Console.WriteLine(e.DecoratedMessage); foreach (var w in e.CallStack) if (w.Location != null) Console.WriteLine("  " + w.Name + " " + w.Location.FormatLocation(s)); var map = new SourceMap(a[1] + "/" + a[2] + ".map"); Console.WriteLine("TS " + map.Find(e.Line)); foreach (var w in e.CallStack) if (w.Location != null && !w.Location.IsClrLocation) Console.WriteLine("  TS " + w.Name + " " + map.Find(w.Location.FromLine)); } }
  if (a[0] == "bench") Bench(a);
  if (a[0] == "load") { string t = File.ReadAllText(a[1]); for (int k = 0; k < 5; k++) { var s = new Script(CoreModules.Preset_Complete); var w = Stopwatch.StartNew(); long b = GC.GetAllocatedBytesForCurrentThread(); var f = s.LoadString(t); double l = w.Elapsed.TotalMilliseconds; s.Call(f); GC.Collect(); Console.WriteLine($"load {l:F2} ms, run {w.Elapsed.TotalMilliseconds - l:F2} ms, {(GC.GetAllocatedBytesForCurrentThread() - b) / 1024} KB allocated, holds {s.MeasureMemory() / 1024} KB"); } }
 }
 static void Bench(string[] a) {
  var sets = new Dictionary<string, Dictionary<string, Closure>>(); var names = new List<string>(); var count = new Dictionary<string, double>();
  { var s = New(".", true); var d = sets["lua"] = new Dictionary<string, Closure>(); s.Globals["CASE"] = (Action<string, Closure, double>)((n, f, c) => { if (n.StartsWith("game_")) { d[n] = f; names.Add(n); count[n] = c; } }); s.Globals["arg"] = new Table(s); s.Globals.Get("arg").Table[1] = "game"; s.DoFile("ops.lua"); }
  for (int i = 1; i < a.Length; i++) { var s = New(a[i], true); Table t = s.DoFile(a[i] + "/games.lua").Table; sets[a[i]] = names.ToDictionary(n => n, n => t.Get(n).Function); }
  var best = new Dictionary<string, List<double>>(); var bytes = new Dictionary<string, double>();
  for (int r = 0; r < 12; r++) foreach (string n in names) foreach (var set in sets) { string k = set.Key + n; Closure f = set.Value[n]; bool self = set.Key.EndsWith("false"); double c = count[n]; object[] args = self ? new object[] { null, c } : new object[] { c };
   if (r == 0) { double v = f.Call(args).Number; if (Array.IndexOf(sets.Keys.ToArray(), set.Key) >= 0) Console.WriteLine($"{n} {set.Key} = {v}"); best[k] = new List<double>(); for (int q = 0; q < 10; q++) f.Call(args); long b = GC.GetAllocatedBytesForCurrentThread(); f.Call(args); bytes[k] = (GC.GetAllocatedBytesForCurrentThread() - b) / c; }
   var w = Stopwatch.StartNew(); for (int q = 0; q < 5; q++) f.Call(args); best[k].Add(w.Elapsed.TotalMilliseconds * 1e6 / 5 / c); }
  Console.WriteLine("| game | " + string.Join(" | ", sets.Keys.Select(k => k + " ns | bytes")) + " |"); var mean = sets.Keys.ToDictionary(k => k, k => 0.0);
  foreach (string n in names) { string l = "| " + n; double b0 = 0; foreach (string k in sets.Keys) { var x = best[k + n]; x.Sort(); double m = x[x.Count / 2]; if (k == "lua") b0 = m; mean[k] += Math.Log(m / b0); l += $" | {m:F0} ({m / b0:F2}) | {bytes[k + n]:F0}"; } Console.WriteLine(l + " |"); }
  foreach (string k in sets.Keys) Console.WriteLine($"mean {k}: {Math.Exp(mean[k] / names.Count):F2}");
 } }
// 35 lines: the lines of a source map, version 3.
sealed class SourceMap {
 readonly List<(int file, int line)?> m_Lines = new List<(int, int)?>(); readonly string[] m_Files;
 public SourceMap(string path) { using var j = JsonDocument.Parse(File.ReadAllText(path)); m_Files = j.RootElement.GetProperty("sources").EnumerateArray().Select(x => x.GetString()).ToArray(); int file = 0, line = 0;
  foreach (string l in j.RootElement.GetProperty("mappings").GetString().Split(';')) { (int, int)? first = null; foreach (string seg in l.Split(',')) { if (seg == "") continue; var v = Vlq(seg); if (v.Count < 4) continue; file += v[1]; line += v[2]; first ??= (file, line); } m_Lines.Add(first); } }
 public string Find(int line) { for (int i = line - 1; i >= 0 && i < m_Lines.Count; i--) if (m_Lines[i] is { } p) return m_Files[p.file] + ":" + (p.line + 1); return "?"; }
 static List<int> Vlq(string s) { var r = new List<int>(); int v = 0, sh = 0; foreach (char c in s) { int d = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/".IndexOf(c); v |= (d & 31) << sh; if ((d & 32) != 0) { sh += 5; continue; } r.Add((v & 1) != 0 ? -(v >> 1) : v >> 1); v = sh = 0; } return r; } }
